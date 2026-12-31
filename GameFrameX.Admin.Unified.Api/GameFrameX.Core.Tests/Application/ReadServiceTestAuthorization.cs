using System.Security.Claims;
using System.Reflection;
using GameFrameX.Core.Api;
using GameFrameX.Application.ServerCenter.GameArea;
using Microsoft.AspNetCore.Mvc.Routing;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>既有服务算法测试使用真实身份、应用和授权表，不绕过读取守卫。</summary>
internal sealed class ReadServiceTestAuthorization : IDisposable
{
    internal const long ApplicationId = 712001;
    private const long UserId = 712002;
    private readonly HttpContext? _previous = new HttpContextAccessor().HttpContext;

    private readonly long _applicationId;
    private readonly long _userId;
    private readonly ISqlSugarClient _db;
    private long _identity = 712010;

    internal ReadServiceTestAuthorization(ISqlSugarClient db, params string[] routes)
        : this(db, ApplicationId, UserId, routes)
    {
    }

    internal ReadServiceTestAuthorization(ISqlSugarClient db, long applicationId, params string[] routes)
        : this(db, applicationId, UserId, routes)
    {
    }

    internal ReadServiceTestAuthorization(ISqlSugarClient db, long applicationId, long userId, params string[] routes)
    {
        _db = db;
        _userId = userId;
        _applicationId = applicationId;
        db.CodeFirst.InitTables(typeof(UserEntity), typeof(SystemUserEntity), typeof(ApplicationEntity), typeof(ApplicationMemberEntity),
            typeof(RoleEntity), typeof(RoleMenuEntity), typeof(GlobalMenuEntity), typeof(GlobalMenuEndpointEntity), typeof(GlobalApiEndpointEntity));
        Insert(db, new UserEntity { Id = userId, Account = "read-test", IsEnabled = true, IsDeleted = false });
        if (!db.Queryable<ApplicationEntity>().ClearFilter().Any(item => item.Id == applicationId)) Insert(db, new ApplicationEntity { Id = applicationId, Name = "read-test", Code = "read_test", IsEnabled = true, IsDeleted = false });
        Insert(db, new RoleEntity { Id = 712003, Name = "read-test", Code = "read_test", Usage = RoleUsageEnum.ApplicationTemplate, IsEnabled = true, IsDeleted = false });
        Insert(db, new ApplicationMemberEntity { Id = 712004, ApplicationId = applicationId, UserId = userId, RoleId = 712003 });
        foreach (var route in routes.Distinct()) Grant(route, Method(route));
    }

    internal void Grant(string route, string method)
    {
        var endpointId = _identity++;
        var menuId = _identity++;
        Insert(_db, new GlobalApiEndpointEntity { Id = endpointId, HttpMethod = method, RoutePath = route.ToLowerInvariant(), IsEnabled = true, IsOrphan = false });
        Insert(_db, new GlobalMenuEntity { Id = menuId, Key = "fixture:" + route, Title = route, Type = MenuTypeEnum.Button, IsEnabled = true });
        Insert(_db, new GlobalMenuEndpointEntity { Id = _identity++, MenuId = menuId, EndpointId = endpointId });
        Insert(_db, new RoleMenuEntity { Id = _identity++, RoleId = 712003, MenuId = menuId });
    }

    // Resolve the verb from the same action and route convention as the Admin host.
    internal static string Method(string route)
    {
        var controller = route.Split('/')[1];
        var type = new[] { typeof(IAdminApiController).Assembly, typeof(GameAreaService).Assembly }
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Single(candidate => typeof(IAdminApiController).IsAssignableFrom(candidate)
                                 && AdminApiRouteNaming.ControllerRouteSegment(candidate).Equals(controller, StringComparison.OrdinalIgnoreCase));
        var action = type.GetMethods().Single(method => !method.IsSpecialName && method.DeclaringType != typeof(object)
                                                                              && AdminApiRouteNaming.BuildRoutePath(type, method).Equals(route, StringComparison.OrdinalIgnoreCase));
        return action.GetCustomAttribute<HttpMethodAttribute>(true)?.HttpMethods.Single() ?? AdminApiRouteNaming.GetDefaultHttpMethod(action);
    }

    internal void Enter(string route)
    {
        Enter(route, _userId, _applicationId);
    }

    internal T For<T>(string route, T service)
    {
        Enter(route);
        return service;
    }

    internal static void Enter(string route, long userId, long applicationId, AccountTypeEnum accountType = AccountTypeEnum.SystemAdmin)
    {
        var method = Method(route);
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimConst.UserId, userId.ToString()), new Claim(ClaimConst.AccountType, ((int)accountType).ToString()) }, "fixture"))
        };
        context.Request.Method = method;
        context.Request.Path = "/" + route;
        if (applicationId > 0) context.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = applicationId.ToString();
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), 0, new EndpointMetadataCollection(new HttpMethodMetadata(new[] { method })), route));
        new HttpContextAccessor().HttpContext = context;
    }

    internal static void Insert<T>(ISqlSugarClient db, T row) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
            if (property.GetValue(row) == null)
                property.SetValue(row, string.Empty);

        db.Insertable(row).ExecuteCommand();
    }

    public void Dispose()
    {
        new HttpContextAccessor().HttpContext = _previous;
    }
}