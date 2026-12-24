using GameFrameX.Application.SeedData.System;
using GameFrameX.Entity.Log;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 授权管线测试库：按与生产宿主相同的装配链路（<see cref="SqlSugarSetup.SetDbConfig"/> + <see cref="SqlSugarSetup.InitDatabase"/> + 首装引导）建库，
/// 可落在临时 SQLite 文件或 <see cref="PostgresTestDatabase"/> 新建的专用 PostgreSQL 库上。
public sealed class AuthorizationPipelineDatabase : IDisposable
{
    public const long OperatorA = 2001;
    public const long Member = 2003;
    public const long Outsider = 2004;
    public const long PlatformOperator = 2005;
    public const long SuperAdministrator = 9001;

    public const long DeletedAccount = 3001;
    public const long DisabledAccount = 3002;
    public const long TokenAccount = 3003;
    public const long DeletedSuperAdministrator = 9100;

    /// <summary>
    /// 启用列为 SQL NULL 的存量种子形态账号（业务账号与超管各一）。
    /// </summary>
    public const long LegacyNullEnabledAccount = 3004;

    public const long LegacyNullEnabledSuperAdministrator = 9101;

    public const long MailButton = 81101;
    public const long ReaderButton = 81102;
    public const long PlatformButton = 81103;
    public static readonly long CreateApplicationButton = global::GameFrameX.Core.Const.MenuSeed.StableSeedId.Menu("application:add");

