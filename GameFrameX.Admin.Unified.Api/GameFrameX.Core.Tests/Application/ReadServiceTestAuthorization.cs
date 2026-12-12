using System.Security.Claims;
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

    internal ReadServiceTestAuthorization(ISqlSugarClient db, params string[] routes)
    {
        db.CodeFirst.InitTables(typeof(UserEntity), typeof(SystemUserEntity), typeof(ApplicationEntity), typeof(ApplicationMemberEntity),
            typeof(RoleEntity), typeof(RoleMenuEntity), typeof(GlobalMenuEntity), typeof(GlobalMenuEndpointEntity), typeof(GlobalApiEndpointEntity));
        Insert(db, new UserEntity { Id = UserId, Account = "read-test", IsEnabled = true, IsDeleted = false });
        Insert(db, new ApplicationEntity { Id = ApplicationId, Name = "read-test", Code = "read_test", IsEnabled = true, IsDeleted = false });
        Insert(db, new RoleEntity { Id = 712003, Name = "read-test", Code = "read_test", Usage = RoleUsageEnum.ApplicationTemplate, IsApplicationAdministrator = true, IsEnabled = true, IsDeleted = false });
        Insert(db, new ApplicationMemberEntity { Id = 712004, ApplicationId = ApplicationId, UserId = UserId, RoleId = 712003 });
        long id = 712010;
        foreach (var route in routes)
            Insert(db, new GlobalApiEndpointEntity { Id = id++, HttpMethod = "POST", RoutePath = route.ToLowerInvariant(), IsEnabled = true, IsOrphan = false });
    }

    internal void Enter(string route)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimConst.UserId, UserId.ToString()), new Claim(ClaimConst.AccountType, ((int)AccountTypeEnum.SystemAdmin).ToString()) }, "read-test")),
        };
        context.Request.Method = "POST";
        context.Request.Path = "/" + route;
        context.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = ApplicationId.ToString();
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), 0, EndpointMetadataCollection.Empty, route));
        new HttpContextAccessor().HttpContext = context;
    }

    internal static void Insert<T>(ISqlSugarClient db, T row) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
            if (property.GetValue(row) == null) property.SetValue(row, string.Empty);
        db.Insertable(row).ExecuteCommand();
    }

    public void Dispose() => new HttpContextAccessor().HttpContext = _previous;
}
