using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;

namespace GameFrameX.Core.Service.Role;

/// <summary>
/// 系统角色服务
/// </summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 480)]
public class RoleService : BaseSystemService
{
    private readonly SqlSugarRepository<RoleEntity> _systemRoleRepository;
    private readonly RoleMenuService _systemRoleMenuService;
    private readonly UserRoleService _systemUserRoleService;
    private readonly MenuActionScopeService _menuActionScopeService;
    private readonly IServiceProvider _serviceProvider;
    private readonly SqlSugarTransactionRunner _transactionRunner;

    public RoleService(
        CurrentUserContext currentUserContext,
        SqlSugarRepository<RoleEntity> systemRoleRepository,
        RoleMenuService systemRoleMenuService,
        UserRoleService systemUserRoleService,
        IServiceProvider serviceProvider,
        MenuActionScopeService menuActionScopeService)
        : base(currentUserContext)
    {
        _systemRoleRepository = systemRoleRepository;
        _systemRoleMenuService = systemRoleMenuService;
        _systemUserRoleService = systemUserRoleService;
        _serviceProvider = serviceProvider;
        _menuActionScopeService = menuActionScopeService;
        // 与角色仓储共用同一主库客户端：显式事务与请求级事务执行器共用静态嵌套深度，内外层复用同一事务。
        _transactionRunner = new SqlSugarTransactionRunner(systemRoleRepository.Context);
    }

