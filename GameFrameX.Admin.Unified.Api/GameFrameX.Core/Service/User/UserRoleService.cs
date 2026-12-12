using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Service.User;

/// <summary>
/// 系统用户角色服务
/// </summary>
public class UserRoleService
{
    private readonly SqlSugarRepository<UserRoleEntity> _systemUserRoleRepository;
    private readonly SqlSugarRepository<RoleEntity> _roleRepository;
    private readonly SystemCacheService _systemCacheService;
    private readonly SqlSugarTransactionRunner _transactionRunner;

    public UserRoleService(SqlSugarRepository<UserRoleEntity> systemUserRoleRepository,
        SqlSugarRepository<RoleEntity> roleRepository,
        SystemCacheService systemCacheService,
        SqlSugarTransactionRunner transactionRunner)
    {
        _systemUserRoleRepository = systemUserRoleRepository;
        _roleRepository = roleRepository;
        _systemCacheService = systemCacheService;
        _transactionRunner = transactionRunner;
    }

    /// <summary>
    /// 授权用户平台角色。应用角色模板只能经目标应用的成员关系生效，不得绑定为账号的平台角色；角色集合整批校验后才写入。
    /// </summary>
    /// <param name="input">后台账号与平台角色集合 / Back-office account and platform role set</param>
    /// <returns>异步任务 / Async task</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">角色集合含应用角色模板或不存在的角色时抛出 / Thrown when the role set contains an application role template or a missing role</exception>
    public async Task GrantUserRoleAsync(UserRoleRequest input)
    {
        var roleIdList = (input.RoleIdList ?? new List<long>()).Where(id => id > 0).Distinct().ToList();
        if (roleIdList.Count > 0)
        {
            var platformRoleIds = await _roleRepository.AsQueryable()
                                                   .Where(role => roleIdList.Contains(role.Id) && role.Usage == RoleUsageEnum.Platform)
                                                   .Select(role => role.Id)
                                                   .ToListAsync();
            if (platformRoleIds.Count != roleIdList.Count)
            {
                throw BusinessError.Oh(AuthErrorCode.Unauthorized);
            }
        }

        await _transactionRunner.ExecuteAsync(async () =>
        {
            await _systemUserRoleRepository.DeleteAsync(u => u.UserId == input.UserId);

            if (roleIdList.Count > 0)
            {
                var roles = roleIdList.Select(u => new UserRoleEntity
                {
                    UserId = input.UserId,
                    RoleId = u,
                }).ToList();
                await _systemUserRoleRepository.InsertRangeAsync(roles);
            }
            _systemCacheService.Remove(CacheConst.KeyUserMenu + input.UserId);
            _systemCacheService.Remove(CacheConst.KeyUserButton + input.UserId);
        });
    }

    /// <summary>
    /// 根据角色Id删除用户角色
    /// </summary>
    /// <param name="roleId"></param>
    /// <returns></returns>
    public async Task DeleteUserRoleByRoleIdAsync(long roleId)
    {
        await _systemUserRoleRepository.AsQueryable()
                                .Where(u => u.RoleId == roleId)
                                .Select(u => u.UserId)
                                .ForEachAsync(userId =>
                                {
                                    _systemCacheService.Remove(CacheConst.KeyUserMenu + userId);
                                    _systemCacheService.Remove(CacheConst.KeyUserButton + userId);
                                });

        await _systemUserRoleRepository.DeleteAsync(u => u.RoleId == roleId);
    }

    /// <summary>
    /// 根据用户Id删除用户角色
    /// </summary>
    /// <param name="userId"></param>
    /// <returns></returns>
    public async Task DeleteUserRoleByUserIdAsync(long userId)
    {
        await _systemUserRoleRepository.DeleteAsync(u => u.UserId == userId);
        _systemCacheService.Remove(CacheConst.KeyUserMenu + userId);
        _systemCacheService.Remove(CacheConst.KeyUserButton + userId);
    }

    /// <summary>
    /// 根据用户Id获取角色集合
    /// </summary>
    /// <param name="userId"></param>
    /// <returns></returns>
    public async Task<List<RoleResponse>> GetUserRoleListAsync(long userId)
    {
        var systemUserRoleList = await _systemUserRoleRepository.AsQueryable()
                                                         .Includes(u => u.RoleEntity)
                                                         .Where(u => u.UserId == userId).ToListAsync();
        // 账号的平台角色输出不能混入应用模板；模板只能通过当前应用成员关系生效。
        return systemUserRoleList.Where(u => u.RoleEntity != null && u.RoleEntity.Usage == RoleUsageEnum.Platform
            && u.RoleEntity.IsEnabled != false && u.RoleEntity.IsDeleted != true)
            .Select(u => u.RoleEntity.Adapt<RoleResponse>()).ToList();
    }

    /// <summary>
    /// 根据用户Id获取角色Id集合
    /// </summary>
    /// <param name="userId"></param>
    /// <returns></returns>
    public async Task<List<long>> GetUserRoleIdListAsync(long userId)
    {
        return await _systemUserRoleRepository.AsQueryable()
                                       .InnerJoin<RoleEntity>((userRole, role) => userRole.RoleId == role.Id)
                                       .Where((userRole, role) => userRole.UserId == userId)
                                       .Where((userRole, role) => role.Usage == RoleUsageEnum.Platform
                                           && (role.IsEnabled == null || role.IsEnabled == true)
                                           && (role.IsDeleted == null || role.IsDeleted == false))
                                       .Select((userRole, role) => userRole.RoleId).ToListAsync();
    }

    /// <summary>
    /// 根据角色Id获取用户Id集合
    /// </summary>
    /// <param name="roleId"></param>
    /// <returns></returns>
    public async Task<List<long>> GetUserIdListAsync(long roleId)
    {
        return await _systemUserRoleRepository.AsQueryable()
                                       .Where(u => u.RoleId == roleId).Select(u => u.UserId).ToListAsync();
    }
}