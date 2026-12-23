using GameFrameX.Entity.Business;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Enum;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameOrder;

public class GameOrderShipServiceTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"game_order_ship_{Guid.NewGuid():N}.db");
    private readonly SqlSugarScope _db;
    private readonly RecordingHttpMessageHandler _handler = new();
    private readonly GameOrderShipService _service;

    public GameOrderShipServiceTests()
    {
        var config = new ConnectionConfig
        {
            ConfigId = "main",
            DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={_dbPath}",
        };
        GameFrameX.Core.SqlSugar.SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _db = new SqlSugarScope(config);
        _db.Aop.DataExecuting = GameFrameX.Core.SqlSugar.SqlSugarAopHelper.HandleBaseAudit;
        _db.CodeFirst.InitTables<GameAreaEntity, GameRoleEntity, GameOrderEntity, GameOrderFulfillmentEntity>();
        _db.CodeFirst.InitTables<ApplicationEntity>();
        ReadServiceTestAuthorization.Insert(_db, new ApplicationEntity { Id = ReadServiceTestAuthorization.ApplicationId, Name = "ship", Code = "ship", IsEnabled = true });
        _service = new GameOrderShipService(_db, new TestHttpClientFactory(_handler));
    }

    [Theory]
    [InlineData(OrderStatusEnum.Unpaid, 100, OrderStatusEnum.Voided)]
    [InlineData(OrderStatusEnum.Unpaid, 101, OrderStatusEnum.Unpaid)]
    [InlineData(OrderStatusEnum.NotShipped, 99, OrderStatusEnum.NotShipped)]
    [InlineData(OrderStatusEnum.Shipped, 99, OrderStatusEnum.Shipped)]
    public async Task Expiry_ClosesOnlyUnpaidAtOwnDeadline(OrderStatusEnum initial, long expires, OrderStatusEnum expected)
    {
        _db.CodeFirst.InitTables<GamePurchaseOrderEntity, GamePaymentConfigVersionEntity>();
        var id = await SeedOrderAsync(initial);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            { PaymentConfigVersionId = 42, ExpiresAt = expires }).Where(o => o.Id == id).ExecuteCommandAsync();
        var expiry = new GameFrameX.Client.Api.GamePurchaseOrder.Services.LegacyPaymentExpiry(_db, new TestHttpClientFactory(_handler), _service);
        await expiry.RunAsync(100, default);
        await expiry.RunAsync(100, default);
        Assert.Equal(expected, (await _db.Queryable<GameOrderEntity>().SingleAsync(o => o.Id == id)).Status);
        Assert.Empty(await FulfillmentsAsync(id));
    }

    [Fact]
    public async Task VerifiedWechat_InterruptedBeforeDispatch_RecoversOnceDespiteCallbackReplay()
    {
        var id = await SeedOrderAsync(OrderStatusEnum.NotShipped);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            { PayChannel = "wechat", PaymentConfigVersionId = 42, ProviderTransactionId = "verified" }).Where(o => o.Id == id).ExecuteCommandAsync();
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));
        await Task.WhenAll(_service.ShipAsync(id, true), _service.ShipAsync(id, true));
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));
        Assert.Equal(FulfillmentStatusEnum.Success, Assert.Single(await FulfillmentsAsync(id)).Status);
    }

    [Theory]
    [InlineData("xsolla", OrderStatusEnum.Unpaid, 42, "precreated", "", 0)]
    [InlineData("google", OrderStatusEnum.Voided, 42, "verified", "", 0)]
    [InlineData("alipay", OrderStatusEnum.Refunded, 42, "verified", "", 0)]
    [InlineData("google", OrderStatusEnum.NotShipped, 42, " ", "", 0)]
    [InlineData("alipay", OrderStatusEnum.NotShipped, 0, "verified", "", 0)]
    [InlineData("apple", OrderStatusEnum.NotShipped, 42, "unrelated", "", 100)]
    [InlineData("apple", OrderStatusEnum.NotShipped, 42, "", "transaction", 0)]
    [InlineData("wechatminigame", OrderStatusEnum.NotShipped, 42, "other", "", 0)]
    public async Task Recovery_RequiresVerifiedLegacyPayment(string channel, OrderStatusEnum status,
        long version, string provider, string apple, long verified)
    {
        var id = await SeedOrderAsync(status);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            {
                PayChannel = channel, PaymentConfigVersionId = version, ProviderTransactionId = provider,
                AppleTransactionId = apple, AppleVerifiedTime = verified, AppleReceiptEnvironment = "Production",
            }).Where(o => o.Id == id).ExecuteCommandAsync();
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Empty(await FulfillmentsAsync(id));
        Assert.Equal(0, _handler.Count("/game/api/req_player_send_item"));
    }

    [Theory]
    [InlineData(true, "Production", 0)]
    [InlineData(false, "Sandbox", 0)]
    [InlineData(true, "Sandbox", 1)]
    [InlineData(null, "Production", 1)]
    public async Task Recovery_AppleReceiptMustMatchOriginalEnvironment(bool? sandbox, string environment, int grants)
    {
        var id = await SeedOrderAsync(OrderStatusEnum.NotShipped);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            {
                PayChannel = "apple", IsSandbox = sandbox, PaymentConfigVersionId = 42,
                AppleTransactionId = "verified", AppleVerifiedTime = 100, AppleReceiptEnvironment = environment,
            }).Where(o => o.Id == id).ExecuteCommandAsync();
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Equal(grants, _handler.Count("/game/api/req_player_send_item"));
        Assert.Equal(grants, (await FulfillmentsAsync(id)).Count);
    }

    [Theory]
    [InlineData("wechat")]
    [InlineData("google")]
    [InlineData("alipay")]
    [InlineData("xsolla")]
    [InlineData("apple")]
    public async Task VerifiedLegacy_ReplayOfUnknownReceiptOnlyQueriesOriginalKey(string channel)
    {
        var id = await SeedOrderAsync(OrderStatusEnum.NotShipped);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            { PayChannel = channel, PaymentConfigVersionId = 42, ProviderTransactionId = channel == "apple" ? "" : "confirmed",
                AppleTransactionId = channel == "apple" ? "confirmed" : "", AppleReceiptEnvironment = "Production" }).Where(o => o.Id == id).ExecuteCommandAsync();
        _handler.EnqueueFail("/game/api/req_player_send_item");
        Assert.False((await _service.ShipAsync(id, true)).IsSuccess);
        var key = Assert.Single(await FulfillmentsAsync(id)).IdempotencyKey;
        await _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => new GameOrderFulfillmentEntity
            { Status = FulfillmentStatusEnum.AwaitingConfirmation, ExplicitRetry = false, NextRetryAt = null, RejectionCount = null })
            .Where(row => row.OrderId == id).ExecuteCommandAsync();
        Assert.False((await _service.ShipAsync(id, true)).IsSuccess);
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Equal(1, _handler.Count("/game/api/query_player_send_item"));
        Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));
        var original = Assert.Single(await FulfillmentsAsync(id));
        Assert.Equal(key, original.IdempotencyKey);
        Assert.Equal(FulfillmentStatusEnum.AwaitingConfirmation, original.Status);
    }

    [Fact]
    public async Task VersionedOrder_OnlyThreeDueRetries_ThenManualReusesSameLedger()
    {
        var id = await SeedOrderAsync(OrderStatusEnum.NotShipped);
        await _db.Updateable<GameOrderEntity>().SetColumns(o => new GameOrderEntity
            { PaymentConfigVersionId = 42, ProviderTransactionId = "confirmed" }).Where(o => o.Id == id).ExecuteCommandAsync();
        for (var i = 0; i < 4; ++i)
        {
            _handler.EnqueueFail("/game/api/req_player_send_item");
            if (i == 0) { Assert.False((await _service.ShipAsync(id, true)).IsSuccess); }
            else { await _service.RetryDueAsync(long.MaxValue, default); }
            var failed = Assert.Single(await FulfillmentsAsync(id));
            Assert.Equal(i + 1, failed.RejectionCount);
            Assert.False((await _service.ShipAsync(id, true)).IsSuccess);
            if (i < 3) { Assert.False((await _service.CompensateAsync(id, "manual", 42)).IsSuccess); }
        }
        await _service.RetryDueAsync(long.MaxValue, default);
        Assert.Equal(4, _handler.Count("/game/api/req_player_send_item"));
        var key = Assert.Single(await FulfillmentsAsync(id)).IdempotencyKey;
        Assert.True((await _service.CompensateAsync(id, "manual", 42)).IsSuccess);
        var ledger = Assert.Single(await FulfillmentsAsync(id));
        Assert.Equal(key, ledger.IdempotencyKey);
        Assert.Equal(42, ledger.OperatorId);
        Assert.Equal(FulfillmentStatusEnum.Success, ledger.Status);
    }

    [Fact]
    public async Task ShipAsync_WhenCalledTwice_SendsItemsOnlyOnce()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.NotShipped);

        var first = await _service.ShipAsync(orderId, true);
        var second = await _service.ShipAsync(orderId, true);

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(OrderStatusEnum.Shipped, order.Status);
        Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));
        Assert.Equal(0, _handler.Count("/game/api/req_player_refund_order"));

        var fulfillments = await FulfillmentsAsync(orderId);
        Assert.Single(fulfillments);
        Assert.Equal(FulfillmentTypeEnum.Purchase, fulfillments[0].Type);
        Assert.Equal(FulfillmentStatusEnum.Success, fulfillments[0].Status);
        Assert.Null(fulfillments[0].FailureReason);
        Assert.Equal(0, fulfillments[0].OperatorId);
    }

    [Fact]
    public async Task ShipAsync_WhenGameServerFails_RecordsFailedWithReasonAndRecoversOnRetry()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.NotShipped);

        _handler.EnqueueFail("/game/api/req_player_send_item");
        var failed = await _service.ShipAsync(orderId, true);
        Assert.False(failed.IsSuccess);

        var afterFail = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.Equal(OrderStatusEnum.NotShipped, afterFail.Status);

        var failedRows = await FulfillmentsAsync(orderId);
        Assert.Single(failedRows);
        Assert.Equal(FulfillmentStatusEnum.Failed, failedRows[0].Status);
        Assert.False(string.IsNullOrWhiteSpace(failedRows[0].FailureReason));

        var recovered = await _service.ShipAsync(orderId, true);
        Assert.True(recovered.IsSuccess);

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.Equal(OrderStatusEnum.Shipped, order.Status);

        var finalRows = await FulfillmentsAsync(orderId);
        Assert.Single(finalRows);
        Assert.Equal(FulfillmentStatusEnum.Success, finalRows[0].Status);
        Assert.Null(finalRows[0].FailureReason);
        Assert.Equal(2, _handler.Count("/game/api/req_player_send_item"));
    }

    [Fact]
    public async Task RefundAsync_WhenOrderIsShipped_DeductsOnlyOnce()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.Shipped);

        var first = await _service.RefundAsync(orderId, "test");
        var second = await _service.RefundAsync(orderId, "test");

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(OrderStatusEnum.Refunded, order.Status);
        Assert.Equal(1, _handler.Count("/game/api/req_player_refund_order"));

        var fulfillments = await FulfillmentsAsync(orderId);
        Assert.Single(fulfillments);
        Assert.Equal(FulfillmentTypeEnum.Refund, fulfillments[0].Type);
        Assert.Equal(FulfillmentStatusEnum.Success, fulfillments[0].Status);
    }

    [Theory]
    [InlineData(OrderStatusEnum.Unpaid)]
    [InlineData(OrderStatusEnum.NotShipped)]
    public async Task RefundAsync_WhenOrderIsNotDelivered_VoidsWithoutCallingGameServer(OrderStatusEnum status)
    {
        var orderId = await SeedOrderAsync(status);

        var result = await _service.RefundAsync(orderId, "test");

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatusEnum.Voided, order.Status);
        Assert.Empty(_handler.RequestPaths);

        var fulfillments = await FulfillmentsAsync(orderId);
        Assert.Single(fulfillments);
        Assert.Equal(FulfillmentStatusEnum.Voided, fulfillments[0].Status);
    }

    [Fact]
    public async Task ShipAndRefundAsync_WhenConcurrent_DoesNotDeliverTwice()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.NotShipped);

        await Task.WhenAll(
            _service.ShipAsync(orderId, true),
            _service.RefundAsync(orderId, "concurrent"));

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.True(order.Status is OrderStatusEnum.Voided or OrderStatusEnum.Refunded);
        Assert.True(_handler.Count("/game/api/req_player_send_item") <= 1);
        Assert.True(_handler.Count("/game/api/req_player_refund_order") <= 1);
    }

    [Fact]
    public async Task CompensateAsync_WithOperator_RecordsCompensateWithOperatorId()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.Shipped);

        var result = await _service.CompensateAsync(orderId, "测试补发", 42);

        var order = await _db.Queryable<GameOrderEntity>().FirstAsync(u => u.Id == orderId);
        Assert.True(result.IsSuccess);
        // 人工补偿不改订单状态
        Assert.Equal(OrderStatusEnum.Shipped, order.Status);
        Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));

        var fulfillments = await FulfillmentsAsync(orderId);
        Assert.Single(fulfillments);
        Assert.Equal(FulfillmentTypeEnum.Compensate, fulfillments[0].Type);
        Assert.Equal(FulfillmentStatusEnum.Success, fulfillments[0].Status);
        Assert.Equal(42, fulfillments[0].OperatorId);
    }

    [Fact]
    public async Task CompensateAsync_CalledTwice_CreatesTwoDistinctAuditedRows()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.Shipped);

        await _service.CompensateAsync(orderId, "测试补发", 42);
        await _service.CompensateAsync(orderId, "测试补发", 42);

        var fulfillments = await FulfillmentsAsync(orderId);
        // 人工补偿每次独立幂等键（含 Guid），每次新增审计行
        Assert.Equal(2, fulfillments.Count);
        Assert.All(fulfillments, f => Assert.Equal(42, f.OperatorId));
        Assert.All(fulfillments, f => Assert.Equal(FulfillmentTypeEnum.Compensate, f.Type));
    }

    [Fact]
    public async Task ManualSend_BusinessRejectionRaisesAdminErrorAndKeepsFailedLedger()
    {
        const string route = "api/gameOrder/send";
        using (var authorization = new ReadServiceTestAuthorization(_db, route))
        {
            authorization.Enter(route);
            var orderId = await SeedOrderAsync(OrderStatusEnum.NotShipped);
            var service = new GameOrderService(new(_db), _service,
                new GameFrameX.Core.Service.User.CurrentUserContext(new Microsoft.AspNetCore.Http.HttpContextAccessor()));
            _handler.EnqueueFail("/game/api/req_player_send_item");
            var error = await Assert.ThrowsAsync<GameFrameX.Core.Exceptions.BusinessException>(() => service.SendAsync(new() { Id = orderId }));
            Assert.False(string.IsNullOrEmpty(error.Message));
            var rejected = Assert.Single(await FulfillmentsAsync(orderId));
            Assert.Equal(FulfillmentStatusEnum.Failed, rejected.Status);
            Assert.True(rejected.OperatorId > 0);
            Assert.False(string.IsNullOrWhiteSpace(rejected.FailureReason));
            Assert.Equal(OrderStatusEnum.NotShipped, (await _db.Queryable<GameOrderEntity>().InSingleAsync(orderId)).Status);
            Assert.Equal(1, _handler.Count("/game/api/req_player_send_item"));
            await service.SendAsync(new() { Id = orderId });
            Assert.Equal(2, _handler.Count("/game/api/req_player_send_item"));
            Assert.Single((await FulfillmentsAsync(orderId)).Where(row => row.Status == FulfillmentStatusEnum.Success));
        }
    }

    [Fact]
    public async Task CompensateAsync_WithoutOperator_RejectsAndWritesNothing()
    {
        var orderId = await SeedOrderAsync(OrderStatusEnum.Shipped);

        var ex = await Record.ExceptionAsync(() => _service.CompensateAsync(orderId, "测试补发", 0));
        Assert.NotNull(ex);

        Assert.Empty(_handler.RequestPaths);
        var fulfillments = await FulfillmentsAsync(orderId);
        Assert.Empty(fulfillments);
    }

    private async Task<List<GameOrderFulfillmentEntity>> FulfillmentsAsync(long orderId)
    {
        return await _db.Queryable<GameOrderFulfillmentEntity>()
                        .Where(u => u.OrderId == orderId)
                        .ToListAsync();
    }

    private Task<long> SeedOrderAsync(OrderStatusEnum status) => SeedOrderAsync(_db, status, "https://game-server.test");

    internal static async Task<long> SeedOrderAsync(ISqlSugarClient db, OrderStatusEnum status, string address)
    {
        const long areaId = 10001;
        const long roleId = 20001;
        var orderId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (long)status;
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        await db.Insertable(new GameAreaEntity
        {
            ApplicationId = ReadServiceTestAuthorization.ApplicationId,
            Id = areaId,
            CreatedId = 1,
            CreatedTime = now,
            CreatedName = "test",
            UpdateCount = 0,
            UpdateTime = now,
            UpdatedId = 1,
            UpdatedName = "test",
            IsDeleted = false,
            IsEnabled = true,
            DeleteTime = 0,
            DeletedId = 0,
            DeletedName = string.Empty,
            RowVersion = 0,
            Name = "test-area",
            Description = "test-area",
            HttpManageUrl = address,
            TcpSocketUrl = "tcp://game-server.test",
            WebSocketUrl = "wss://game-server.test",
            CurrentLoad = 0,
            CreationTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            LastMaintenanceTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ServerVersion = "test",
            ServerType = "test",
            LocalizationKey = "test",
            AllowedPlayerProfile = "test",
            ServerEvents = "test",
            AccessControls = "test",
            ServerContainerId = "test",
            ServerParams = "test",
            AppVersion = "test",
        }).ExecuteCommandAsync();

        await db.Insertable(new GameRoleEntity
        {
            Id = roleId,
            CreatedId = 1,
            CreatedTime = now,
            CreatedName = "test",
            UpdateCount = 0,
            UpdateTime = now,
            UpdatedId = 1,
            UpdatedName = "test",
            IsDeleted = false,
            IsEnabled = true,
            DeleteTime = 0,
            DeletedId = 0,
            DeletedName = string.Empty,
            RowVersion = 0,
            Name = "test-role",
            Description = "test-role",
            UserId = 1,
            AreaId = areaId,
            Level = 1,
            IsSandbox = false,
            LastLoginTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            State = 0,
            Avatar = 0,
            CurrentExp = 0,
            CurrentLevelConfigId = 0,
            Gender = false,
            AvatarFrame = 0,
            AllRecharge = 0,
            OnlineTime = 0,
        }).ExecuteCommandAsync();

        await db.Insertable(new GameOrderEntity
        {
            ApplicationId = ReadServiceTestAuthorization.ApplicationId,
            Id = orderId,
            CreatedId = 1,
            CreatedTime = now,
            CreatedName = "test",
            UpdateCount = 0,
            UpdateTime = now,
            UpdatedId = 1,
            UpdatedName = "test",
            IsDeleted = false,
            IsEnabled = true,
            DeleteTime = 0,
            DeletedId = 0,
            DeletedName = string.Empty,
            RowVersion = 0,
            AreaId = areaId,
            PlayerId = roleId.ToString(),
            Status = status,
            Amount = 100,
            Sku = 30001,
            OrderId = $"provider-{orderId}",
            AccountId = "account-1",
            Channel = "channel",
            PayChannel = "google",
            Platform = "android",
            IsSandbox = false,
            AdventureSuffix = string.Empty,
            RoleRegisterTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            AppleTransactionId = string.Empty,
            AppleOriginalTransactionId = string.Empty,
            AppleReceiptEnvironment = string.Empty,
            AppleVerifiedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            Content = JsonHelper.Serialize(new PlayerCreateOrderResponse
            {
                RoleId = roleId,
                Sku = 30001,
                Amount = 100,
                IsNeedPay = true,
                RewardsItem = new List<PropertyItemResponse>
                {
                    new() { Id = 1, ItemId = 1, Count = 10, },
                },
            }),
        }).ExecuteCommandAsync();

        return orderId;
    }

    public void Dispose()
    {
        _db.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public TestHttpClientFactory(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient CreateClient(string name)
        {
            return new HttpClient(_handler, false);
        }
    }

    private sealed class RecordingHttpMessageHandler : HttpMessageHandler
    {
        private readonly List<string> _requestPaths = new();
        private readonly Queue<string> _forceFailQueue = new();

        public IReadOnlyList<string> RequestPaths
        {
            get { return _requestPaths; }
        }

        public void EnqueueFail(string path)
        {
            _forceFailQueue.Enqueue(path);
        }

        public int Count(string path)
        {
            return _requestPaths.Count(u => u == path);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            _requestPaths.Add(path);
            var forceFail = _forceFailQueue.Count > 0 && _forceFailQueue.Peek() == path && _forceFailQueue.Dequeue() == path;
            var payload = path switch
            {
                "/game/api/req_player_send_item" when !forceFail    => HttpJsonResultData<string>.Success(JsonHelper.Serialize(new PlayerSendItemResponse())).ToString(),
                "/game/api/req_player_send_item" when forceFail     => HttpJsonResultData<string>.Fail("simulated send failure").ToString(),
                "/game/api/req_player_refund_order" when !forceFail => HttpJsonResultData<string>.Success(JsonHelper.Serialize(new PlayerRefundOrderResponse())).ToString(),
                "/game/api/req_player_refund_order" when forceFail  => HttpJsonResultData<string>.Fail("simulated refund failure").ToString(),
                _                                            => HttpJsonResultData<string>.NotFound().ToString(),
            };

            return Task.FromResult(new HttpResponseMessage(global::System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(payload),
            });
        }
    }
}