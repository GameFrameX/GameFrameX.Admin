using GameFrameX.Core.Service;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.Logging;

/// <summary>为应用审计建立真实成员及来源读权，为独立平台入口建立有效超级管理员和平台端点。</summary>
internal sealed class AuditLogTestAuthorization : IDisposable
{
    private const long PlatformUser = 713000;
    private readonly ReadServiceTestAuthorization _application;

    public AuditLogTestAuthorization(ISqlSugarClient db)
    {
        var routes = new List<string> { "api/gameMail/page" };
        long endpointId = 713010;
        foreach (var domain in new[] { "Visit", "Operation", "Exception", "Diff" })
        {
            var actions = domain is "Operation" or "Exception" ? new[] { "page", "clear", "export" } : new[] { "page", "clear" };
            routes.AddRange(actions.Select(action => $"api/log{domain}/{action}"));
        }

        _application = new ReadServiceTestAuthorization(db, routes.ToArray());
        ReadServiceTestAuthorization.Insert(db, new SystemUserEntity
        {
            Id = PlatformUser, Account = "audit-platform", AccountType = AccountTypeEnum.SuperAdmin, IsEnabled = true, IsDeleted = false
        });
        foreach (var route in routes.Where(r => r.StartsWith("api/log")).Select(r => r.Replace("api/log", "api/globalLog")))
        {
            ReadServiceTestAuthorization.Insert(db, new GlobalApiEndpointEntity
            {
                Id = endpointId++, RoutePath = route.ToLowerInvariant(), HttpMethod = ReadServiceTestAuthorization.Method(route),
                IsEnabled = true, IsPlatformScoped = true, IsDeleted = false
            });
        }
    }

    public T For<T>(T service, string action) where T : class
    {
        // 平台日志服务继承应用日志服务，调用方可能以基类类型持有实例。
        var controllerBase = typeof(AdminController<>).MakeGenericType(service.GetType());
        var descriptor = Architecture.AdminEndpointGoldenSnapshotTests.Actions.Value.Single(candidate =>
            string.Equals(candidate.ActionName, action, StringComparison.OrdinalIgnoreCase)
            && candidate.ControllerTypeInfo.BaseType == controllerBase);
        var route = descriptor.AttributeRouteInfo!.Template!;
        if (descriptor.ControllerName.StartsWith("GlobalLog", StringComparison.Ordinal))
        {
            ReadServiceTestAuthorization.Enter(route, PlatformUser, 0, AccountTypeEnum.SuperAdmin);
        }
        else
        {
            _application.Enter(route);
        }

        return service;
    }

    public void Dispose()
    {
        _application.Dispose();
    }
}