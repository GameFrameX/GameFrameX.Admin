using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Role;

[PlatformScoped]
public sealed class RoleController : BaseController
{
    private readonly RoleService _service;

    public RoleController(RoleService service)
    {
        _service = service;
    }

    /// <summary>获取角色分页列表。回显角色用途与应用管理员标识，供管理端区分平台角色与只读的应用角色模板。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取角色分页列表")]
    public Task<SqlSugarPagedList<RoleResponse>> PageAsync([FromBody] PageRoleRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>获取角色列表</summary>
    [ActionName("list")]
    [HttpGet]
    [DisplayName("获取角色列表")]
    public Task<List<RoleResponse>> GetListAsync()
    {
        return _service.GetListAsync();
    }

    /// <summary>
    /// 增加角色。平台角色只能绑定全局动作，应用角色模板只能绑定应用动作；菜单集合与用途冲突时整批拒绝，不写入角色。
    /// 应用管理员标识只对应用角色模板有意义，平台角色携带该标识时直接拒绝，不做静默丢弃。
    /// </summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("增加角色")]
    public Task AddRoleAsync([FromBody] AddRoleRequest input)
    {
        return _service.AddRoleAsync(input);
    }

    /// <summary>
    /// 更新角色。用途与管理员标识未传时保持原值；携带时按目标用途校验菜单集合，冲突则整批拒绝且不改动角色。
    /// 用途只在角色尚未绑定账号或应用成员时允许变更，已绑定的角色变更会被明确拒绝，不会把平台角色悄悄转成应用角色或反向转换。
    /// 管理员模板仍被任一应用成员持有时，不允许取消管理员标识或停用；须先在每个应用授予替代管理员并撤销旧模板成员，再维护模板。
    /// </summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新角色")]
    public Task UpdateRoleAsync([FromBody] UpdateRoleRequest input)
    {
        return _service.UpdateRoleAsync(input);
    }

    /// <summary>
    /// 删除角色。应用角色模板已被任何应用成员持有时拒绝删除，不留失效的成员关系；
    /// 内置应用管理员模板是创建应用的前提，同样禁止删除。平台角色沿用级联清理账号绑定。
    /// </summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除角色")]
    [SqlSugarTransaction]
    public Task DeleteRoleAsync([FromBody] DeleteRoleRequest input)
    {
        return _service.DeleteRoleAsync(input);
    }

    /// <summary>授权角色菜单。先校验角色用途与全部传入菜单的动作类别，平台角色混入应用动作或应用角色模板混入平台动作时整批原子拒绝。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("授权角色菜单")]
    public Task GrantMenuAsync([FromBody] RoleMenuRequest input)
    {
        return _service.GrantMenuAsync(input);
    }

    /// <summary>根据角色Id获取菜单Id集合。只返回该角色自身定义的菜单，不返回也不推断任何账号在应用内的成员关系。</summary>
    [ActionName("ownMenuList")]
    [HttpGet]
    [DisplayName("根据角色Id获取菜单Id集合")]
    public Task<List<long>> GetOwnMenuListAsync([FromQuery] RoleRequest input)
    {
        return _service.GetOwnMenuListAsync(input);
    }

    /// <summary>设置角色状态。在模板行版本条件确认的保护下复查成员，仍承载成员的管理员模板不得停用；先替换管理员并撤销旧模板成员后再操作。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("设置角色状态")]
    public Task<int> SetStatusAsync([FromBody] RoleRequest input)
    {
        return _service.SetStatusAsync(input);
    }
}
