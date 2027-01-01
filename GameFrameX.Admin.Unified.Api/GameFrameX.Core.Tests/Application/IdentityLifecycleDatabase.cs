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
/// 共享账号生命周期与角色模板契约的测试宿主：真实 SqlSugar 单主库（PostgreSQL）+ 建表 + 菜单种子 + 首装引导 + 真实服务。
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
        typeof(SystemLogOperationEntity)
    };

    private readonly PostgresTestDatabase _postgres;

    private IdentityLifecycleDatabase(PostgresTestDatabase postgres)
    {
        _postgres = postgres;
        SqlSugarCache.Configure(new FakeCache());
        Config = postgres.BuildDbConfig("main", true);
        Config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
        using (var scope = new SqlSugarScope(new List<ConnectionConfig> { Config }))
        {
            SqlSugarSetup.InitDatabase(scope, Config, EntityTypes);
            InitialAdminBootstrap.RunAsync(scope).GetAwaiter().GetResult();
        }
    }

    public DbConnectionConfig Config { get; }

    public static IdentityLifecycleDatabase Create()
    {
        var postgres = PostgresTestDatabase.CreateRequired();
        try
        {
            return new IdentityLifecycleDatabase(postgres);
        }
        catch
        {
            postgres.Dispose();
            throw;
        }
    }

    public IdentityLifecycleSession OpenSession()
    {
        return new IdentityLifecycleSession(Config);
    }

    public void Dispose()
    {
        _postgres.Dispose();
    }
}