    private static readonly Type[] EntityTypes =
    {
        typeof(GameFrameX.Entity.Business.Game.GameDockerTagEntity),
        typeof(SystemUserEntity),
        typeof(GlobalMenuEntity),
        // 菜单种子必须参与同一初始化流程，端点目录和权限模板依赖真实菜单基线。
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

    private readonly SqlSugarScope _client;
    private readonly PostgresTestDatabase? _postgres;
    private readonly string? _sqlitePath;

    /// <summary>
    /// 建库并完成首装引导。<paramref name="postgres"/> 为空时落在临时 SQLite 文件。
    /// </summary>
    public AuthorizationPipelineDatabase(PostgresTestDatabase? postgres)
    {
        SqlSugarCache.Configure(new FakeCache());
        DbConnectionConfig config;
        if (postgres == null)
        {
            _sqlitePath = Path.Combine(Path.GetTempPath(), $"gfx_authorization_pipeline_{Guid.NewGuid():N}.db");
            config = new DbConnectionConfig
            {
                ConfigId = "main",
                DbType = DbType.Sqlite,
                ConnectionString = $"DataSource={_sqlitePath}",
                DbSettings = new DbSettings { EnableInitDb = true, EnableDiffLog = false, },
                TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false, },
                SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false, },
                // 与生产宿主一致：审计列与雪花主键由 AOP 注入。
                AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit, },
            };
            SqlSugarSetup.SetDbConfig(config);
            ProviderName = "SQLite";
        }
        else
        {
            _postgres = postgres;
            config = postgres.BuildDbConfig("main", enableSeed: true);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit, };
            ProviderName = "PostgreSQL";
        }

        _client = new SqlSugarScope(new List<ConnectionConfig> { config, });
        try
        {
            SqlSugarSetup.InitDatabase(_client, config, EntityTypes);
            InitialAdminBootstrap.RunAsync(_client).GetAwaiter().GetResult();
        }
        catch
        {
            // 构造未完成时夹具尚未持有实例，必须在这里释放连接和临时文件。
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// 实际承载本测试库的数据库提供程序名称。
    /// </summary>
    public string ProviderName { get; }

    public ISqlSugarClient Db => _client;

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
        await _client.Insertable(user).ExecuteCommandAsync();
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
        await _client.Insertable(user).ExecuteCommandAsync();
    }

    public async Task SeedButtonAsync(long menuId, string key)
    {
        await _client.Insertable(new GlobalMenuEntity
        {
            Id = menuId,
            Pid = 0,
            Type = MenuTypeEnum.Menu,
            Key = key,
            Title = key,
            IsEnabled = true,
            IsDeleted = false,
        }).ExecuteCommandAsync();
    }

    public async Task<long> SeedRoleAsync(string code, RoleUsageEnum usage, bool isApplicationAdministrator, params long[] menuIds)
    {
        var role = new RoleEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Name = code,
            Code = code,
            Usage = usage,
            IsApplicationAdministrator = isApplicationAdministrator,
            IsEnabled = true,
        };
        await _client.Insertable(role).ExecuteCommandAsync();
        await _client.Insertable(menuIds.Select(menuId => new RoleMenuEntity { RoleId = role.Id, MenuId = menuId, }).ToList()).ExecuteCommandAsync();
        return role.Id;
    }

    public async Task GrantPlatformRoleAsync(long userId, long roleId)
    {
        await _client.Insertable(new UserRoleEntity { UserId = userId, RoleId = roleId, }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 直接写入一个应用。创建应用的服务规则（创建者同事务成为管理员）由应用服务专属测试覆盖。
    /// </summary>
    public async Task<long> SeedApplicationAsync(string code)
    {
        var application = new ApplicationEntity
        {
            Name = code,
            Code = code,
            IsEnabled = true,
        };
        await _client.Insertable(application).ExecuteReturnEntityAsync();
        return application.Id;
    }

    /// <summary>
    /// 直接写入应用成员关系。管线测试只关心授权判定在宿主管线中的生效时点，成员服务的授予规则由其专属测试覆盖。
    /// </summary>
    public async Task SeedMembershipAsync(long applicationId, long userId, params long[] roleIds)
    {
        await _client.Insertable(roleIds.Select(roleId => new ApplicationMemberEntity
        {
            ApplicationId = applicationId,
            UserId = userId,
            RoleId = roleId,
        }).ToList()).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除账号在指定应用的全部成员关系，模拟该应用上的撤权。
    /// </summary>
    public async Task RevokeMembershipAsync(long applicationId, long userId)
    {
        await _client.Deleteable<ApplicationMemberEntity>()
                      .Where(member => member.ApplicationId == applicationId && member.UserId == userId)
                      .ExecuteCommandAsync();
    }

    public async Task<List<long>> MemberRoleIdsAsync(long applicationId, long userId)
    {
        return await _client.Queryable<ApplicationMemberEntity>()
                            .Where(member => member.ApplicationId == applicationId && member.UserId == userId)
                            .Select(member => member.RoleId)
                            .ToListAsync();
    }

    /// <summary>
    /// 软删除一个超级管理员账号。平台接口拒绝删除超级管理员，这里直接改账号行，用于覆盖超级管理员账号失效后的既有会话。
    /// </summary>
    public async Task RemoveSuperAdministratorAsync(long userId)
    {
        await _client.Updateable<SystemUserEntity>()
                     .SetColumns(account => account.IsDeleted == true)
                     .Where(account => account.Id == userId)
                     .ExecuteCommandAsync();
    }

    /// <summary>
    /// 把账号的启用列改写为 SQL NULL，还原存量种子超管的落库形态。
    /// </summary>
    public async Task ResetEnabledToNullAsync(bool superAdministrator, long userId)
    {
        if (superAdministrator)
        {
            await _client.Updateable<SystemUserEntity>().SetColumns(account => account.IsEnabled == null).Where(account => account.Id == userId).ExecuteCommandAsync();
            return;
        }

        await _client.Updateable<UserEntity>().SetColumns(account => account.IsEnabled == null).Where(account => account.Id == userId).ExecuteCommandAsync();
    }

    /// <summary>
    /// 显式停用账号。
    /// </summary>
    public async Task DisableAccountAsync(bool superAdministrator, long userId)
    {
        if (superAdministrator)
        {
            await _client.Updateable<SystemUserEntity>().SetColumns(account => account.IsEnabled == false).Where(account => account.Id == userId).ExecuteCommandAsync();
            return;
        }

        await _client.Updateable<UserEntity>().SetColumns(account => account.IsEnabled == false).Where(account => account.Id == userId).ExecuteCommandAsync();
    }

    /// <summary>
    /// 给已由端点目录同步登记的真实端点追加一个显式按钮绑定。
    /// </summary>
    public async Task BindEndpointAsync(string method, string routePath, params long[] menuIds)
    {
        var endpoint = await _client.Queryable<GlobalApiEndpointEntity>()
                                    .Where(item => item.HttpMethod == method && item.RoutePath == routePath)
                                    .FirstAsync();
        Assert.NotNull(endpoint);
        // 部分动作来自真实菜单种子，测试只补充缺少的绑定。
        var existing = await _client.Queryable<GlobalMenuEndpointEntity>()
                                    .Where(binding => binding.EndpointId == endpoint.Id)
                                    .Select(binding => binding.MenuId).ToListAsync();
        var missing = menuIds.Except(existing)
                             .Select(menuId => new GlobalMenuEndpointEntity { MenuId = menuId, EndpointId = endpoint.Id })
                             .ToList();
        if (missing.Count > 0) { await _client.Insertable(missing).ExecuteCommandAsync(); }
    }

    public void Dispose()
    {
        _client.Dispose();
        _postgres?.Dispose();
        if (_sqlitePath != null && File.Exists(_sqlitePath))
        {
            File.Delete(_sqlitePath);
        }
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
