using System.Security.Claims;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 应用授权测试宿主：真实 SqlSugar 单主库（建表 + 菜单种子 + 首装引导）+ 真实服务实例 + 可切换的登录态。
/// 默认使用 SQLite 临时文件库；传入 PostgreSQL 连接配置时使用同一个真实实例。
/// </summary>
public sealed class ApplicationTestHost : IDisposable
{
    public const long OperatorA = 2001;
    public const long OperatorB = 2002;
    public const long Member = 2003;
    public const long Outsider = 2004;
    public const long SuperAdministrator = 9001;

    private static readonly Type[] EntityTypes =
    {
        typeof(SystemUserEntity),
        typeof(GlobalMenuEntity),
        typeof(GlobalMenuSeedData),
        typeof(GlobalMenuEndpointEntity),
        typeof(GlobalApiEndpointEntity),
        typeof(UserEntity),
        typeof(RoleEntity),
        typeof(RoleMenuEntity),
        typeof(UserRoleEntity),
        typeof(ApplicationEntity),
        typeof(ApplicationMemberEntity),
        typeof(SystemConfigEntity),
        typeof(GameFrameX.Entity.Log.SystemLogOperationEntity),
        typeof(GameFrameX.Entity.Log.LogOperationEntity),
    };

    private DbConnectionConfig _config = null!;
    private readonly List<IDisposable> _sessions = new();
    private readonly List<string> _dbPaths = new();
    private readonly ApplicationTestHttpContextAccessor _httpContextAccessor = new()
    {
        HttpContext = new DefaultHttpContext(),
    };

