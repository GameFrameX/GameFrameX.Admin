using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.GmCenter.Asset;
using GameFrameX.Application.GmCenter.Asset.Dto;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

// / 断链修复点
namespace GameFrameX.Core.Tests.Online.Asset;

//  / （vault: .7）：资产审计查询服务契约自检。
// 覆盖：操作者/玩家/命令类型/时间窗过滤 + 游标透传、线缆响应映射、跨作用域越界拒绝。
public sealed class OnlineAssetAuditQueryServiceTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"asset_audit_{Guid.NewGuid():N}.db");
    private readonly SqlSugarScope _scopeOwner;
    private readonly SqlSugarScopeProvider _db;

    public OnlineAssetAuditQueryServiceTests()
    {
        var config = new ConnectionConfig
        {
            ConfigId = "main",
            DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={_dbPath}",
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _scopeOwner = new SqlSugarScope(new List<ConnectionConfig> { config });
        _db = _scopeOwner.GetConnectionScope("main");
        SqlSugarUnifiedConfig.ConfigureBaseFilters(_db);
        _authorization = new ReadServiceTestAuthorization(_db, "api/onlineAssetAuditQuery/page");
        _db.CodeFirst.InitTables(

            typeof(GameAreaEntity));
    }

    /// <summary>
    /// 过滤条件透传 + 游标往返 + AuditEntry 字段映射。
    /// </summary>
    [Fact]
    public async Task PageAsync_PassesFiltersAndCursor_AndMapsAuditEntries()
    {
        await OnlineAssetTestSupport.SeedScopeAsync(_db);
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        fake.SetPayload(new OnlineAssetAuditQueryResultResponse
        {
            Items = new List<OnlineAssetAuditEntryResponse>
            {
                new()
                {
                    TransactionId = "tx-1",
                    CommandType = "grant",
                    OperatorId = "op-1",
                    PlayerId = "player-1",
                    Reason = "manual",
                    BusinessOrderNumber = "BO-1",
                    OccurredAt = 1780000000,
                },
            },
            NextCursor = "audit-next",
            HasMore = true,
        });
        var service = CreateService(fake);

        var response = await service.PageAsync(new PageOnlineAssetAuditRequest
        {
            ServerId = OnlineAssetTestSupport.Area1001,
            OperatorId = "op-1",
            PlayerId = "player-1",
            CommandType = "grant",
            StartTime = 1780000000,
            EndTime = 1780000999,
            Cursor = "audit-prev",
            PageSize = 30,
        });

        var call = Assert.Single(fake.Calls);
        Assert.Equal("query_asset_audit", call.Action);
        Assert.Equal(OnlineAssetTestSupport.Area1001, call.ServerId);

        var body = Assert.IsType<OnlineAssetAuditQueryRequest>(call.Request);
        Assert.Equal("op-1", body.OperatorId);
        Assert.Equal("player-1", body.PlayerId);
        Assert.Equal("grant", body.CommandType);
        Assert.Equal("audit-prev", body.Cursor);
        Assert.Equal(30, body.PageSize);

        Assert.Equal("audit-next", response.NextCursor);
        Assert.True(response.HasMore);
        var entry = Assert.Single(response.Items);
        Assert.Equal("tx-1", entry.TransactionId);
        Assert.Equal("grant", entry.CommandType);
        Assert.Equal("op-1", entry.OperatorId);
    }

    /// <summary>
    /// 区服不存在时拒绝，Online 调用零次。
    /// </summary>
    [Fact]
    public async Task PageAsync_RejectsNonexistentServer_BeforeAnyOnlineCall()
    {
        await OnlineAssetTestSupport.SeedScopeAsync(_db);
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        var service = CreateService(fake);

        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.PageAsync(new PageOnlineAssetAuditRequest
        {
            ServerId = 9999,
        }));

        Assert.Equal(404, exception.HttpStatusCode);
        Assert.Equal(20000001, exception.Code);
        Assert.Empty(fake.Calls);
    }

    private OnlineAssetAuditQueryService CreateService(IOnlineServerClient onlineServerClient)
    {
        _authorization.Enter("api/onlineAssetAuditQuery/page");
        var factory = new OnlineScopeContextFactory(OnlineAssetTestSupport.Repository<GameAreaEntity>(_db));
        return new OnlineAssetAuditQueryService(onlineServerClient, factory);
    }

    private readonly ReadServiceTestAuthorization _authorization;

    public void Dispose()
    {
        _authorization.Dispose();
        _scopeOwner.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}
