using System.Collections.Generic;
using System.Globalization;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

// / 断链修复点
namespace GameFrameX.Core.Tests.ServerManager.Online;

// / 断链修复点
public sealed class OnlineScopeContextFactoryTests : IDisposable
{
    private const long Area1001 = 2001;
    private const long Area2001 = 3001;

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"online_scope_{Guid.NewGuid():N}.db");
    private readonly SqlSugarScope _scopeOwner;
    private readonly SqlSugarScopeProvider _db;

    public OnlineScopeContextFactoryTests()
    {
        // 专属 ConfigId：SqlSugar 实体信息（含表名映射）按连接配置静态缓存且进程级共享；
        // 不设 ConfigId 会与裸配置 fixture（AdvancedQueryAreaFilterTests / GamePlayerOrderShipServiceTests，
        // PascalCase 表名）互抢默认缓存键，后到者 InitTables no-op → insert 报 no such table
        //（AdvancedQueryAreaFilterTests ctor 注释记录的同类坑，ClientApi/Home 系靠独立 ConfigId 天然隔离）。
        // 专属键经 List 构造保留 ConfigId（同 ISqlSugarClient 范式），静态缓存彻底隔离。
        var config = new ConnectionConfig
        {
            ConfigId = "online-scope",
            DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={_dbPath}",
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _scopeOwner = new SqlSugarScope(new List<ConnectionConfig> { config });
        _db = _scopeOwner.GetConnectionScope("online-scope");
        SqlSugarUnifiedConfig.ConfigureBaseFilters(_db);
        _db.CodeFirst.InitTables(typeof(GameAreaEntity));
    }

    /// <summary>没有可信 HTTP 动作时，区服存在性与启用状态均不可被服务内部调用探测。</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(9999)]
    [InlineData(Area1001)]
    public async Task WithoutTrustedHttpAction_AllTargetsAreIndistinguishable(long serverId)
    {
        await SeedAsync();
        var factory = new OnlineScopeContextFactory(Repository<GameAreaEntity>());
        var ordinary = await Assert.ThrowsAsync<BusinessException>(() => factory.CreateAsync(serverId));
        var provisioning = await Assert.ThrowsAsync<BusinessException>(() => factory.CreateForProvisioningAsync(serverId));
        Assert.Equal(20000001, ordinary.Code);
        Assert.Equal(ordinary.Code, provisioning.Code);
        Assert.Equal(ordinary.Message, provisioning.Message);
        Assert.DoesNotContain(serverId.ToString(CultureInfo.InvariantCulture), ordinary.Message);
    }

    private SqlSugarRepository<T> Repository<T>() where T : EntityBase, new()
    {
        return new SqlSugarRepository<T> { Context = _db, };
    }

    private async Task SeedAsync()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        await _db.Insertable(NewArea(Area1001, now)).ExecuteCommandAsync();
        await _db.Insertable(NewArea(Area2001, now)).ExecuteCommandAsync();
    }

    private static GameAreaEntity NewArea(long id, long now)
    {
        return new GameAreaEntity
        {
            Id = id,
            Name = $"area-{id}",
            Description = string.Empty,
            HttpManageUrl = "https://game-server.test",
            TcpSocketUrl = "tcp://game-server.test",
            WebSocketUrl = "wss://game-server.test",
            ServerVersion = "1.0.0",
            ServerType = "default",
            LocalizationKey = "area.key",
            AllowedPlayerProfile = "{}",
            ServerEvents = "[]",
            AccessControls = "{}",
            ServerContainerId = string.Empty,
            ServerParams = "{}",
            AppVersion = "1.0.0",
            GmApiPrefix = "gm/api",
            ControlApiPrefix = "ctl",
            OnlineAdminApiPrefix = "online/admin",
            CreatedTime = now,
            IsDeleted = false,
        };
    }

    public void Dispose()
    {
        _scopeOwner.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}
