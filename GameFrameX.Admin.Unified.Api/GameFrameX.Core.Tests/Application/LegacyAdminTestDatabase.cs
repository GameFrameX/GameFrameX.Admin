using System.Security.Claims;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>存量服务回归的专属 PostgreSQL 库及显式动作授权。调用仍经过生产 guard，不预填授权结果。</summary>
internal sealed class LegacyAdminTestDatabase : IDisposable
{
    private const long Actor = 80001;
    private const long Role = 80002;
    private readonly PostgresTestDatabase _postgres;
    private readonly HttpContextAccessor _accessor = new();
    private readonly HttpContext? _previous;
    private long _identity = 81000;

    public SqlSugarScope MainDb { get; }
    public long ApplicationId { get; } = 80003;

    public LegacyAdminTestDatabase(params string[] routes)
    {
        Assert.True(PostgresTestDatabase.TryCreate(out var postgres, out var reason, "gfx_legacy_admin"), reason);
        _postgres = postgres!;
        _previous = _accessor.HttpContext;
        var config = _postgres.BuildDbConfig("main", enableSeed: false);
        // 服务夹具沿用 ClientApiTestDb 的无二级缓存配置，授权查询始终直读本库。
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        MainDb = new SqlSugarScope(new List<ConnectionConfig> { config });
        try
        {
            MainDb.Aop.DataExecuting = SqlSugarAopHelper.HandleBaseAudit;
            SqlSugarUnifiedConfig.ConfigureBaseFilters(MainDb);
            SqlSugarUnifiedConfig.ConfigureClientFilters(MainDb);
            InitBusinessTables(typeof(ApplicationEntity), typeof(ApplicationMemberEntity), typeof(RoleEntity), typeof(RoleMenuEntity),
                typeof(UserEntity), typeof(SystemUserEntity), typeof(GlobalApiEndpointEntity), typeof(GlobalMenuEntity), typeof(GlobalMenuEndpointEntity));
            Insert(new ApplicationEntity { Id = ApplicationId, Code = "legacy-admin", Name = "Legacy Admin" });
            Insert(new UserEntity { Id = Actor, Account = "legacy-operator", AccountType = AccountTypeEnum.SystemAdmin });
            Insert(new RoleEntity { Id = Role, Name = "Explicit legacy actions", Code = "legacy-actions", Usage = RoleUsageEnum.ApplicationTemplate });
            Insert(new ApplicationMemberEntity { ApplicationId = ApplicationId, UserId = Actor, RoleId = Role });
            foreach (var route in routes.Distinct()) Grant(route);
            Console.WriteLine($"Legacy admin test database: {_postgres.DatabaseName}");
        }
        catch { Dispose(); throw; }
    }

    public void InitBusinessTables(params Type[] types) => MainDb.CodeFirst.InitTables(types);
    public Repository<T> Repository<T>() where T : EntityBase, new() => new(MainDb);

    private void Grant(string route)
    {
        var endpoint = Insert(new GlobalApiEndpointEntity
        {
            HttpMethod = Method(route), RoutePath = "api/" + route.ToLowerInvariant(), IsOrphan = false,
        });
        var menu = Insert(new GlobalMenuEntity { Type = MenuTypeEnum.Button, Key = route.Replace('/', ':'), Title = route });
        Insert(new GlobalMenuEndpointEntity { EndpointId = endpoint.Id, MenuId = menu.Id });
        Insert(new RoleMenuEntity { RoleId = Role, MenuId = menu.Id });
    }

    private static string Method(string route) => route.EndsWith("/detail", StringComparison.Ordinal)
        || route.EndsWith("/available", StringComparison.Ordinal) ? "GET" : "POST";

