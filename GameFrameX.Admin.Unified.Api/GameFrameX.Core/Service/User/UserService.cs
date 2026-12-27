using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Orm.Entity.Filter;

namespace GameFrameX.Core.Service.User;

/// <summary>
/// 用户服务
/// </summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 490)]
public class UserService : BaseSystemService
{
    private readonly SqlSugarRepository<UserEntity> _userRepository;
    private readonly UserRoleService _userRoleService;
    private readonly SystemConfigService _systemConfigService;
    private readonly SqlSugarTransactionRunner _transactionRunner;

    public UserService(
        CurrentUserContext currentUserContext,
        SqlSugarRepository<UserEntity> userRepository,
        UserRoleService userRoleService,
        SystemConfigService systemConfigService)
        : base(currentUserContext)
    {
        _userRepository = userRepository;
        _userRoleService = userRoleService;
        _systemConfigService = systemConfigService;
        // 与账号仓储共用同一主库客户端：删除账号的显式事务与请求级事务执行器共用静态嵌套深度，内外层复用同一事务。
        _transactionRunner = new SqlSugarTransactionRunner(userRepository.Context);
    }

    internal static void NormalizeNewUser(UserEntity user)
    {
        foreach (var property in typeof(UserEntity).GetProperties().Where(u => u.PropertyType == typeof(string) && u.CanWrite))
        {
            if (property.GetValue(user) == null)
            {
                property.SetValue(user, string.Empty);
            }
        }
    }

