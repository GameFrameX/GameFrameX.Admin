using GameFrameX.Core.Authorization.Diagnostics;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Global;
using GameFrameX.Web.Api.Authorization;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace GameFrameX.Web.Api.Handlers.Diagnostics;

/// <summary>
/// 菜单权限/endpoint 绑定漂移诊断薄壳服务。
/// <para>把 DB（<see cref="GlobalApiEndpointEntity"/> / <see cref="GlobalMenuEndpointEntity"/> / <see cref="GlobalMenuEntity"/>）
/// 与 ASP.NET Core MVC 活端点（<see cref="IActionDescriptorCollectionProvider"/>）
/// 投影成 <see cref="BindingDiagnosticsRequest"/> 快照，委托 <see cref="MenuEndpointBindingDiagnosticsEngine"/> 产出报告。</para>
/// <para><b>只读、不写 DB、不触发</b><see cref="ApiEndpointCatalogSync"/>。采集口径与启动同步器保持一致。</para>
/// </summary>
public sealed class MenuEndpointBindingDiagnosticsService
{
    private readonly SqlSugarRepository<GlobalApiEndpointEntity> _endpointRepository;
    private readonly SqlSugarRepository<GlobalMenuEndpointEntity> _bindingRepository;
    private readonly SqlSugarRepository<GlobalMenuEntity> _menuRepository;
    private readonly IActionDescriptorCollectionProvider _actionDescriptors;

    public MenuEndpointBindingDiagnosticsService(
        SqlSugarRepository<GlobalApiEndpointEntity> endpointRepository,
        SqlSugarRepository<GlobalMenuEndpointEntity> bindingRepository,
        SqlSugarRepository<GlobalMenuEntity> menuRepository,
        IActionDescriptorCollectionProvider actionDescriptors)
    {
        _endpointRepository = endpointRepository;
        _bindingRepository = bindingRepository;
        _menuRepository = menuRepository;
        _actionDescriptors = actionDescriptors;
    }

    /// <summary>
    /// 采集当前 DB + 活端点快照并执行诊断。
    /// </summary>
    public async Task<BindingDiagnosticsReport> DiagnoseAsync()
    {
        var input = new BindingDiagnosticsRequest
        {
            LiveEndpoints = CollectLiveEndpoints(),
            EndpointRows = await _endpointRepository.AsQueryable()
                .Select(u => new EndpointRowSnapshot
                {
                    Id = u.Id,
                    HttpMethod = u.HttpMethod,
                    RoutePath = u.RoutePath,
                    IsPublic = u.IsPublic,
                    IsAuthenticatedOnly = u.IsAuthenticatedOnly,
                    IsOrphan = u.IsOrphan,
                    IsEnabled = u.IsEnabled == true
                })
                .ToListAsync(),
            Bindings = await _bindingRepository.AsQueryable()
                .Select(u => new BindingSnapshot
                {
                    MenuId = u.MenuId,
                    EndpointId = u.EndpointId,
                    IsAuto = u.IsAuto
                })
                .ToListAsync(),
            Menus = await _menuRepository.AsQueryable()
                .Select(u => new MenuSnapshot
                {
                    Id = u.Id,
                    Type = (int)u.Type,
                    Permission = u.Permission,
                    IsEnabled = u.IsEnabled == true,
                    IsDeleted = u.IsDeleted == true
                })
                .ToListAsync()
        };

        return MenuEndpointBindingDiagnosticsEngine.Diagnose(input);
    }

    private List<LiveEndpointSnapshot> CollectLiveEndpoints()
    {
        return AdminApiEndpointMetadata.Enumerate(_actionDescriptors)
            .Select(endpoint => new LiveEndpointSnapshot
            {
                HttpMethod = endpoint.Method,
                RoutePath = endpoint.Path,
                IsPublic = AdminApiEndpointMetadata.GetAuthorization(endpoint.Action).IsPublic,
                Controller = endpoint.Action.ControllerName,
                Action = endpoint.Action.ActionName
            }).ToList();
    }
}