    private void Request(string route)
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimConst.UserId, Actor.ToString()), new Claim(ClaimConst.Account, "legacy-operator"),
            new Claim(ClaimConst.AccountType, ((int)AccountTypeEnum.SystemAdmin).ToString()),
        }, "legacy-test"));
        context.Request.Method = Method(route);
        context.Request.Path = "/api/" + route;
        context.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = ApplicationId.ToString();
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("api/" + route), 0,
            new EndpointMetadataCollection(new HttpMethodMetadata(new[] { Method(route) })), route));
        _accessor.HttpContext = context;
    }

    // 非 async：在调用方执行上下文设置请求，使生产 HttpContextAccessor 和 CurrentUserContext 读取同一身份。
    public Task<T> CallAsync<T>(string route, Func<Task<T>> action) { Request(route); return action(); }
    public Task CallAsync(string route, Func<Task> action) { Request(route); return action(); }

    public async Task AssertDeniedAsync(string route, Func<Task> action)
    {
        MainDb.Deleteable<ApplicationMemberEntity>().Where(x => x.ApplicationId == ApplicationId && x.UserId == Actor).ExecuteCommand();
        try
        {
            var absent = await Assert.ThrowsAsync<BusinessException>(() => CallAsync(route, action));
            Assert.Equal(404, absent.HttpStatusCode);
            Assert.Equal(20000001, absent.Code);
        }
        finally { Insert(new ApplicationMemberEntity { ApplicationId = ApplicationId, UserId = Actor, RoleId = Role }); }
        var grants = MainDb.Queryable<RoleMenuEntity>().Where(x => x.RoleId == Role).ToList();
        MainDb.Deleteable<RoleMenuEntity>().Where(x => x.RoleId == Role).ExecuteCommand();
        try
        {
            var forbidden = await Assert.ThrowsAsync<BusinessException>(() => CallAsync(route, action));
            Assert.Equal(403, forbidden.HttpStatusCode);
            Assert.Equal(20100004, forbidden.Code);
        }
        finally { MainDb.Insertable(grants).ExecuteCommand(); }
    }

    public T Insert<T>(T entity) where T : EntityBase, new()
    {
        if (entity.Id == 0) entity.Id = ++_identity;
        entity.IsEnabled ??= true;
        entity.IsDeleted ??= false;
        entity.RowVersion ??= 0;
        foreach (var property in typeof(T).GetProperties().Where(x => x.PropertyType == typeof(string) && x.CanWrite))
            if (property.GetValue(entity) == null) property.SetValue(entity, string.Empty);
        MainDb.Insertable(entity).ExecuteCommand();
        return entity;
    }

    public GameAreaClassifyEntity SeedAreaClassify(long id)
    {
        InitBusinessTables(typeof(GameAreaClassifyEntity));
        return Insert(new GameAreaClassifyEntity
        {
            Id = id, ApplicationId = ApplicationId, Name = "Asia", DockerPassword = "password",
        });
    }

    public GameAreaEntity SeedArea(long id, long classifyId, bool isEnabled = true)
    {
        InitBusinessTables(typeof(GameAreaEntity));
        return Insert(new GameAreaEntity
        {
            Id = id, ApplicationId = ApplicationId, ClassifyId = classifyId, Name = $"Area-{id}", IsEnabled = isEnabled,
        });
    }

    public GameUserEntity SeedUser(long id, string userName = "player")
    {
        InitBusinessTables(typeof(GameUserEntity), typeof(GameAppPlayerProfileEntity));
        var user = Insert(new GameUserEntity { Id = id, UserName = userName, Name = userName, Status = GameUserStatus.Active });
        Insert(new GameAppPlayerProfileEntity { ApplicationId = ApplicationId, UserId = id });
        return user;
    }

    public GameRoleEntity SeedRole(long id, long userId, long areaId, string name)
    {
        InitBusinessTables(typeof(GameRoleEntity));
        return Insert(new GameRoleEntity { Id = id, UserId = userId, AreaId = areaId, Name = name });
    }

    public void Dispose()
    {
        _accessor.HttpContext = _previous;
        MainDb.Dispose();
        _postgres.Dispose();
    }
}