    public ApplicationTestHost()
    {
        SqlSugarCache.Configure(new FakeCache());
        var dbPath = Path.Combine(Path.GetTempPath(), $"gfx_application_{Guid.NewGuid():N}.db");
        _dbPaths.Add(dbPath);
        Initialize(new DbConnectionConfig
        {
            ConfigId = "main",
            DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={dbPath}",
            DbSettings = new DbSettings { EnableInitDb = true, EnableDiffLog = false, },
            TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false, },
            SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false, },
            AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit, },
        });
    }

    /// <summary>
    /// 使用调用方给定的主库连接配置创建宿主，用于真实 PostgreSQL 并发验证。
    /// </summary>
    public ApplicationTestHost(DbConnectionConfig config)
    {
        SqlSugarCache.Configure(new FakeCache());
        Initialize(config);
    }

    public ISqlSugarClient Db { get; private set; } = null!;

    public CurrentUserContext CurrentUserContext { get; private set; } = null!;

    public ApplicationAuthorizationService Authorization { get; private set; } = null!;

    public ApplicationService Applications { get; private set; } = null!;

    public ApplicationMemberService Members { get; private set; } = null!;

    public RoleService Roles { get; private set; } = null!;

    public RoleMenuService RoleMenus { get; private set; } = null!;

    public UserRoleService UserRoles { get; private set; } = null!;

    public UserService Users { get; private set; } = null!;

    /// <summary>
    /// 创建独立会话：独立数据库连接与独立登录态，和主会话共用同一个库，用于并发场景。
    /// </summary>
    public ApplicationTestSession CreateSession()
    {
        var session = new ApplicationTestSession(_config);
        _sessions.Add(session);
        return session;
    }

    /// <summary>
    /// 切换当前登录态。业务管理员取业务账号类型，超管取超管账号类型。
    /// </summary>
    public void SignIn(long userId, bool superAdministrator = false)
    {
        _httpContextAccessor.HttpContext = ApplicationTestSession.BuildPrincipal(userId, superAdministrator);
    }

    public void SignOut()
    {
        _httpContextAccessor.HttpContext = new DefaultHttpContext();
    }

    public async Task SeedBusinessUserAsync(long userId, string account)
    {
        var user = new UserEntity
        {
            Id = userId,
            Account = account,
            Password = string.Empty,
            AccountType = AccountTypeEnum.SystemAdmin,
            RealName = account,
            IsEnabled = true,
            IsDeleted = false,
        };
        FillEmptyStrings(user);
        await Db.Insertable(user).ExecuteCommandAsync();
    }

    public async Task SeedSuperAdministratorAsync(long userId, string account)
    {
        var user = new SystemUserEntity
        {
            Id = userId,
            Account = account,
            Password = string.Empty,
            AccountType = AccountTypeEnum.SuperAdmin,
            RealName = account,
            IsEnabled = true,
            IsDeleted = false,
        };
        FillEmptyStrings(user);
        await Db.Insertable(user).ExecuteCommandAsync();
    }

    public async Task<long> SeedTemplateRoleAsync(string code, params long[] menuIds)
    {
        var role = new RoleEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Name = code,
            Code = code,
            Usage = RoleUsageEnum.ApplicationTemplate,
            IsEnabled = true,
        };
        await Db.Insertable(role).ExecuteCommandAsync();
        await Db.Insertable(menuIds.Select(menuId => new RoleMenuEntity { RoleId = role.Id, MenuId = menuId, }).ToList()).ExecuteCommandAsync();
        return role.Id;
    }

    public async Task SeedButtonAsync(long menuId, string key, long parentId = 0, bool hidden = false)
    {
        await Db.Insertable(new GlobalMenuEntity
        {
            Id = menuId,
            Pid = parentId,
            Type = parentId == 0 ? MenuTypeEnum.Menu : MenuTypeEnum.Button,
            Key = key,
            Title = key,
            IsHide = hidden,
            IsEnabled = true,
            IsDeleted = false,
        }).ExecuteCommandAsync();
    }

    public async Task<long> SeedEndpointAsync(string method, string routePath, bool platformScoped, params long[] boundMenuIds)
    {
        var endpoint = new GlobalApiEndpointEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            HttpMethod = method,
            RoutePath = routePath,
            IsPlatformScoped = platformScoped,
            IsEnabled = true,
            IsDeleted = false,
        };
        await Db.Insertable(endpoint).ExecuteCommandAsync();
        await Db.Insertable(boundMenuIds.Select(menuId => new GlobalMenuEndpointEntity { MenuId = menuId, EndpointId = endpoint.Id, }).ToList()).ExecuteCommandAsync();
        return endpoint.Id;
    }

    public async Task<long> SeedApplicationAsync(string code)
    {
        SignIn(SuperAdministrator, superAdministrator: true);
        var application = await Applications.AddAsync(new AddApplicationRequest { Name = code, Code = code, });
        return application.Id;
    }

    public async Task GrantFromSuperAdministratorAsync(long applicationId, long userId, params long[] roleIds)
    {
        SignIn(SuperAdministrator, superAdministrator: true);
        await Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationId,
            UserId = userId,
            RoleIds = roleIds.ToList(),
        });
    }

    public async Task GrantFromAdministratorAsync(long administratorId, long applicationId, long userId, params long[] roleIds)
    {
        SignIn(administratorId);
        await Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationId,
            UserId = userId,
            RoleIds = roleIds.ToList(),
        });
    }

    public async Task RevokeFromSuperAdministratorAsync(long applicationId, long userId)
    {
        SignIn(SuperAdministrator, superAdministrator: true);
        await Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationId,
            UserId = userId, RoleIds = new(),
        });
    }

    public async Task<long> AdministratorTemplateIdAsync()
    {
        return await Db.Queryable<RoleEntity>()
                        .Where(role => role.Code == CommonConst.ApplicationAdministratorRole)
                        .Select(role => role.Id)
                        .FirstAsync();
    }

    public async Task<List<long>> MemberRoleIdsAsync(long applicationId, long userId)
    {
        return await Db.Queryable<ApplicationMemberEntity>()
                        .Where(member => member.ApplicationId == applicationId && member.UserId == userId)
                        .Select(member => member.RoleId)
                        .ToListAsync();
    }

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session.Dispose();
        }

        (Db as IDisposable)?.Dispose();
        foreach (var dbPath in _dbPaths)
        {
            if (File.Exists(dbPath))
            {
                File.Delete(dbPath);
            }
        }
    }

    /// <summary>
    /// 建库、种子、首装引导，并组装主会话的真实服务实例。
    /// </summary>
    private void Initialize(DbConnectionConfig config)
    {
        // 与生产宿主一致：审计列与雪花主键由 AOP 注入；须经连接配置挂载才对所有上下文生效。
        _config = config;
        SqlSugarSetup.SetDbConfig(config);
        Db = new SqlSugarScope(new List<ConnectionConfig> { config, });
        SqlSugarSetup.InitDatabase((SqlSugarScope)Db, config, EntityTypes);
        InitialAdminBootstrap.RunAsync(Db).GetAwaiter().GetResult();

        var cache = new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions()));
        var transaction = new SqlSugarTransactionRunner(Db);
        CurrentUserContext = new CurrentUserContext(_httpContextAccessor);
        var menuRepository = new SqlSugarRepository<GlobalMenuEntity>(Db);
        RoleMenus = new RoleMenuService(new SqlSugarRepository<RoleMenuEntity>(Db), menuRepository, cache, transaction);
        UserRoles = new UserRoleService(new SqlSugarRepository<UserRoleEntity>(Db), new SqlSugarRepository<RoleEntity>(Db), cache, transaction);
        var menuScopes = new MenuActionScopeService(Db);
        var services = new ServiceCollection()
                       .AddSingleton(new SqlSugarRepository<GlobalMenuEntity>(Db))
                       .AddSingleton(new SqlSugarRepository<RoleMenuEntity>(Db))
                       .AddSingleton(cache)
                       .BuildServiceProvider();
        Roles = new RoleService(CurrentUserContext, new SqlSugarRepository<RoleEntity>(Db), RoleMenus, UserRoles, services, menuScopes);
        Authorization = new ApplicationAuthorizationService(Db);
        Applications = new ApplicationService(CurrentUserContext, Db, transaction, Authorization);
        Members = new ApplicationMemberService(CurrentUserContext, Db, Authorization);
        Users = new UserService(
            CurrentUserContext,
            new SqlSugarRepository<UserEntity>(Db),
            UserRoles,
            new SystemConfigService(new SqlSugarRepository<SystemConfigEntity>(Db), cache));
    }

    /// <summary>
    /// 账号表的字符串列均为非空，测试种子统一补空串。
    /// </summary>
    private static void FillEmptyStrings(SystemUserBase user)
    {
        foreach (var property in user.GetType().GetProperties().Where(item => item.PropertyType == typeof(string) && item.CanWrite))
        {
            property.SetValue(user, property.GetValue(user) ?? string.Empty);
        }
    }
}