    /// <summary>
    /// 获取角色分页列表。回显角色用途与应用管理员标识，供管理端区分平台角色与只读的应用角色模板。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("获取角色分页列表")]
    [ApiDescriptionSettings(Name = "Page")]
    public async Task<SqlSugarPagedList<RoleResponse>> PageAsync(PageRoleRequest input)
    {
        return await _systemRoleRepository.AsQueryable()
                                   .WhereIF(!CurrentUserContext.SuperAdmin, u => u.CreatedId == CurrentUserContext.UserId) // 若非超管，则只能操作自己创建的角色
                                   .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name))
                                   .WhereIF(!string.IsNullOrWhiteSpace(input.Code), u => (u.Code ?? string.Empty).Contains(input.Code ?? string.Empty))
                                   .OrderBy(u => u.OrderNo)
                                   .Select<RoleResponse>()
                                   .ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 获取角色列表
    /// </summary>
    /// <returns></returns>
    [DisplayName("获取角色列表")]
    [ApiDescriptionSettings(Name = "GetList")]
    public async Task<List<RoleResponse>> GetListAsync()
    {
        // 当前用户已拥有的角色集合
        var roleIdList = CurrentUserContext.SuperAdmin ? null : await _systemUserRoleService.GetUserRoleIdListAsync(CurrentUserContext.UserId);

        return await _systemRoleRepository.AsQueryable()
                                   .WhereIF(roleIdList != null, u => u.CreatedId == CurrentUserContext.UserId || roleIdList!.Contains(u.Id)) // 若非超管，则只显示自己创建和已拥有的角色
                                   .OrderBy(u => u.OrderNo).Select<RoleResponse>().ToListAsync();
    }

    /// <summary>
    /// 增加角色。平台角色只能绑定全局动作，应用角色模板只能绑定应用动作；菜单集合与用途冲突时整批拒绝，不写入角色。
    /// 应用管理员标识只对应用角色模板有意义，平台角色携带该标识时直接拒绝，不做静默丢弃。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Add")]
    [HttpPost]
    [DisplayName("增加角色")]
    public async Task AddRoleAsync(AddRoleRequest input)
    {
        await _transactionRunner.ExecuteAsync(async () =>
        {
            if (await _systemRoleRepository.IsAnyAsync(u => u.Name == input.Name && u.Code == input.Code))
            {
                throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
            }

            // 关键逻辑：用途与菜单集合的校验先于任何写入，保证冲突输入整批原子拒绝。
            NormalizeUsage(input);
            await _menuActionScopeService.EnsureRoleUsageAllowsAsync(input.Usage, input.MenuIdList ?? new List<long>());

            var newRole = await _systemRoleRepository.AsInsertable(input.Adapt<RoleEntity>()).ExecuteReturnEntityAsync();
            input.Id = newRole.Id;
            await UpdateRoleMenuAsync(newRole.Id, input.MenuIdList);
        });
    }

    /// <summary>
    /// 更新角色菜单权限
    /// </summary>
    /// <param name="roleId">角色Id / Role identifier</param>
    /// <param name="menuIdList">菜单Id集合；为空表示不改动已绑定的菜单 / Menu identifiers; empty keeps the bound menus unchanged</param>
    /// <returns></returns>
    private async Task UpdateRoleMenuAsync(long roleId, List<long>? menuIdList)
    {
        if (menuIdList == null || menuIdList.Count < 1)
        {
            return;
        }

        // 将父节点为0的菜单排除，防止前端全选异常
        var pMenuIds = await _serviceProvider.GetRequiredService<SqlSugarRepository<GlobalMenuEntity>>().AsQueryable().Where(u => menuIdList.Contains(u.Id) && u.Pid == 0).ToListAsync(u => u.Id);
        var menuIds = menuIdList.Except(pMenuIds); // 差集
        await GrantMenuAsync(new RoleMenuRequest
        {
            Id = roleId,
            MenuIdList = menuIds.ToList(),
        });
    }

    /// <summary>
    /// 更新角色。用途与管理员标识未传时保持原值；携带时按目标用途校验菜单集合，冲突则整批拒绝且不改动角色。
    /// 用途只在角色尚未绑定账号或应用成员时允许变更，已绑定的角色变更会被明确拒绝，不会把平台角色悄悄转成应用角色或反向转换。
    /// 管理员模板仍被任一应用成员持有时，不允许取消管理员标识或停用；须先在每个应用授予替代管理员并撤销旧模板成员，再维护模板。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Update")]
    [HttpPost]
    [DisplayName("更新角色")]
    public async Task UpdateRoleAsync(UpdateRoleRequest input)
    {
        await _transactionRunner.ExecuteAsync(async () =>
        {
            if (await _systemRoleRepository.IsAnyAsync(u => u.Name == input.Name && u.Code == input.Code && u.Id != input.Id))
            {
                throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
            }

            // 关键逻辑：读取角色主行快照后校验，更新按快照版本条件提交；与并发成员授予、删除、停用冲突时重试并按最新状态复查。
            var existingRole = await RowVersionGuard.ReadAsync<RoleEntity>(_systemRoleRepository.Context, input.Id) ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
            if (existingRole.IsDeleted == true)
            {
                throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
            }

            var usage = input.Usage ?? existingRole.Usage;

            // 平台角色没有应用内管理员语义：转为平台角色时标识回落为 false，显式要求“平台角色 + 管理员”则拒绝。
            var isApplicationAdministrator = usage == RoleUsageEnum.ApplicationTemplate
                ? input.IsApplicationAdministrator ?? existingRole.IsApplicationAdministrator
                : false;
            if (usage != RoleUsageEnum.ApplicationTemplate && input.IsApplicationAdministrator == true)
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }

            if (existingRole.Code == CommonConst.ApplicationAdministratorRole && (usage != RoleUsageEnum.ApplicationTemplate || !isApplicationAdministrator))
            {
                // 关键逻辑：内置应用管理员模板是创建应用的前提，不得被改成普通模板或平台角色。
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }

            if (usage != existingRole.Usage)
            {
                await EnsureUsageChangeableAsync(existingRole);
            }

            await EnsureAdministratorTemplateMaintainableAsync(existingRole, isApplicationAdministrator, input.IsEnabled);

            await _menuActionScopeService.EnsureRoleUsageAllowsAsync(usage, input.MenuIdList ?? new List<long>());

            // 关键逻辑：用途变更但未携带菜单集合时，已绑定的菜单同样必须符合新用途，否则存量菜单会绕过校验。
            if (usage != existingRole.Usage && (input.MenuIdList == null || input.MenuIdList.Count < 1))
            {
                var existingMenuIds = await _serviceProvider.GetRequiredService<SqlSugarRepository<RoleMenuEntity>>().AsQueryable()
                                               .Where(binding => binding.RoleId == input.Id)
                                               .Select(binding => binding.MenuId)
                                               .ToListAsync();
                await _menuActionScopeService.EnsureRoleUsageAllowsAsync(usage, existingMenuIds);
            }

            var patch = input.Adapt<RoleEntity>();
            patch.Usage = usage;
            patch.IsApplicationAdministrator = isApplicationAdministrator;
            // 客户端未传行版本时回退到刚加载行的当前版本：空参数与版本列比较会在 PostgreSQL 上报类型错误。
            patch.RowVersion = input.RowVersion ?? existingRole.RowVersion;
            await _systemRoleRepository.AsUpdateable(patch).IgnoreColumns(true)
                                .IgnoreColumns(u => new { u.DataScope, }).ExecuteCommandWithOptLockAsync(true);

            await UpdateRoleMenuAsync(existingRole.Id, input.MenuIdList);
            var cache = _serviceProvider.GetRequiredService<SystemCacheService>();
            cache.RemoveByPrefixKey(CacheConst.KeyUserMenu);
            cache.RemoveByPrefixKey(CacheConst.KeyUserButton);
        });
    }

    /// <summary>
    /// 删除角色。应用角色模板已被任何应用成员持有时拒绝删除，不留失效的成员关系；
    /// 内置应用管理员模板是创建应用的前提，同样禁止删除。平台角色沿用级联清理账号绑定。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [SqlSugarTransaction]
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除角色")]
    public async Task DeleteRoleAsync(DeleteRoleRequest input)
    {
        await _transactionRunner.ExecuteAsync(async () =>
        {
            // 关键逻辑：读取模板主行快照后检查成员关系，删除前按快照版本确认模板未被并发修改。成员授予同样在提交前确认模板快照，
            // 因此删除与授予并发时只有两种结果：授予先提交则删除在此或确认时被拒绝并复查失败，删除先提交则授予复查失败，不会出现成员持有已删除模板。
            var systemRole = await RowVersionGuard.ReadAsync<RoleEntity>(_systemRoleRepository.Context, input.Id) ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
            if (systemRole.IsDeleted == true)
            {
                throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
            }

            if (systemRole.Code == CommonConst.SysAdminRole)
            {
                throw BusinessError.Oh(RoleMenuErrorCode.DeleteSystemAdminRoleForbidden);
            }

            if (systemRole.Code == CommonConst.ApplicationAdministratorRole)
            {
                throw BusinessError.Oh(RoleMenuErrorCode.DeleteBuiltInApplicationAdministratorRoleForbidden);
            }

            // 成员检查复用持有模板锁的事务连接，避免额外的作用域仓储重新解析活动连接。
            if (systemRole.Usage == RoleUsageEnum.ApplicationTemplate && await _systemRoleRepository.Context.Queryable<ApplicationMemberEntity>().AnyAsync(member => member.RoleId == systemRole.Id))
            {
                throw BusinessError.Oh(RoleMenuErrorCode.RoleHeldByApplicationMember);
            }

            // 版本条件确认即删除的并发仲裁：授予方先提交时此处冲突，重试后复查到成员关系被拒绝。
            await RowVersionGuard.ConfirmUnchangedAsync(_systemRoleRepository.Context, systemRole);
            await _systemRoleRepository.DeleteAsync(systemRole);

            // 级联删除用户角色数据
            await _systemUserRoleService.DeleteUserRoleByRoleIdAsync(systemRole.Id);

            // 级联删除角色菜单数据
            await _systemRoleMenuService.DeleteRoleMenuByRoleIdAsync(systemRole.Id);
        });
    }

    /// <summary>
    /// 授权角色菜单。先校验角色用途与全部传入菜单的动作类别，平台角色混入应用动作或应用角色模板混入平台动作时整批原子拒绝。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("授权角色菜单")]
    [ApiDescriptionSettings(Name = "GrantMenu")]
    public async Task GrantMenuAsync(RoleMenuRequest input)
    {
        var role = await _systemRoleRepository.AsQueryable().Filter(null, true)
                        .FirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        await _menuActionScopeService.EnsureRoleUsageAllowsAsync(role.Usage, input.MenuIdList ?? new List<long>());

        await _systemRoleMenuService.GrantRoleMenuAsync(input);
    }

    /// <summary>
    /// 根据角色Id获取菜单Id集合。只返回该角色自身定义的菜单，不返回也不推断任何账号在应用内的成员关系。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("根据角色Id获取菜单Id集合")]
    [ApiDescriptionSettings(Name = "GetOwnMenuList")]
    public async Task<List<long>> GetOwnMenuListAsync([FromQuery] RoleRequest input)
    {
        var role = await _systemRoleRepository.AsQueryable().FirstAsync(item => item.Id == input.Id)
            ?? throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        var menuIds = await _systemRoleMenuService.GetRoleMenuIdListAsync(new List<long> { input.Id });
        return await _menuActionScopeService.FilterRoleMenuIdsAsync(role.Usage, menuIds);
    }

    /// <summary>
    /// 设置角色状态。在模板行版本条件确认的保护下复查成员，仍承载成员的管理员模板不得停用；先替换管理员并撤销旧模板成员后再操作。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("设置角色状态")]
    [ApiDescriptionSettings(Name = "SetStatus")]
    public async Task<int> SetStatusAsync(RoleRequest input)
    {
        var affected = 0;
        await _transactionRunner.ExecuteAsync(async () =>
        {
            // 与授予、更新和删除复用模板主行快照；只确认模板行，不涉及应用或账号行。
            var role = await RowVersionGuard.ReadAsync<RoleEntity>(_systemRoleRepository.Context, input.Id);
            if (role == null || role.IsDeleted == true)
            {
                return;
            }

            await EnsureAdministratorTemplateMaintainableAsync(role, role.IsApplicationAdministrator, input.IsEnabled);
            // 版本条件确认模板未被并发修改后再停用或启用；并发授予先提交时冲突重试，重试后复查到成员被拒绝。
            await RowVersionGuard.ConfirmUnchangedAsync(_systemRoleRepository.Context, role);
            role.IsEnabled = input.IsEnabled;
            affected = await _systemRoleRepository.AsUpdateable(role)
                                                 .UpdateColumns(u => u.IsEnabled)
                                                 .ExecuteCommandAsync();
            var cache = _serviceProvider.GetRequiredService<SystemCacheService>();
            cache.RemoveByPrefixKey(CacheConst.KeyUserMenu);
            cache.RemoveByPrefixKey(CacheConst.KeyUserButton);
        });
        return affected;
    }

    /// <summary>
    /// 在以模板行版本条件确认的事务中阻止已承载成员的管理员模板降级或停用，覆盖全部应用及暂时失效的成员。
    /// 先为各应用授予替代管理员并撤销旧模板成员，再维护模板；不限制普通模板和未使用模板。
    /// </summary>
    /// <param name="role">锁后读取的角色模板。</param>
    /// <param name="isApplicationAdministrator">目标管理员标识。</param>
    /// <param name="isEnabled">目标启用状态。</param>
    private async Task EnsureAdministratorTemplateMaintainableAsync(RoleEntity role, bool isApplicationAdministrator, bool isEnabled)
    {
        if (role.Usage == RoleUsageEnum.ApplicationTemplate && role.IsApplicationAdministrator
            && (!isApplicationAdministrator || !isEnabled)
            && await _systemRoleRepository.Context.Queryable<ApplicationMemberEntity>().Filter(null, true).AnyAsync(member => member.RoleId == role.Id))
        {
            throw BusinessError.Oh(RoleMenuErrorCode.ApplicationAdministratorTemplateHeld);
        }
    }

    /// <summary>
    /// 用途只允许在未绑定任何账号或应用成员时变更：已绑定的角色变更用途会让既有绑定获得另一种授权语义。
    /// </summary>
    /// <param name="existingRole">锁后的角色主行 / The locked role row</param>
    private async Task EnsureUsageChangeableAsync(RoleEntity existingRole)
    {
        if (existingRole.Usage == RoleUsageEnum.ApplicationTemplate)
        {
            if (await _systemRoleRepository.Context.Queryable<ApplicationMemberEntity>().AnyAsync(member => member.RoleId == existingRole.Id))
            {
                throw BusinessError.Oh(RoleMenuErrorCode.RoleBoundUsageImmutable);
            }

            return;
        }

        if ((await _systemUserRoleService.GetUserIdListAsync(existingRole.Id)).Count > 0)
        {
            throw BusinessError.Oh(RoleMenuErrorCode.RoleBoundUsageImmutable);
        }
    }

    /// <summary>
    /// 新建角色的用途归一：非应用角色模板一律视为平台角色；平台角色不得携带应用管理员标识。
    /// </summary>
    private static void NormalizeUsage(RoleEntity role)
    {
        if (role.Usage != RoleUsageEnum.ApplicationTemplate)
        {
            if (role.IsApplicationAdministrator)
            {
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
            }

            role.Usage = RoleUsageEnum.Platform;
        }
    }
}
