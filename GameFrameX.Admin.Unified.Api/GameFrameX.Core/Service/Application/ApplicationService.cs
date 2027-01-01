using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.System;

namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 应用服务：创建应用与查询本人已授权的应用。
/// </summary>
/// <remarks>
/// Application service: creates applications and lists the applications the current account is authorized for.
/// </remarks>
public class ApplicationService : BaseSystemService
{
    private readonly SqlSugarRepository<ApplicationEntity> _applications;
    private readonly SqlSugarRepository<ApplicationMemberEntity> _members;
    private readonly SqlSugarRepository<RoleEntity> _roles;
    private readonly SqlSugarTransactionRunner _transactionRunner;
    private readonly ApplicationAuthorizationService _applicationAuthorization;

    public ApplicationService(
        CurrentUserContext currentUserContext,
        ISqlSugarClient sqlSugarClient,
        SqlSugarTransactionRunner transactionRunner,
        ApplicationAuthorizationService applicationAuthorization)
        : base(currentUserContext)
    {
        _applications = new SqlSugarRepository<ApplicationEntity>(sqlSugarClient);
        _members = new SqlSugarRepository<ApplicationMemberEntity>(sqlSugarClient);
        _roles = new SqlSugarRepository<RoleEntity>(sqlSugarClient);
        _transactionRunner = transactionRunner;
        _applicationAuthorization = applicationAuthorization;
    }

    /// <summary>
    /// 创建事务先按登录身份锁定并复核创建者账号，再锁定并复核内置管理员模板。创建者是后台级权限，当前操作者只取登录态；创建应用与授予创建者应用管理员角色在同一事务内完成。
    /// </summary>
    /// <remarks>
    /// Creates an application. Creating is a platform-level permission and the operator is taken from the login state only; the application and the creator's administrator membership are written in one transaction.
    /// </remarks>
    /// <param name="input">应用名称、编码与备注 / Application name, code and remark</param>
    /// <returns>新建的应用 / The created application</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">名称或编码已存在时抛出 / Thrown when the name or code already exists</exception>
    public async Task<ApplicationResponse> AddAsync(AddApplicationRequest input)
    {
        // 关键逻辑：操作者只取登录态，不接受任何入参指定的创建者。
        var operatorId = CurrentUserContext.UserId;
        if (operatorId <= 0) throw BusinessError.Oh(AuthErrorCode.Unauthorized);

        var code = input.Code.Trim();
        var name = input.Name.Trim();
        try
        {
            await _transactionRunner.ExecuteAsync(async () =>
            {
                SystemUserBase? creator = CurrentUserContext.SuperAdmin
                    ? await RowVersionGuard.ReadAsync<SystemUserEntity>(_applications.Context, operatorId)
                    : await RowVersionGuard.ReadAsync<UserEntity>(_applications.Context, operatorId);
                if (creator == null || creator.IsDeleted != false || creator.IsEnabled == false) throw BusinessError.Oh(AuthErrorCode.Unauthorized);

                // 关键逻辑：应用与管理员成员关系同事务写入，任一步失败整体回滚，不留孤立应用。
                if (await _applications.AsQueryable().AnyAsync(item => item.Code == code || (item.Name == name && item.IsDeleted == false))) throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);

                var administratorRoleId = await _roles.AsQueryable()
                    .Where(role => role.Code == CommonConst.ApplicationAdministratorRole)
                    .Select(role => (long?)role.Id)
                    .FirstAsync();
                var template = administratorRoleId is > 0
                    ? await RowVersionGuard.ReadAsync<RoleEntity>(_roles.Context, administratorRoleId.Value)
                    : null;
                if (template == null || template.Code != CommonConst.ApplicationAdministratorRole
                                     || template.IsEnabled != true || template.IsDeleted != false
                                     || template.Usage != Entity.Enum.RoleUsageEnum.ApplicationTemplate || !template.IsApplicationAdministrator)
                    throw new InvalidOperationException("内置应用管理员角色模板缺失，无法创建应用。");

                var application = await _applications.AsInsertable(new ApplicationEntity
                {
                    Name = name,
                    Code = code,
                    Remark = input.Remark,
                    IsEnabled = true
                }).ExecuteReturnEntityAsync();

                await _members.AsInsertable(new ApplicationMemberEntity
                {
                    ApplicationId = application.Id,
                    UserId = operatorId,
                    RoleId = template.Id
                }).ExecuteCommandAsync();

                input.Id = application.Id;

                // 提交前确认创建者账号与管理员模板快照未被并发修改：账号删除、模板停用或删除先提交时冲突重试，重试后复查拒绝。
                await RowVersionGuard.ConfirmUnchangedAsync(_applications.Context, creator);
                if (template != null) await RowVersionGuard.ConfirmUnchangedAsync(_roles.Context, template);
            });
        }
        catch (Exception exception) when (IsUniqueConstraintViolation(exception))
        {
            // 并发创建同一编码时由唯一索引兜底，折算为已存在，事务已回滚。
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }

        var created = await _applications.AsQueryable().FirstAsync(item => item.Id == input.Id);
        return created.Adapt<ApplicationResponse>();
    }

    /// <summary>
    /// 查询本人已授权的应用列表。零授权返回空集合与总数零，不提供默认兜底应用。
    /// </summary>
    /// <remarks>
    /// Lists the applications the current account is authorized for. An account without any grant gets an empty list and a zero total; no fallback application is provided.
    /// </remarks>
    /// <returns>本人已授权应用，创建最早的一个标记为默认 / The authorized applications; the earliest created one is marked as default</returns>
    public async Task<MyApplicationListResponse> MyListAsync()
    {
        var applicationIds = await _applicationAuthorization.GetAccessibleApplicationIdsAsync(CurrentUserContext.UserId);
        var applications = applicationIds.Count == 0
            ? new List<ApplicationEntity>()
            : await _applications.AsQueryable()
                .Where(item => applicationIds.Contains(item.Id))
                .OrderBy(item => new { item.CreatedTime, item.Id })
                .ToListAsync();
        // 多应用结果只形成最小平台事件，响应载荷由 Monitor 在入队前移除。
        var context = new HttpContextAccessor().HttpContext;
        if (context != null)
        {
            context.Items[ApplicationMutationGuard.PlatformActionKey] = true;
            context.Items.Remove(ApplicationMutationGuard.AuthorizedApplicationKey);
            context.Items.Remove(ApplicationMutationGuard.SourceModuleKey);
        }

        return new MyApplicationListResponse
        {
            Total = applications.Count,
            Items = applications.Select((application, index) => new MyApplicationResponse
            {
                Id = application.Id,
                Name = application.Name,
                Code = application.Code,
                LoginProviders = ApplicationLoginSettings.Read(application.LoginProviders),
                WeChatLoginSources = ApplicationLoginSettings.Read(application.WeChatLoginSources),
                IsDefault = index == 0
            }).ToList()
        };
    }

    /// <summary>设置应用内所有分包共享的登录方式。</summary>
    public async Task UpdateLoginSettingsAsync(ApplicationLoginSettingsUpdateRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(_applications.Context, "api/Application/UpdateLoginSettings", input.ApplicationId);
        var enabled = ApplicationLoginSettings.Providers.Where(input.LoginProviders.Contains).ToArray();
        if (enabled.Length != input.LoginProviders.Length)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        var sources = string.Join(",", input.WeChatLoginSources.Distinct().OrderBy(value => value, StringComparer.Ordinal));
        var previousSources = string.Join(",", input.PreviousWeChatLoginSources);
        if (sources.Length > 2048 || input.WeChatLoginSources.Length > 100 ||
            input.WeChatLoginSources.Any(source => string.IsNullOrEmpty(source) || source.Contains(',')))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
        foreach (var source in input.WeChatLoginSources.Except(input.PreviousWeChatLoginSources))
        {
            if (!long.TryParse(source, out var id) || id <= 0 || id.ToString() != source ||
                !await ApplicationResourceQuery.EnabledPackages(_applications.Context, applicationId).AnyAsync(item => item.Id == id) ||
                !await _applications.Context.Queryable<GameFrameX.Entity.Business.Game.GamePaymentConfigEntity>()
                    .AnyAsync(item => item.ApplicationId == applicationId && item.PackageId == id && item.PayChannel == ApplicationLoginSettings.WeChatMiniGame &&
                                      item.IsEnabled == true && item.IsDeleted == false && item.CurrentVersionId > 0))
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }
        }

        var previous = string.Join(",", input.PreviousLoginProviders);
        var value = string.Join(",", enabled);
        var changed = await _applications.Context.Updateable<ApplicationEntity>()
            .SetColumns(item => new ApplicationEntity { LoginProviders = value, WeChatLoginSources = sources })
            .Where(item => item.WeChatLoginSources == previousSources || (item.WeChatLoginSources == null && previousSources == ""))
            .Where(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false &&
                           (item.LoginProviders == previous || (item.LoginProviders == null && previous == "")))
            .ExecuteCommandAsync();
        if (changed != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.ConcurrencyConflict);
        }
    }

    private static bool IsUniqueConstraintViolation(Exception exception)
    {
        // PostgreSQL 唯一冲突 SQLSTATE 为 23505，SQLite 为 UNIQUE constraint failed。
        for (var current = exception; current != null; current = current.InnerException!)
        {
            var message = current.Message;
            if (message.Contains("23505", StringComparison.Ordinal) || message.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }
}