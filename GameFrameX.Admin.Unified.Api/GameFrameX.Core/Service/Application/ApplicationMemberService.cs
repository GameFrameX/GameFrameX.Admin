using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Service.Base;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;

namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 应用成员服务：在单个应用内授予、调整与撤销成员角色，并查询应用成员。
/// </summary>
/// <remarks>
/// Application member service: grants, adjusts and revokes member roles within a single application and lists its members.
/// <para>成员授权每次请求直查数据库，撤销提交后被撤权账号的既有会话下一次请求即被拒绝。</para>
/// <para>并发约定：同一应用的成员变更在同一个事务内读取应用主行、目标账号主行、角色模板主行（Id 升序）的快照，复查后写入，
/// 提交前按版本条件确认各快照未被并发修改；冲突方回滚重试并按最新状态复查。同一应用的授予与撤销因此串行生效，
/// “至少保留一名管理员”的检查与删除在同一事务内完成，多节点部署下同样成立，全程不使用数据库锁。</para>
/// </remarks>
[ApiDescriptionSettings(Order = 441)]
public class ApplicationMemberService : BaseSystemService
{
    private readonly SqlSugarRepository<ApplicationEntity> _applications;
    private readonly SqlSugarRepository<ApplicationMemberEntity> _members;
    private readonly SqlSugarRepository<RoleEntity> _roles;
    private readonly SqlSugarRepository<UserEntity> _users;
    private readonly SqlSugarRepository<SystemUserEntity> _superAdministrators;
    private readonly ISqlSugarClient _db;
    private readonly ApplicationAuthorizationService _applicationAuthorization;

    public ApplicationMemberService(
        CurrentUserContext currentUserContext,
        ISqlSugarClient sqlSugarClient,
        ApplicationAuthorizationService applicationAuthorization)
        : base(currentUserContext)
    {
        // 固定当前主库的实际客户端，避免异步作用域切换后事务与仓储落到不同连接。
        _db = sqlSugarClient is SqlSugarClient ? sqlSugarClient : sqlSugarClient.GetMainDatabaseScope().ScopedContext;
        _applications = new SqlSugarRepository<ApplicationEntity> { Context = _db };
        _members = new SqlSugarRepository<ApplicationMemberEntity> { Context = _db };
        _roles = new SqlSugarRepository<RoleEntity> { Context = _db };
        _users = new SqlSugarRepository<UserEntity> { Context = _db };
        _superAdministrators = new SqlSugarRepository<SystemUserEntity> { Context = _db };
        _applicationAuthorization = applicationAuthorization;
    }

