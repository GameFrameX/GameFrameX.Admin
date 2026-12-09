using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Orm.Entity.Filter;

namespace GameFrameX.Core.Service.User;

/// <summary>
/// 用户服务
/// </summary>
[ApiDescriptionSettings(Order = 490)]
public class UserService : BaseSystemService
{
    private readonly SqlSugarRepository<UserEntity> _userRepository;
    private readonly UserRoleService _userRoleService;
    private readonly SystemConfigService _systemConfigService;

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
    /// 删除用户
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除用户")]
    public async Task DeleteUserAsync(DeleteUserRequest input)
    {
        var user = await _userRepository.GetFirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        if (user.AccountType == AccountTypeEnum.SuperAdmin)
        {
            throw BusinessError.Oh(SystemUserErrorCode.DeleteSuperAdminForbidden);
        }

        if (user.Id == CurrentUserContext.UserId)
        {
            throw BusinessError.Oh(SystemUserErrorCode.DeleteSelfForbidden);
        }

        await _userRepository.DeleteAsync(user);

        // 删除用户角色
        await _userRoleService.DeleteUserRoleByUserIdAsync(input.Id);

    }

    /// <summary>
    /// 查看用户基本信息
    /// </summary>
    /// <returns></returns>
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
    /// 更新用户基本信息
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "BaseInfo")]
    [HttpPost]
    [DisplayName("更新用户基本信息")]
    public async Task<int> UpdateBaseInfoAsync(UserEntity user)
    {
        return await _userRepository.AsUpdateable(user)
                                   .IgnoreColumns(u => new { u.CreatedTime, u.Account, u.Password, u.AccountType, }).ExecuteCommandAsync();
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
