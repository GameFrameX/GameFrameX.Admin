using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Menu.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Menu;

public sealed class GlobalMenuController : BaseController
{
    private readonly GlobalMenuService _service;

    public GlobalMenuController(GlobalMenuService service)
    {
        _service = service;
    }

    /// <summary>获取登录菜单树；角色编辑器可请求指定用途下本人已持有的动作。</summary>
    /// <param name="roleUsage">角色用途；省略时只返回导航，不返回按钮。</param>
    [ActionName("loginMenuTree")]
    [HttpGet]
    [DisplayName("获取登录菜单树")]
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    public Task<List<MenuResponse>> GetLoginMenuTreeAsync([FromQuery] RoleUsageEnum? roleUsage = null)
    {
        return _service.GetLoginMenuTreeAsync(roleUsage);
    }

    /// <summary>获取菜单列表</summary>
    [ActionName("list")]
    [HttpGet]
    [DisplayName("获取菜单列表")]
    [PlatformScoped]
    public Task<List<GlobalMenuResponse>> GetListAsync([FromQuery] MenuRequest input)
    {
        return _service.GetListAsync(input);
    }

    /// <summary>增加菜单</summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("增加菜单")]
    [PlatformScoped]
    public Task AddMenuAsync([FromBody] AddMenuRequest input)
    {
        return _service.AddMenuAsync(input);
    }

    /// <summary>更新菜单</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新菜单")]
    [PlatformScoped]
    public Task UpdateMenuAsync([FromBody] UpdateMenuRequest input)
    {
        return _service.UpdateMenuAsync(input);
    }

    /// <summary>删除菜单</summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除菜单")]
    [PlatformScoped]
    [SqlSugarTransaction]
    public Task DeleteMenuAsync([FromBody] DeleteMenuRequest input)
    {
        return _service.DeleteMenuAsync(input);
    }

    /// <summary>获取当前应用与平台的实时按钮集合，不跨应用复用账号缓存。</summary>
    [ActionName("ownButtonPermList")]
    [HttpGet]
    [DisplayName("获取按钮权限集合")]
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    public Task<List<string>> GetOwnButtonPermListAsync()
    {
        return _service.GetOwnButtonPermListAsync();
    }

    /// <summary>获取本人当前应用及平台的实时合法菜单Id集合；成员撤权在下一次请求生效。</summary>
    [ActionName("ownMenuIdList")]
    [HttpGet]
    [DisplayName("获取已授权菜单Id集合")]
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Optional)]
    public Task<List<long>> GetOwnMenuIdListAsync()
    {
        return _service.GetOwnMenuIdListAsync();
    }

    /// <summary>
    /// 获取端点权限目录：(HttpMethod, RoutePath) → GameFrameX.Core.Authorization.EndpointPermissionEntry。
    ///
    /// 由 `ApiEndpointCatalogSync` 启动时构建并预热；此处请求期按需返回缓存，缓存缺失则即时重建。
    /// </summary>
    [ActionName("endpointPermissionMapAsync")]
    [HttpGet]
    [DisplayName("获取端点权限目录")]
    [PlatformScoped]
    public Task<Dictionary<string, EndpointPermissionEntry>> GetEndpointPermissionMapAsync()
    {
        return _service.GetEndpointPermissionMapAsync();
    }
}