    /// <summary>
    /// 授予应用成员角色。只影响指定应用；角色集合整批校验，任一角色不合法则整批拒绝、不写入任何行。重复授予幂等。
    /// </summary>
    /// <remarks>
    /// Grants application member roles. Only the specified application is affected; the role set is validated as a whole and any invalid role rejects the whole batch without writing rows. Repeated grants are idempotent.
    /// <para>归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。</para>
    /// <para>可委派范围：应用管理员在本应用内拥有全部动作，可授予任何仍然有效的应用角色模板，包括其本人未持有的较低权限模板；非管理员成员不能授予。</para>
    /// </remarks>
    /// <param name="input">目标应用、后台账号与角色模板 / Target application, back-office account and role templates</param>
    /// <returns>异步任务 / Async task</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">操作者不是目标应用管理员、角色越界或失效、账号不存在或已停用时抛出 / Thrown when the operator does not administer the application, a role is out of scope or no longer effective, or the account does not exist or is disabled</exception>
    [HttpPost("grant")]
    [AuthenticatedOnly]
    [ApiDescriptionSettings(Name = "Grant")]
    [DisplayName("授予应用成员角色")]
    public async Task GrantAsync(ApplicationMemberChangeRequest input)
    {
        var roleIds = NormalizeRoleIds(input.RoleIds);
        await ExecuteMemberTransactionAsync(async () =>
        {
            var application = await RequireApplicationAsync(input.ApplicationId);
            // 立即以快照版本认领应用主行：并发的同应用成员变更在此等待先到者提交，随后冲突重试并按最新成员关系复查。
            await RowVersionGuard.ConfirmUnchangedAsync(_db, application);
            // 读取应用快照后复查操作者：其管理员身份可能已被并发撤销。
            RequireAdministrator(await _applicationAuthorization.RequireMemberRolesAsync(CurrentUserContext.UserId, application.Id));
            BindAuditScope(application.Id);
            if (roleIds.Count == 0)
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }

            // 关键逻辑：读取并复查目标账号快照。账号删除方先提交时复查为不存在；本事务先提交时，删除方随后的清理必然看到本次授予的成员关系。
            var account = await ReadAccountAsync(input.UserId) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);

            // 关键逻辑：只允许仍然有效的应用角色模板，平台角色、已停用或已删除的模板不得经成员关系获得应用内效力。
            var templates = await ReadTemplatesAsync(roleIds);
            if (templates.Count != roleIds.Count)
            {
                throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
            }

            // 重复授予按幂等处理：已存在的成员关系保持不变。应用主行的版本确认使并发重复授予串行生效，唯一索引只作最后兜底。
            var existingRoleIds = await _members.AsQueryable()
                                                .Where(member => member.ApplicationId == application.Id && member.UserId == input.UserId)
                                                .Select(member => member.RoleId)
                                                .ToListAsync();
            var rows = roleIds.Except(existingRoleIds)
                              .Select(roleId => new ApplicationMemberEntity
                              {
                                  ApplicationId = application.Id,
                                  UserId = input.UserId,
                                  RoleId = roleId,
                              })
                              .ToList();
            if (rows.Count > 0)
            {
                await _members.AsInsertable(rows).ExecuteCommandAsync();
            }

            // 提交前确认账号与各模板快照未被并发修改，任一冲突即回滚重试。
            await RowVersionGuard.ConfirmUnchangedAsync(_db, account);
            foreach (var template in templates)
            {
                await RowVersionGuard.ConfirmUnchangedAsync(_db, template);
            }
        });
    }

    /// <summary>
    /// 撤销应用成员角色。只删除该账号在指定应用的成员关系，不影响账号本体与其他应用的授权；角色集合为空表示撤销全部角色。
    /// </summary>
    /// <remarks>
    /// Revokes application member roles. Only the account's memberships in the specified application are deleted; the account itself and its grants in other applications are untouched. An empty role set revokes every role.
    /// <para>归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。</para>
    /// </remarks>
    /// <param name="input">目标应用、后台账号与角色模板 / Target application, back-office account and role templates</param>
    /// <returns>异步任务 / Async task</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">操作者不是目标应用管理员，或撤销后应用将没有管理员时抛出 / Thrown when the operator does not administer the application or no administrator would remain</exception>
    [HttpPost("revoke")]
    [AuthenticatedOnly]
    [ApiDescriptionSettings(Name = "Revoke")]
    [DisplayName("撤销应用成员角色")]
    public async Task RevokeAsync(ApplicationMemberChangeRequest input)
    {
        var roleIds = NormalizeRoleIds(input.RoleIds);
        await ExecuteMemberTransactionAsync(async () =>
        {
            var application = await RequireApplicationAsync(input.ApplicationId);
            // 立即以快照版本认领应用主行：并发的同应用成员变更在此等待先到者提交，随后冲突重试并按最新成员关系复查。
            await RowVersionGuard.ConfirmUnchangedAsync(_db, application);
            RequireAdministrator(await _applicationAuthorization.RequireMemberRolesAsync(CurrentUserContext.UserId, application.Id));
            BindAuditScope(application.Id);
            var targetRoleIds = await _members.AsQueryable()
                                               .Where(member => member.ApplicationId == application.Id && member.UserId == input.UserId)
                                               .Select(member => member.RoleId)
                                               .ToListAsync();
            var revocableRoleIds = roleIds.Count == 0 ? targetRoleIds : targetRoleIds.Where(roleIds.Contains).ToList();
            if (revocableRoleIds.Count == 0)
            {
                return;
            }

            // 关键逻辑：每个应用至少保留一名仍然有效的管理员，否则后续无人可以补授。检查与删除在同一事务内进行，提交前确认应用主行快照未变：
            // 两名管理员并发互相撤销时，后提交者冲突重试，重试后复查到只剩一名管理员并被拒绝。
            var administratorRoleIds = await _roles.AsQueryable()
                                                    .Where(role => role.IsApplicationAdministrator
                                                                   && role.Usage == RoleUsageEnum.ApplicationTemplate
                                                                   && role.IsEnabled == true
                                                                   && role.IsDeleted == false)
                                                    .Select(role => role.Id)
                                                    .ToListAsync();
            if (revocableRoleIds.Any(administratorRoleIds.Contains))
            {
                var targetKeepsAdministrator = targetRoleIds.Except(revocableRoleIds).Any(administratorRoleIds.Contains);
                var administratorUserIds = await GetEffectiveAdministratorUserIdsAsync(application.Id, administratorRoleIds);
                if (!administratorUserIds.Any(userId => userId != input.UserId || targetKeepsAdministrator))
                {
                    throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
                }
            }

            // 成员关系物理删除：唯一键 (ApplicationId, UserId, RoleId) 不因撤销留下占用行，重新授予不受影响。
            await _members.AsDeleteable()
                          .Where(member => member.ApplicationId == application.Id && member.UserId == input.UserId && revocableRoleIds.Contains(member.RoleId))
                          .ExecuteCommandAsync();
        });
    }

    /// <summary>
    /// 分页查询应用成员。只有目标应用的应用管理员可以查看，其他应用的成员不可见。
    /// </summary>
    /// <remarks>
    /// Pages the members of an application. Only administrators of the target application may view them; members of other applications stay invisible.
    /// <para>统计口径：只统计仍然有效的成员关系——账号已删除或停用、角色模板已删除或停用的条目不出现在列表和总数中。</para>
    /// </remarks>
    /// <param name="input">目标应用、账号过滤与分页参数 / Target application, account filter and paging</param>
    /// <returns>成员分页结果 / The paged members</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">操作者不是目标应用管理员时抛出 / Thrown when the operator does not administer the application</exception>
    [HttpPost(CrudActionRoutes.Page)]
    [AuthenticatedOnly]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询应用成员")]
    public async Task<ApplicationMemberPageResponse> PageAsync(PageApplicationMemberRequest input)
    {
        await RequireAdministratorRolesAsync(input.ApplicationId);
        // 关键逻辑：模板被删除或停用后遗留的成员关系不计入列表与总数，显式过滤而不依赖全局查询过滤器。
        var rows = await _members.AsQueryable()
                                 .Where(member => member.ApplicationId == input.ApplicationId)
                                 .Where(member => SqlFunc.Subqueryable<RoleEntity>()
                                                         .Where(role => role.Id == member.RoleId
                                                                        && role.Usage == RoleUsageEnum.ApplicationTemplate
                                                                        && role.IsEnabled == true
                                                                        && role.IsDeleted == false)
                                                         .Any())
                                 .Select(member => new { member.UserId, member.RoleId, member.CreatedTime, })
                                 .ToListAsync();
        var roleNames = await _roles.AsQueryable()
                                  .Where(role => rows.Select(row => row.RoleId).Contains(role.Id))
                                  .Select(role => new { role.Id, role.Name, })
                                  .ToListAsync();
        var roleNamesById = roleNames.ToDictionary(role => role.Id, role => role.Name);

        var page = Math.Max(input.Page, 1);
        var pageSize = Math.Max(input.PageSize, 1);
        var accounts = await LoadAccountsAsync(rows.Select(row => row.UserId).Distinct().ToList(), input.Account);
        var orderedUserIds = rows.GroupBy(row => row.UserId)
                                 .Where(group => accounts.ContainsKey(group.Key))
                                 .OrderByDescending(group => group.Min(row => row.CreatedTime))
                                 .Select(group => group.Key)
                                 .ToList();
        var pageUserIds = orderedUserIds.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new ApplicationMemberPageResponse
        {
            Page = page,
            PageSize = pageSize,
            Total = orderedUserIds.Count,
            Items = pageUserIds.Select(userId =>
            {
                var account = accounts[userId];
                return new ApplicationMemberResponse
                {
                    UserId = userId,
                    Account = account.Account,
                    RealName = account.RealName,
                    CreatedTime = rows.Where(row => row.UserId == userId).Min(row => row.CreatedTime),
                    Roles = rows.Where(row => row.UserId == userId)
                                .Select(row => new ApplicationMemberRoleResponse { Id = row.RoleId, Name = roleNamesById[row.RoleId], })
                                .OrderBy(role => role.Id)
                                .ToList(),
                };
            }).ToList(),
        };
    }

    /// <summary>
    /// 查询目标应用管理员可委派的启用应用模板，只返回模板标识与名称，不包含成员或其他应用信息。
    /// </summary>
    /// <remarks>按请求体的应用校验有效管理员身份；平台身份不扩大模板委派权限。候选与授予使用相同的模板有效性规则，授予时再次校验。</remarks>
    /// <param name="input">目标应用。</param>
    /// <returns>按标识排序的有效应用模板。</returns>
    [HttpPost("grantableRoles")]
    [AuthenticatedOnly]
    [ApiDescriptionSettings(Name = "GrantableRoles")]
    [DisplayName("查询可委派应用角色")]
    public async Task<List<ApplicationMemberRoleResponse>> GrantableRolesAsync(ApplicationGrantableRolesRequest input)
    {
        await RequireAdministratorRolesAsync(input.ApplicationId);
        return await _roles.AsQueryable()
                           .Where(role => role.Usage == RoleUsageEnum.ApplicationTemplate
                                          && role.IsEnabled == true && role.IsDeleted == false)
                           .OrderBy(role => role.Id)
                           .Select(role => new ApplicationMemberRoleResponse { Id = role.Id, Name = role.Name })
                           .ToListAsync();
    }

    /// <summary>
    /// 要求当前操作者是目标应用的应用管理员：非成员、应用不存在或已停用按“不存在”拒绝，是成员但不是管理员按未授权拒绝。
    /// </summary>
    /// <remarks>
    /// Requires the current operator to be an application administrator of the target application: non-members and missing or disabled applications are rejected as not found, and members who are not administrators are rejected as unauthorized.
    /// <para>关键逻辑：平台身份不传导到应用，超级管理员同样必须持有目标应用的管理员模板。</para>
    /// </remarks>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">应用不存在、操作者不是成员或不是管理员时抛出 / Thrown when the application is missing, the operator is not a member, or the operator is not an administrator</exception>
    private async Task RequireAdministratorRolesAsync(long applicationId)
    {
        RequireAdministrator(await _applicationAuthorization.RequireMemberRolesAsync(CurrentUserContext.UserId, applicationId));
        BindAuditScope(applicationId);
    }

    /// <summary>仅在目标应用管理员校验成功后绑定审计归属，不读取请求头。</summary>
    private static void BindAuditScope(long applicationId)
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context == null) { return; }
        context.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.AuthorizedApplicationKey] = applicationId;
        context.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.SourceModuleKey] = "applicationMember";
        context.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.PlatformActionKey);
    }

    private static void RequireAdministrator(List<ApplicationMemberRole> operatorRoles)
    {
        if (!operatorRoles.Any(role => role.IsApplicationAdministrator))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }
    }

    /// <summary>
    /// 在事务内读取应用主行快照并复查其存在且启用。同一应用的全部成员变更都在提交前确认该快照未被并发修改，因而串行生效。
    /// </summary>
    /// <remarks>
    /// Reads the application row inside the transaction and re-checks that it exists and is enabled. Every membership change of an application
    /// confirms this snapshot with a version-conditional write before committing, so changes to the same application serialize without database locks.
    /// </remarks>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">应用不存在或已停用时抛出 / Thrown when the application is missing or disabled</exception>
    private async Task<ApplicationEntity> RequireApplicationAsync(long applicationId)
    {
        if (applicationId <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var application = await RowVersionGuard.ReadAsync<ApplicationEntity>(_db, applicationId);
        if (application == null || application.IsEnabled != true || application.IsDeleted != false)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return application;
    }

    /// <summary>
    /// 在事务内读取目标账号主行快照并复查其存在、启用且未删除。业务管理员与超级管理员分属两张账号表。
    /// </summary>
    /// <remarks>
    /// Reads the target account row inside the transaction and re-checks that it exists, is enabled and is not deleted. Business administrators and super administrators live in separate account tables.
    /// <para>启用列为 NULL 表示未显式停用，与登录及全局启用过滤器的口径一致（存量种子超管即为此形态）。</para>
    /// </remarks>
    /// <returns>账号主行快照，账号无效时为 null / The account row snapshot, or null when the account is not effective</returns>
    private async Task<EntityBase?> ReadAccountAsync(long userId)
    {
        // 关键逻辑：启用列按三值逻辑显式判断，NULL 不能写成 IsEnabled == true（NULL 比较结果为 unknown，会把合法账号判为不存在）。
        var user = await RowVersionGuard.ReadAsync<UserEntity>(_db, userId);
        if (user != null && user.IsDeleted == false && (user.IsEnabled == true || user.IsEnabled == null))
        {
            return user;
        }

        var superAdministrator = await RowVersionGuard.ReadAsync<SystemUserEntity>(_db, userId);
        return superAdministrator != null && superAdministrator.IsDeleted == false && (superAdministrator.IsEnabled == true || superAdministrator.IsEnabled == null)
            ? superAdministrator
            : null;
    }

    /// <summary>
    /// 在事务内按 Id 升序逐个读取角色模板主行快照，只返回仍然有效的应用角色模板。
    /// </summary>
    /// <remarks>
    /// Reads the role template rows in ascending id order inside the transaction and returns only the templates that are still effective.
    /// <para>固定顺序确认各模板快照；模板被删除或停用时，授予在提交前冲突重试，重试后复查为失效，整批拒绝。</para>
    /// </remarks>
    private async Task<List<RoleEntity>> ReadTemplatesAsync(List<long> roleIds)
    {
        var templates = new List<RoleEntity>();
        foreach (var roleId in roleIds.OrderBy(id => id))
        {
            var template = await RowVersionGuard.ReadAsync<RoleEntity>(_db, roleId);
            if (template != null && template.Usage == RoleUsageEnum.ApplicationTemplate && template.IsEnabled == true && template.IsDeleted == false)
            {
                templates.Add(template);
            }
        }

        return templates;
    }

    /// <summary>
    /// 查询应用内仍然有效的管理员账号：持有管理员模板，且账号本身存在、启用、未删除。
    /// </summary>
    /// <remarks>
    /// Lists the effective administrator accounts of an application: they hold an administrator template and their accounts exist, are enabled and are not deleted.
    /// </remarks>
    private async Task<List<long>> GetEffectiveAdministratorUserIdsAsync(long applicationId, List<long> administratorRoleIds)
    {
        var candidateUserIds = await _members.AsQueryable()
                                             .Where(member => member.ApplicationId == applicationId && administratorRoleIds.Contains(member.RoleId))
                                             .Select(member => member.UserId)
                                             .Distinct()
                                             .ToListAsync();
        if (candidateUserIds.Count == 0)
        {
            return candidateUserIds;
        }

        var businessUserIds = await _users.AsQueryable()
                                          .Where(user => candidateUserIds.Contains(user.Id) && (user.IsEnabled == true || user.IsEnabled == null) && user.IsDeleted == false)
                                          .Select(user => user.Id)
                                          .ToListAsync();
        var superAdministratorIds = await _superAdministrators.AsQueryable()
                                                              .Where(user => candidateUserIds.Contains(user.Id) && (user.IsEnabled == true || user.IsEnabled == null) && user.IsDeleted == false)
                                                              .Select(user => user.Id)
                                                              .ToListAsync();
        return businessUserIds.Concat(superAdministratorIds).ToList();
    }


    private async Task ExecuteMemberTransactionAsync(Func<Task> action)
    {
        // 外层事务归调用方提交；独立调用只管理本仓储连接，快照确认和写入始终属于同一事务。
        if (_db.Ado.Transaction != null)
        {
            await action();
            return;
        }

        // 版本冲突时回滚后重试，由重新读取到的最新成员关系决定结果。
        await OptimisticRetry.ExecuteAsync(async () =>
        {
            await _db.Ado.BeginTranAsync();
            try
            {
                await action();
                await _db.Ado.CommitTranAsync();
                return true;
            }
            catch
            {
                await _db.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);
    }

    /// <summary>
    /// 加载成员账号的展示信息。已删除或已停用的账号不返回，对应成员不计入列表与总数。
    /// </summary>
    /// <remarks>
    /// Loads the display information of member accounts. Deleted or disabled accounts are not returned and their memberships are left out of the list and the total.
    /// </remarks>
    private async Task<Dictionary<long, MemberAccount>> LoadAccountsAsync(List<long> userIds, string? accountFilter)
    {
        var accounts = new Dictionary<long, MemberAccount>();
        if (userIds.Count == 0)
        {
            return accounts;
        }

        var businessUsers = await _users.AsQueryable()
                                      .Where(user => userIds.Contains(user.Id) && (user.IsEnabled == true || user.IsEnabled == null) && user.IsDeleted == false)
                                      .Select(user => new MemberAccount { UserId = user.Id, Account = user.Account, RealName = user.RealName, })
                                      .ToListAsync();
        var superAdministrators = await _superAdministrators.AsQueryable()
                                                         .Where(user => userIds.Contains(user.Id) && (user.IsEnabled == true || user.IsEnabled == null) && user.IsDeleted == false)
                                                         .Select(user => new MemberAccount { UserId = user.Id, Account = user.Account, RealName = user.RealName, })
                                                         .ToListAsync();
        foreach (var item in businessUsers.Concat(superAdministrators))
        {
            if (string.IsNullOrWhiteSpace(accountFilter) || item.Account.Contains(accountFilter))
            {
                accounts[item.UserId] = item;
            }
        }

        return accounts;
    }

    private static List<long> NormalizeRoleIds(List<long>? roleIds)
    {
        if (roleIds == null || roleIds.Any(id => id <= 0))
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
        return roleIds.Distinct().ToList();
    }

    /// <summary>
    /// 成员账号的展示信息。
    /// </summary>
    private sealed class MemberAccount
    {
        public long UserId { get; set; }

        public string Account { get; set; } = string.Empty;

        public string RealName { get; set; } = string.Empty;
    }
}