/// <summary>
/// 独立数据库会话：自己的连接、登录态与成员服务实例，用于让两个事务真正并发地争用同一个库。
/// </summary>
public sealed class ApplicationTestSession : IDisposable
{
    private readonly ApplicationTestHttpContextAccessor _httpContextAccessor = new()
    {
        HttpContext = new DefaultHttpContext(),
    };

    internal ApplicationTestSession(DbConnectionConfig config)
    {
        SqlSugarSetup.SetDbConfig(config);
        Client = new SqlSugarClient(config);
        Db = Client;
        Authorization = new ApplicationAuthorizationService(Client);
        CurrentUserContext = new CurrentUserContext(_httpContextAccessor);
        Members = new ApplicationMemberService(CurrentUserContext, Client, Authorization);
    }

    public ISqlSugarClient Db { get; }

    public SqlSugarClient Client { get; }

    public CurrentUserContext CurrentUserContext { get; }

    public ApplicationAuthorizationService Authorization { get; }

    public ApplicationMemberService Members { get; }

    internal static DefaultHttpContext BuildPrincipal(long userId, bool superAdministrator)
    {
        var accountType = superAdministrator ? AccountTypeEnum.SuperAdmin : AccountTypeEnum.SystemAdmin;
        return new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimConst.UserId, userId.ToString()),
                new Claim(ClaimConst.AccountType, ((int)accountType).ToString()),
            }, "test")),
        };
    }

    /// <summary>
    /// 切换本会话的登录态。
    /// </summary>
    public void SignIn(long userId, bool superAdministrator = false)
    {
        _httpContextAccessor.HttpContext = BuildPrincipal(userId, superAdministrator);
    }

    public void Dispose()
    {
        Client.Dispose();
    }
}

// 独立测试会话没有 ASP.NET 请求边界，不能共享 HttpContextAccessor 的静态 AsyncLocal。
internal sealed class ApplicationTestHttpContextAccessor : IHttpContextAccessor
{
    public HttpContext? HttpContext { get; set; }
}