    /// <summary>
    /// 获取用户分页列表
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("获取用户分页列表")]
    [ApiDescriptionSettings(Name = "Page")]
    public async Task<SqlSugarPagedList<UserResponse>> PageAsync(PageUserRequest input)
    {
        return await _userRepository.AsQueryable().ClearFilter<ISafeEnabledFilter>()
                                   .Where(u => u.AccountType != AccountTypeEnum.SuperAdmin)
                                   .WhereIF(!string.IsNullOrWhiteSpace(input.Account), u => u.Account.Contains(input.Account))
                                   .WhereIF(!string.IsNullOrWhiteSpace(input.RealName), u => u.RealName.Contains(input.RealName))
                                   .WhereIF(!string.IsNullOrWhiteSpace(input.Phone), u => u.Phone.Contains(input.Phone))
                                   .OrderBy(u => u.OrderNo)
                                   .Select<UserResponse>()
                                   .ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 增加用户
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Add")]
    [HttpPost]
    [DisplayName("增加用户")]
    public async Task<long> AddUserAsync(AddUserRequest input)
    {
        var isExist = await _userRepository.AsQueryable().Filter(null, true).AnyAsync(u => u.Account == input.Account);
        if (isExist)
        {
            throw BusinessError.Oh(SystemUserErrorCode.AccountAlreadyExists);
        }

        var password = await _systemConfigService.GetConfigValueAsync<string>(CommonConst.SysPassword);

        var user = input.Adapt<UserEntity>();
        NormalizeNewUser(user);
        user.Password = CryptogramUtility.HashPassword(password);
        var newUser = await _userRepository.AsInsertable(user).ExecuteReturnEntityAsync();
        input.Id = newUser.Id;
        await UpdateUserRolesAsync(input);

        return newUser.Id;
    }

    /// <summary>
    /// 更新用户
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Update")]
    [HttpPost]
    [DisplayName("更新用户")]
    public async Task UpdateUserAsync(UpdateUserRequest input)
    {
        if (await _userRepository.AsQueryable().Filter(null, true).AnyAsync(u => u.Account == input.Account && u.Id != input.Id))
        {
            throw BusinessError.Oh(SystemUserErrorCode.AccountAlreadyExists);
        }

        await _userRepository.AsUpdateable(input.Adapt<UserEntity>()).IgnoreColumns(true)
                            .IgnoreColumns(u => new { u.Password, u.IsEnabled, }).ExecuteCommandAsync();

        await UpdateUserRolesAsync(input);

    }

    /// <summary>
    /// 更新用户角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    private async Task UpdateUserRolesAsync(AddUserRequest input)
    {
        await GrantRoleAsync(new UserRoleRequest { UserId = input.Id, RoleIdList = input.RoleIdList, });

    }

    /// <summary>
    /// 删除后台账号。账号本体、平台角色、该账号在全部应用的有效成员授权及分域留痕在同一事务内完成，任一步失败整体回滚，不存在部分撤权。
    /// </summary>
    /// <remarks>
    /// Deletes a back-office account. The account row, its platform roles, every active application membership of the account and the domain-separated audit trail are written in one transaction; any failure rolls everything back, so a partial revocation cannot remain.
    /// <para>留痕分域：全局操作日志只记一条最小删除事件（不含应用名称与成员关系）；该账号曾有授权的每个应用各记一条仅含本应用被作废角色的撤权记录。</para>
    /// </remarks>
    /// <param name="input">目标账号 / Target account</param>
    /// <returns>异步任务 / Async task</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">账号不存在、目标是超管或本人时抛出 / Thrown when the account is missing or the target is the super administrator or the caller itself</exception>
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除用户")]
    public async Task DeleteUserAsync(DeleteUserRequest input)
    {
        await _transactionRunner.ExecuteAsync(async () =>
        {
            var database = _userRepository.Context;

            // 关键逻辑：读取账号主行快照，软删前按快照版本确认账号未被并发修改。成员授予同样在提交前确认账号快照：
            // 删除先提交则授予冲突重试后复查失败，授予先提交则删除在此冲突重试后清理新授予的成员关系。
            var user = await RowVersionGuard.ReadAsync<UserEntity>(database, input.Id) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
            if (user.IsDeleted == true)
            {
                throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
            }

            if (user.AccountType == AccountTypeEnum.SuperAdmin)
            {
                throw BusinessError.Oh(SystemUserErrorCode.DeleteSuperAdminForbidden);
            }

            if (user.Id == CurrentUserContext.UserId)
            {
                throw BusinessError.Oh(SystemUserErrorCode.DeleteSelfForbidden);
            }

            // 关键逻辑：删除前先取出全部有效成员授权（含已停用角色对应的行），逐应用留痕依赖这份快照。
            var memberships = await database.Queryable<ApplicationMemberEntity>()
                                            .Where(member => member.UserId == user.Id)
                                            .Select(member => new { member.ApplicationId, member.RoleId, })
                                            .ToListAsync();

            // 显式软删身份主行，保留墓碑供并发授权事务复查，避免仓储 DeleteAsync 直接物理删除；版本条件确认即软删的并发仲裁。
            await RowVersionGuard.ConfirmUnchangedAsync(database, user);
            await database.Updateable<UserEntity>()
                          .SetColumns(account => account.IsDeleted == true)
                          .Where(account => account.Id == user.Id)
                          .ExecuteCommandAsync();

            // 删除用户角色
            await _userRoleService.DeleteUserRoleByUserIdAsync(user.Id);

            // 成员授权不做进程内缓存，物理删除后事务提交即生效：该账号既有会话的下一次请求即被拒绝。
            await database.Deleteable<ApplicationMemberEntity>()
                          .Where(member => member.UserId == user.Id)
                          .ExecuteCommandAsync();

            var operatorId = CurrentUserContext.UserId;
            var operatorAccount = CurrentUserContext.Account;
            var operatorRealName = CurrentUserContext.RealName;
            await SharedAccountAuditRecorder.RecordAccountDeletedAsync(database, operatorId, operatorAccount, operatorRealName, user.Id, user.Account);

            foreach (var applicationGroup in memberships.GroupBy(member => member.ApplicationId).OrderBy(group => group.Key))
            {
                await SharedAccountAuditRecorder.RecordMembershipRevokedAsync(database, operatorId, operatorAccount, operatorRealName, applicationGroup.Key, user.Id, user.Account, applicationGroup.Select(member => member.RoleId).ToList());
            }
        });
    }

    /// <summary>
    /// 查看用户基本信息。仅作用于当前登录账号本人。
    /// </summary>
    /// <returns>当前登录账号的基本信息，未找到时为 null / Basic information of the logged-in account, or null when not found</returns>
    [AuthenticatedOnly]
    [DisplayName("查看用户基本信息")]
    [ApiDescriptionSettings(Name = "GetBaseInfo")]
    public async Task<UserResponse> GetBaseInfoAsync()
    {
        var user = await _userRepository.GetFirstAsync(u => u.Id == CurrentUserContext.UserId);
#pragma warning disable CS8603 // 查询未命中时返回 null 是既有 API 契约（前端按 null 判断 not-found）
        return user?.Adapt<UserResponse>();
#pragma warning restore CS8603
    }

    /// <summary>
    /// 更新用户基本信息。仅允许修改当前登录账号本人的资料，目标账号、启用状态与凭证列不接受入参。
    /// </summary>
    /// <param name="input">本人资料的可修改字段 / Editable profile fields of the current account</param>
    /// <returns>受影响行数 / Number of affected rows</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">当前登录账号不存在时抛出 / Thrown when the logged-in account does not exist</exception>
    [AuthenticatedOnly]
    [ApiDescriptionSettings(Name = "BaseInfo")]
    [HttpPost]
    [DisplayName("更新用户基本信息")]
    public async Task<int> UpdateBaseInfoAsync(UpdateBaseInfoRequest input)
    {
        // 关键逻辑：目标行只取登录态对应的账号，入参中的 Id 不生效，防止改写他人资料。
        var user = await _userRepository.GetFirstAsync(u => u.Id == CurrentUserContext.UserId) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        NormalizeNewUser(input);
        input.Adapt(user);
        user.Id = CurrentUserContext.UserId;
        return await _userRepository.AsUpdateable(user)
                                   // 关键逻辑：启用状态与删除标记属平台账号管理权限，本人资料接口不得改写。
                                   .IgnoreColumns(u => new { u.CreatedTime, u.CreatedId, u.Account, u.Password, u.AccountType, u.IsEnabled, u.IsDeleted, u.RowVersion, })
                                   .ExecuteCommandAsync();
    }

    /// <summary>
    /// 设置用户状态
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("设置用户状态")]
    [ApiDescriptionSettings(Name = "SetStatus")]
    public async Task<int> SetStatusAsync(UserRequest input)
    {
        var user = await _userRepository.AsQueryable().ClearFilter<ISafeEnabledFilter>()
                       .FirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        if (user.AccountType == AccountTypeEnum.SuperAdmin)
        {
            throw BusinessError.Oh(SystemUserErrorCode.ModifySuperAdminStatusForbidden);
        }

        user.IsEnabled = input.IsEnabled;
        return await _userRepository.AsUpdateable(user).UpdateColumns(u => new { u.IsEnabled, }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 授权用户角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("授权用户角色")]
    [ApiDescriptionSettings(Name = "GrantRole")]
    public async Task GrantRoleAsync(UserRoleRequest input)
    {
        //var user = await _userRepository.GetFirstAsync(u => u.Id == input.UserId) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        //if (user.AccountType == AccountTypeEnum.SuperAdmin)
        //    throw BusinessError.Oh(SystemUserErrorCode.AssignRoleToSuperAdminForbidden);

        await _userRoleService.GrantUserRoleAsync(input);
        SqlSugarFilter.ClearUserDataScopeCache(input.UserId, _userRepository.Context.CurrentConnectionConfig.ConfigId?.ToString() ?? string.Empty);
    }

    /// <summary>
    /// 修改用户密码
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [AuthenticatedOnly]
    [DisplayName("修改用户密码")]
    [ApiDescriptionSettings(Name = "ChangePwd")]
    public async Task<int> ChangePwdAsync(ChangePwdRequest input)
    {
        var user = await _userRepository.GetFirstAsync(u => u.Id == CurrentUserContext.UserId) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        if (!CryptogramUtility.VerifyPassword(input.PasswordOld, user.Password))
        {
            throw BusinessError.Oh(SystemUserErrorCode.OldPasswordMismatch);
        }

        // 验证密码强度
        if (CryptogramUtility.StrongPassword)
        {
            user.Password = Regex.IsMatch(input.PasswordNew, CryptogramUtility.PasswordStrengthValidation)
                                ? CryptogramUtility.HashPassword(input.PasswordNew)
                                : throw BusinessError.Oh(CryptogramUtility.PasswordStrengthValidationMsg);
        }
        else
        {
            user.Password = CryptogramUtility.HashPassword(input.PasswordNew);
        }

        return await _userRepository.AsUpdateable(user).UpdateColumns(u => u.Password).ExecuteCommandAsync();
    }

    /// <summary>
    /// 重置用户密码
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("重置用户密码")]
    [ApiDescriptionSettings(Name = "ResetPwd")]
    public async Task<HttpJsonResultData<ResetPwdResponse>> ResetPwdAsync(ResetPwdUserRequest input)
    {
        var user = await _userRepository.GetFirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        var password = await _systemConfigService.GetConfigValueAsync<string>(CommonConst.SysPassword);
        user.Password = CryptogramUtility.HashPassword(password);
        await _userRepository.AsUpdateable(user).UpdateColumns(u => u.Password).ExecuteCommandAsync();
        return HttpJsonResultData<ResetPwdResponse>.Success(new ResetPwdResponse
        {
            NewPassword = password,
        });
    }

    /// <summary>
    /// 获取用户拥有角色集合
    /// </summary>
    /// <param name="userId"></param>
    /// <returns></returns>
    [DisplayName("获取用户拥有角色集合")]
    [ApiDescriptionSettings(Name = "GetOwnRoleList")]
    public async Task<List<long>> GetOwnRoleListAsync(long userId)
    {
        return await _userRoleService.GetUserRoleIdListAsync(userId);
    }

}
