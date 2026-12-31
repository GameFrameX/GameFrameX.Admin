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

//  / （vault: .7）：资产流水查询服务契约自检。
// 覆盖：过滤+游标透传、线缆响应 → Admin 响应映射（DTO 映射）、
// 作用域缺失 / 跨作用域越界拒绝（越界拒绝在 scope factory 抛，fake zero calls）。
public sealed class OnlineAssetLedgerQueryServiceTests : IDisposable
{
    private readonly LegacyAdminTestDatabase _database = new("onlineAssetLedgerQuery/page");
    private readonly SqlSugarScope _db;

    public OnlineAssetLedgerQueryServiceTests()
    {
        _db = _database.MainDb;
        _database.SeedAreaClassify(100);
        _database.SeedArea(OnlineAssetTestSupport.Area1001, 100);
    }

    /// <summary>
    /// 过滤+游标透传：线缆请求体携带 PlayerId / CurrencyOrItemType / 时间窗 / Cursor / PageSize；
    /// 线缆响应 NextCursor + HasMore 透传至 Admin 响应。
    /// </summary>
    [Fact]
    public async Task PageAsync_PassesFiltersAndCursor_RoundTripsToAdminResponse()
    {
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        fake.SetPayload(new OnlineAssetLedgerQueryResultResponse
        {
            Items = new List<OnlineAssetLedgerEntryResponse>
            {
                new()
                {
                    TransactionId = "tx-1",
                    PlayerId = "player-1",
                    CurrencyOrItemType = "gold",
                    BeforeValue = 100,
                    AfterValue = 150,
                    Source = "Admin",
                    Reason = "manual grant",
                    BusinessOrderNumber = "BO-1",
                    OperatorId = "op-1",
                    OccurredAt = 1780000000
                }
            },
            NextCursor = "next-cursor-token",
            HasMore = true
        });
        var service = CreateService(fake);

        var response = await service.PageAsync(new PageOnlineAssetLedgerRequest
        {
            ServerId = OnlineAssetTestSupport.Area1001,
            PlayerId = "player-1",
            CurrencyOrItemType = "gold",
            StartTime = 1780000000,
            EndTime = 1780000999,
            Cursor = "prev-cursor",
            PageSize = 50
        });

        var call = Assert.Single(fake.Calls);
        Assert.Equal("query_wallet_ledger", call.Action);
        Assert.Equal(OnlineAssetTestSupport.Area1001, call.ServerId);

        var body = Assert.IsType<OnlineAssetLedgerQueryRequest>(call.Request);
        Assert.Equal("player-1", body.PlayerId);
        Assert.Equal("gold", body.CurrencyOrItemType);
        Assert.Equal(1780000000, body.StartTime);
        Assert.Equal(1780000999, body.EndTime);
        Assert.Equal("prev-cursor", body.Cursor);
        Assert.Equal(50, body.PageSize);

        Assert.Equal("next-cursor-token", response.NextCursor);
        Assert.True(response.HasMore);
        var row = Assert.Single(response.Items);
        Assert.Equal("tx-1", row.TransactionId);
        Assert.Equal(100, row.BeforeValue);
        Assert.Equal(150, row.AfterValue);
    }

    /// <summary>
    /// 区服不存在时拒绝，Online 调用零次。
    /// </summary>
    [Fact]
    public async Task PageAsync_RejectsNonexistentServer_BeforeAnyOnlineCall()
    {
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        var service = CreateService(fake);

        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.PageAsync(new PageOnlineAssetLedgerRequest
        {
            ServerId = 9999,
            PlayerId = "player-1"
        }));

        Assert.Equal(404, exception.HttpStatusCode);
        Assert.Equal(20000001, exception.Code);
        Assert.Empty(fake.Calls);
    }

    /// <summary>
    /// 作用域缺失：ServerId=0 与不可见区服同样返回 404，Online 调用零次。
    /// </summary>
    [Fact]
    public async Task PageAsync_RejectsMissingScope()
    {
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        var service = CreateService(fake);

        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.PageAsync(new PageOnlineAssetLedgerRequest
        {
            ServerId = 0,
            PlayerId = "player-1"
        }));

        Assert.Equal(404, exception.HttpStatusCode);
        Assert.Equal(20000001, exception.Code);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task PageAsync_WithoutMembershipOrActionPermission_DoesNotCallOnline()
    {
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        var service = CreateService(fake);
        await _database.AssertDeniedAsync("onlineAssetLedgerQuery/page", () => service.PageAsync(new PageOnlineAssetLedgerRequest
        {
            ServerId = OnlineAssetTestSupport.Area1001,
            PlayerId = "player-1"
        }));
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task PageAsync_InvisibleServer_MatchesUnknownServerWithoutOnlineCall()
    {
        _database.Insert(new GameAreaEntity { Id = 2002, ApplicationId = _database.ApplicationId + 1, ClassifyId = 101, Name = "hidden" });
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        var service = CreateService(fake);
        var hidden = await Assert.ThrowsAsync<BusinessException>(() => service.PageAsync(new PageOnlineAssetLedgerRequest { ServerId = 2002, PlayerId = "player-1" }));
        var missing = await Assert.ThrowsAsync<BusinessException>(() => service.PageAsync(new PageOnlineAssetLedgerRequest { ServerId = 9999, PlayerId = "player-1" }));
        Assert.Equal(404, hidden.HttpStatusCode);
        Assert.Equal(missing.HttpStatusCode, hidden.HttpStatusCode);
        Assert.Equal(missing.Code, hidden.Code);
        Assert.Empty(fake.Calls);
    }

    private OnlineAssetLedgerQueryService CreateService(IOnlineServerClient onlineServerClient)
    {
        _database.Enter("onlineAssetLedgerQuery/page");
        var factory = new OnlineScopeContextFactory(new SqlSugarRepository<GameAreaEntity> { Context = _db });
        return new OnlineAssetLedgerQueryService(onlineServerClient, factory);
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}