using System.Security.Claims;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 共享账号生命周期与角色模板契约的测试宿主：真实 SqlSugar 单主库（SQLite 或 PostgreSQL）+ 建表 + 菜单种子 + 首装引导 + 真实服务。
/// 每个会话使用独立 SqlSugarClient，避免作用域客户端在并发执行上下文间串用活动连接。
/// </summary>
internal sealed class IdentityLifecycleDatabase : IDisposable
{
    public const long Operator = 2001;
    public const long Target = 2002;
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
        typeof(LogOperationEntity),
        typeof(SystemLogOperationEntity),
    };

    private readonly string? _sqlitePath;
    private readonly PostgresTestDatabase? _postgres;

    private IdentityLifecycleDatabase(DbConnectionConfig config, string? sqlitePath, PostgresTestDatabase? postgres)
    {
        Config = config;
        _sqlitePath = sqlitePath;
        _postgres = postgres;
        SqlSugarCache.Configure(new FakeCache());
        SqlSugarSetup.SetDbConfig(config);
        using (var scope = new SqlSugarScope(new List<ConnectionConfig> { config, }))
        {
            SqlSugarSetup.InitDatabase(scope, config, EntityTypes);
            InitialAdminBootstrap.RunAsync(scope).GetAwaiter().GetResult();
        }
    }

    public DbConnectionConfig Config { get; }

    /// <summary>
    /// 建一个临时 SQLite 库。
    /// </summary>
    public static IdentityLifecycleDatabase CreateSqlite()
    {
        var sqlitePath = Path.Combine(Path.GetTempPath(), $"gfx_identity_lifecycle_{Guid.NewGuid():N}.db");
        return new IdentityLifecycleDatabase(BuildConfig(DbType.Sqlite, $"DataSource={sqlitePath}"), sqlitePath, null);
    }

    /// <summary>
    /// 在获授权的隔离 PostgreSQL 实例上新建专用测试库；未配置连接串时返回 null，由调用方跳过。
    /// </summary>
    public static IdentityLifecycleDatabase? TryCreatePostgres()
    {
        if (!PostgresTestDatabase.TryCreate(out var postgres, out _))
        {
            return null;
        }

        return new IdentityLifecycleDatabase(BuildConfig(DbType.PostgreSQL, postgres!.ConnectionString), null, postgres);
    }

    /// <summary>
    /// 打开一个独立会话：独立连接、独立登录态、真实服务实例。
    /// </summary>
    public IdentityLifecycleSession OpenSession()
    {
        return new IdentityLifecycleSession(Config);
    }

    public void Dispose()
    {
        _postgres?.Dispose();
        if (_sqlitePath != null && File.Exists(_sqlitePath))
        {
            File.Delete(_sqlitePath);
        }
    }

    private static DbConnectionConfig BuildConfig(DbType dbType, string connectionString)
    {
        var config = new DbConnectionConfig
        {
            ConfigId = "main",
            DbType = dbType,
            ConnectionString = connectionString,
            DbSettings = new DbSettings { EnableInitDb = dbType == DbType.Sqlite, EnableDiffLog = false, },
            TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false, },
            SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false, },
            IsAutoCloseConnection = dbType == DbType.PostgreSQL,
            // 与生产宿主一致：审计列与雪花主键由 AOP 注入；经连接配置挂载才对所有上下文生效。
            AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit, },
        };
        return config;
    }
}
