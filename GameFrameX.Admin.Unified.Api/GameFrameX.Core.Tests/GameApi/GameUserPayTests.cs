using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Client.Api.GameUserPay;
using System.Reflection;
using System.Text.Json;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Client.Api.GameUserPay.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.GameApi;

/// <summary>
///  RED：支付域契约（Create 下单/沙箱直发、Verify 验真三态/幂等重放、Query 双形态/Paid 判定、Report 记账容错/幂等）
/// <para>契约来源： 任务书（支付域 4 action）。</para>
/// </summary>
public sealed class GameUserPayTests
{
    [Theory]
    [InlineData(InheritanceModeEnum.Disable, 70400008)]
    [InlineData(InheritanceModeEnum.Inherit, 70400009)]
    public async Task PaymentDecision_ConfigurationFailure(InheritanceModeEnum mode, int expected)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7002);
            db.MainDb.Updateable<GameAppPackageEntity>().SetColumns(x => x.PlatformInheritanceMode == mode)
                .Where(x => x.Id == CommerceTestContext.PackageId).ExecuteCommand();
            var root = ClientApiResultReader.Read(await controller.Create(MakeCreate(7002, "sku.gem", 100)));
            Assert.Equal(expected, ClientApiResultReader.Code(root));
            Assert.Empty(db.MainDb.Queryable<GameOrderEntity>().ToList());
        }
    }


    [Fact]
    public async Task Create_U2AffectedSandboxSku_IsRejectedBeforeLegacyOrderInsert()
    {
        using (var db = new ClientApiTestDb())
        {
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "jizhanluoma")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            await CreatePolicyRepository(db).InsertAsync(MakePolicy(db.TestApplication.Id, true));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7401);

            var result = await controller.Create(MakeCreate(7401, "100003", 100));

            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(0, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Create_U2CandidateSku_DoesNotPauseOtherSandboxApplications()
    {
        using (var db = new ClientApiTestDb())
        {
            await db.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                .SetColumns(application => application.Code == "other-game")
                .Where(application => application.Id == db.TestApplication.Id).ExecuteCommandAsync();
            await CreatePolicyRepository(db).InsertAsync(MakePolicy(db.TestApplication.Id, true));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7401);

            var result = await controller.Create(MakeCreate(7401, "100003", 100));

            Assert.Equal(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Equal(1, await db.MainDb.Queryable<GameOrderEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_MissingOrUnreadableRole_RejectsBeforeInsert(bool unreadable)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier());
            if (unreadable) { db.MainDb.Ado.ExecuteCommand("DROP TABLE game_role_entity"); }
            else { await db.MainDb.Deleteable<GameRoleEntity>().Where(r => r.UserId == 7001).ExecuteCommandAsync(); }
            var result = await controller.Create(MakeCreate(7001, "sku.gold", 7));
            Assert.Equal((int)GameFrameX.Core.Enum.Errors.PaymentErrorCode.PaymentEnvironmentMismatch, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Empty(await db.MainDb.Queryable<GameOrderEntity>().ToListAsync());
        }
    }

    [Fact]
    public async Task Create_RealPay_PersistsUnpaidOrder_NeedPayTrue()
    {
        using (var db = new ClientApiTestDb())
        {
            var verifier = new FakePayReceiptVerifier();
            var controller = CreateController(db, verifier);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
                                                                                 MakeCreate(7001, "sku.gold", 7))));
            Assert.True(data.GetProperty("IsNeedPay").GetBoolean());
            var orderId = data.GetProperty("OrderId").GetString();
            Assert.True(long.TryParse(orderId, out var localId) && localId > 0);
            Assert.Equal("sku.gold", data.GetProperty("Sku").GetString());
            Assert.Equal(990, data.GetProperty("Amount").GetInt64());

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == orderId);
            Assert.Equal(row.Id.ToString(global::System.Globalization.CultureInfo.InvariantCulture), orderId);
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
            Assert.Equal("7001", row.AccountId);
            Assert.Equal("sku.gold", row.ProductId);
            Assert.Equal("7", row.PayChannel);
            Assert.Equal("1", row.Platform);
            Assert.Equal((uint)990, row.Amount);
            Assert.Null(row.ProviderTransactionId);
        }
    }

    [Fact]
    public async Task Create_SandboxRole_RequiresPaymentAndVerification()
    {
        using (var db = new ClientApiTestDb())
        {
            var policyRepository = CreatePolicyRepository(db);
            await policyRepository.InsertAsync(MakePolicy(db.TestApplication.Id, true));
            var verifier = new FakePayReceiptVerifier();
            var controller = CreateController(db, verifier, userId: 7002);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(
                                                                                 MakeCreate(7002, "sku.gem", 100))));
            Assert.True(data.GetProperty("IsNeedPay").GetBoolean());
            var orderId = data.GetProperty("OrderId").GetString() ?? string.Empty;

            // 沙箱与正式订单均需验付
            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == orderId);
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
            Assert.True(row.IsSandbox);
            Assert.True(row.PaymentConfigVersionId > 0);

            var query = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Query(
                                                                                  new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7002, OrderId = orderId, })));
            Assert.False(query.GetProperty("Paid").GetBoolean());

            // 尚无支付凭据，保持待验
            var verify = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Verify(
                                                                                   new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7002, OrderId = orderId, PayChannel = 100, })));
            Assert.Equal(7, verify.GetProperty("Rcode").GetInt64());
            Assert.Equal(1, verifier.CallCount);
            Assert.True(verifier.LastSandbox);
            Assert.Equal(OrderStatusEnum.Unpaid, db.MainDb.Queryable<GameOrderEntity>().Single().Status);
            var request = new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7002, OrderId = orderId, PayChannel = 100, TransactionId = "test-txn" };
            verifier.Result = GamePayVerifyResponse.Rejected("invalid");
            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.Verify(request))));
            Assert.Equal(OrderStatusEnum.Unpaid, db.MainDb.Queryable<GameOrderEntity>().Single().Status);
            verifier.Result = GamePayVerifyResponse.Succeeded("test-txn", "sku.gem", "{}");
            await controller.Verify(request);
            Assert.True(verifier.LastSandbox);
            Assert.Equal(3, verifier.CallCount);
            Assert.Equal(OrderStatusEnum.Shipped, db.MainDb.Queryable<GameOrderEntity>().Single().Status);
        }
    }

    [Fact]
    public async Task Create_MainPolicyChange_DoesNotOverrideRole()
    {
        using (var db = new ClientApiTestDb())
        {
            var policyRepository = CreatePolicyRepository(db);
            await policyRepository.InsertAsync(MakePolicy(db.TestApplication.Id, false));
            var controller = CreateController(db, new FakePayReceiptVerifier(), true, 7003);

            // 主库策略关闭沙箱直发。
            var first = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(MakeCreate(7003, "sku.a"))));
            Assert.True(first.GetProperty("IsNeedPay").GetBoolean());

            // 修改应用策略不改变角色白名单。
            var appRow = db.MainDb.Queryable<ClientApiPolicyEntity>().Single();
            appRow.EnableSandBoxRecharge = true;
            await policyRepository.UpdateAsync(appRow);
            var secondController = CreateController(db, new FakePayReceiptVerifier(), true, 7003);
            var second = ClientApiResultReader.Data(ClientApiResultReader.Read(await secondController.Create(MakeCreate(7003, "sku.a"))));
            Assert.True(second.GetProperty("IsNeedPay").GetBoolean());
        }
    }

    [Fact]
    public async Task Create_GeneratesUniqueOrderIds()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7004);

            var first = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(MakeCreate(7004, "sku.a"))));
            var second = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(MakeCreate(7004, "sku.a"))));
            Assert.NotEqual(first.GetProperty("OrderId").GetString(), second.GetProperty("OrderId").GetString());
        }
    }

    [Fact]
    public async Task Verify_Success_MarksShipped_FillsProviderTransactionId()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7101, "pay_seed_v1", status: (int)OrderStatusEnum.Unpaid));
            var verifier = new FakePayReceiptVerifier
            {
                Result = GamePayVerifyResponse.Succeeded("txn_apple_1", "sku.gold", "{\"status\":0}"),
            };
            var controller = CreateController(db, verifier, userId: 7101);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Verify(
                                                                                 new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7101, OrderId = "pay_seed_v1", PayChannel = 100, ReceiptData = "receipt", TransactionId = "t1", })));
            Assert.Equal(0, data.GetProperty("Rcode").GetInt64());
            Assert.Equal("pay_seed_v1", data.GetProperty("OrderId").GetString());
            Assert.Equal("sku.gold", data.GetProperty("ProductId").GetString());
            Assert.Equal(1, verifier.CallCount);

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_seed_v1");
            Assert.Equal(OrderStatusEnum.Shipped, row.Status);
            Assert.Equal("txn_apple_1", row.ProviderTransactionId);
            Assert.Equal("{\"status\":0}", row.ReceiptJson);
        }
    }

    [Fact]
    public async Task Verify_IdempotentReplay_AlreadyShipped_ReturnsZeroWithoutVerifier()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7102, "pay_seed_v2", status: (int)OrderStatusEnum.Shipped));
            var verifier = new FakePayReceiptVerifier
            {
                Result = GamePayVerifyResponse.Pending("不应被调用"),
            };
            var controller = CreateController(db, verifier, userId: 7102);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Verify(
                                                                                 new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7102, OrderId = "pay_seed_v2", PayChannel = 7, PurchaseToken = "tok", })));
            Assert.Equal(0, data.GetProperty("Rcode").GetInt64());
            Assert.Equal(0, verifier.CallCount);
        }
    }

    [Fact]
    public async Task Verify_Pending_ReturnsRcode7_StatusUnchanged()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7103, "pay_seed_v3", status: (int)OrderStatusEnum.Unpaid));
            var verifier = new FakePayReceiptVerifier
            {
                Result = GamePayVerifyResponse.Pending("收据验证失败"),
            };
            var controller = CreateController(db, verifier, userId: 7103);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Verify(
                                                                                 new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7103, OrderId = "pay_seed_v3", PayChannel = 7, PurchaseToken = "tok", })));
            Assert.Equal(7, data.GetProperty("Rcode").GetInt64());

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_seed_v3");
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
            Assert.Null(row.ProviderTransactionId);
        }
    }

    [Fact]
    public async Task Verify_OrderMissing_ReturnsRcode60()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7104);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Verify(
                                                                                 new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7104, OrderId = "pay_nope", PayChannel = 100, ReceiptData = "r", })));
            Assert.Equal(60, data.GetProperty("Rcode").GetInt64());
            Assert.Equal("pay_nope", data.GetProperty("OrderId").GetString());
        }
    }

    [Fact]
    public async Task Verify_Rejected_ReturnsExplicitEnvelopeError_DoesNotCredit()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7105, "pay_seed_v4", status: (int)OrderStatusEnum.Unpaid));
            var verifier = new FakePayReceiptVerifier
            {
                Result = GamePayVerifyResponse.Rejected("支付渠道配置未加载: amazon"),
            };
            var controller = CreateController(db, verifier, userId: 7105);

            var root = ClientApiResultReader.Read(await controller.Verify(
                                                      new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7105, OrderId = "pay_seed_v4", PayChannel = 66, }));
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(root));
            Assert.NotEqual(0, ClientApiResultReader.Code(root));
            Assert.Equal(1, verifier.CallCount);

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_seed_v4");
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
        }
    }

    [Fact]
    public async Task Verify_TransactionIdBoundToOtherOrder_RejectsWithoutDoubleShipping()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            // 订单 A 已用 t-dup 发货并回填 ProviderTransactionId（verifyReceipt / Server API 任一路径的到账形态）
            var shipped = MakeOrder(db, 7106, "pay_dup_a", status: (int)OrderStatusEnum.Shipped);
            shipped.ProviderTransactionId = "t-dup";
            await repository.InsertAsync(shipped);
            // 订单 B 未到账，用同一渠道交易号重复验真
            await repository.InsertAsync(MakeOrder(db, 7106, "pay_dup_b", status: (int)OrderStatusEnum.Unpaid));
            var verifier = new FakePayReceiptVerifier
            {
                Result = GamePayVerifyResponse.Succeeded("t-dup", "sku.gold", "{\"status\":0}"),
            };
            var controller = CreateController(db, verifier, userId: 7106);

            var root = ClientApiResultReader.Read(await controller.Verify(
                                                      new GameUserPayVerifyRequest { PackageId = CommerceTestContext.PackageId, UserId = 7106, OrderId = "pay_dup_b", PayChannel = 100, TransactionId = "t-dup", }));
            //  跨订单幂等防重：信封错误拒绝，验真不执行，订单 B 不发货
            Assert.Equal((int)PaymentErrorCode.PayChannelNotSupported, ClientApiResultReader.Code(root));
            Assert.Equal(0, verifier.CallCount);

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_dup_b");
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
            Assert.Null(row.ProviderTransactionId);
        }
    }

    [Fact]
    public async Task Query_ByOrderId_ReturnsSingleOrder()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7201, "pay_q1", "sku.gold", amount: 660));
            await repository.InsertAsync(MakeOrder(db, 7201, "pay_q2", "sku.gem", amount: 1200));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7201);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Query(
                                                                                 new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7201, OrderId = "pay_q2", })));
            Assert.Equal("pay_q2", data.GetProperty("OrderId").GetString());
            Assert.Equal("sku.gem", data.GetProperty("ProductId").GetString());
            Assert.Equal((int)OrderStatusEnum.Unpaid, data.GetProperty("Status").GetInt64());
            Assert.False(data.GetProperty("Paid").GetBoolean());
            Assert.Equal(1200, data.GetProperty("Amount").GetInt64());
        }
    }

    [Fact]
    public async Task Query_ByProductId_ReturnsLatestForUser()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7202, "pay_p1", "sku.gold", id: 3001));
            await repository.InsertAsync(MakeOrder(db, 7202, "pay_p2", "sku.gold", id: 3002));
            // 其他用户的同商品订单不串
            await repository.InsertAsync(MakeOrder(db, 7203, "pay_p3", "sku.gold", id: 3003));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7202);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Query(
                                                                                 new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7202, ProductId = "sku.gold", })));
            Assert.Equal("pay_p2", data.GetProperty("OrderId").GetString());
        }
    }

    [Fact]
    public async Task Query_NotFound_ReturnsCode0_EmptyData()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7204);

            var byOrderId = ClientApiResultReader.Read(await controller.Query(
                                                           new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7204, OrderId = "pay_missing", }));
            Assert.Equal(0, ClientApiResultReader.Code(byOrderId));
            var data = ClientApiResultReader.Data(byOrderId);
            Assert.Equal(string.Empty, data.GetProperty("OrderId").GetString());
            Assert.False(data.GetProperty("Paid").GetBoolean());

            var byProductId = ClientApiResultReader.Read(await controller.Query(
                                                             new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7204, ProductId = "sku.none", }));
            Assert.Equal(0, ClientApiResultReader.Code(byProductId));
        }
    }

    [Fact]
    public async Task Query_PaidFlag_TrueOnlyWhenShippedOrLater()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7205, "pay_s1", status: (int)OrderStatusEnum.Unpaid));
            await repository.InsertAsync(MakeOrder(db, 7205, "pay_s2", status: (int)OrderStatusEnum.Shipped));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7205);

            var unpaid = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Query(
                                                                                   new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7205, OrderId = "pay_s1", })));
            Assert.False(unpaid.GetProperty("Paid").GetBoolean());

            var shipped = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Query(
                                                                                    new GameUserPayQueryRequest { PackageId = CommerceTestContext.PackageId, UserId = 7205, OrderId = "pay_s2", })));
            Assert.True(shipped.GetProperty("Paid").GetBoolean());
        }
    }

    [Fact]
    public async Task Report_RecordsIntoExistingOrder_DoesNotAdvanceStatus()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7301, "pay_r1", "sku.gold", payChannel: 100, status: (int)OrderStatusEnum.Unpaid));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7301);

            var root = ClientApiResultReader.Read(await controller.Report(
                                                      MakeReport(7301, "pay_r1", 990, 100)));
            Assert.Equal(0, ClientApiResultReader.Code(root));
            // 契约：Report 响应 data 为 null
            Assert.Equal(JsonValueKind.Null, ClientApiResultReader.Data(root).ValueKind);

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_r1");
            Assert.Equal(990, row.RealMoney);
            Assert.Equal("USD", row.Currency);
            Assert.Equal(12, row.Level);
            Assert.Equal("shop", row.StrScene);
            // 纯记账：订单状态与渠道字段不被推进
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
            Assert.Equal("100", row.PayChannel);
            Assert.Equal(1, db.MainDb.Queryable<GameOrderEntity>().Count(x => x.OrderId == "pay_r1"));
        }
    }

    [Theory]
    [InlineData("pay_unknown")]
    [InlineData("PO-ordinary-8004")]
    public async Task Report_UnknownOrder_ToleratedAndRecorded(string orderId)
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7302);

            var root = ClientApiResultReader.Read(await controller.Report(
                                                      MakeReport(7302, orderId, 199)));
            Assert.Equal(0, ClientApiResultReader.Code(root));

            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == orderId);
            Assert.Equal(orderId, row.ReportKey);
            Assert.Equal(0, row.ProtocolVersion);
            Assert.Equal("7302", row.AccountId);
            Assert.Equal("sku.gem", row.ProductId);
            Assert.Equal(199, row.RealMoney);
            Assert.Equal("7", row.PayChannel);
            // 容错记账行不冒充已到账
            Assert.Equal(OrderStatusEnum.Unpaid, row.Status);
        }
    }

    [Fact]
    public async Task Report_IdempotentOverwrite_SameOrderIdSingleRow()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreatePayRepository(db);
            await repository.InsertAsync(MakeOrder(db, 7303, "pay_r2", "sku.gold"));
            var controller = CreateController(db, new FakePayReceiptVerifier(), userId: 7303);

            await controller.Report(MakeReport(7303, "pay_r2", 990, 100));
            await controller.Report(MakeReport(7303, "pay_r2", 880, 100));

            Assert.Equal(1, db.MainDb.Queryable<GameOrderEntity>().Count(x => x.OrderId == "pay_r2"));
            var row = db.MainDb.Queryable<GameOrderEntity>().Single(x => x.OrderId == "pay_r2");
            Assert.Equal(880, row.RealMoney);
        }
    }

    [Fact]
    public void Controller_HasExplicitRouteAndHttpPostVerbs()
    {
        Assert.Equal("api/[controller]/[action]",
                     typeof(GameUserPayController).GetCustomAttribute<RouteAttribute>()?.Template);
        Assert.NotNull(typeof(GameUserPayController).GetMethod(nameof(GameUserPayController.Create))!.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(typeof(GameUserPayController).GetMethod(nameof(GameUserPayController.Verify))!.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(typeof(GameUserPayController).GetMethod(nameof(GameUserPayController.Query))!.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(typeof(GameUserPayController).GetMethod(nameof(GameUserPayController.Report))!.GetCustomAttribute<HttpPostAttribute>());
    }

    [SkippableFact]
    public async Task ConcurrentFirstReport_PostgresPreservesApplicationChannelAndPlayer()
    {
        Skip.IfNot(GameFrameX.Core.Tests.SqlSugar.PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            config.AopEvents = new global::SqlSugar.AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var left = new global::SqlSugar.SqlSugarClient(config))
            {
                using (var right = new global::SqlSugar.SqlSugarClient(config))
                {
                    left.CodeFirst.InitTables<GameOrderEntity, GameRoleEntity, GameAreaEntity, GamePurchaseOrderPolicyEntity>();
                    left.CodeFirst.InitTables<GameFrameX.Entity.Business.ApplicationEntity>();
                    GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(left, new GameFrameX.Entity.Business.ApplicationEntity { Id = 41, Name = "pay-a", Code = "pay-a", IsEnabled = true });
                    GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(left, new GameAreaEntity { Id = 401, ApplicationId = 41, IsEnabled = true });
                    GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(left, new GameRoleEntity { Id = 402, AreaId = 401, UserId = 403 });
                    left.CodeFirst.InitTables<GameAppPackageEntity, GamePaymentConfigEntity, GamePaymentConfigVersionEntity>();
                    GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(left, new GameAppPackageEntity { Id = CommerceTestContext.PackageId, ApplicationId = 41, IsEnabled = true });
                    SeedVersions(left, 41);
                    var verifier = new FakePayReceiptVerifier();
                    GameUserPayController Controller(global::SqlSugar.ISqlSugarClient db) => new(new Repository<GameOrderEntity>(db), new ClientApiOptionsProvider(db, new HttpContextAccessor()), verifier);
                    using (var start = new Barrier(2))
                    {
                        Task First(global::SqlSugar.ISqlSugarClient db) => Task.Run(async () =>
                        {
                            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(10)));
                            Assert.True((await Controller(db).ReportForApplicationAsync(MakeReport(403, "same", 100), 41)).IsSuccess);
                        });
                        await Task.WhenAll(First(left), First(right));
                        var original = Assert.Single(await left.Queryable<GameOrderEntity>().ToListAsync());
                        Assert.Equal("same", original.ReportKey);
                        Assert.Equal(41, original.ApplicationId);
                        Assert.Equal("403", original.AccountId);
                        Assert.Equal("402", original.PlayerId);
                        Assert.Equal("7", original.PayChannel);
                        // 渠道回调将外部订单号替换成渠道交易号，客户端仍持原始流水键。
                        await right.Updateable<GameOrderEntity>().SetColumns(row => row.OrderId == "provider-transaction")
                            .Where(row => row.Id == original.Id).ExecuteCommandAsync();
                        Assert.True((await Controller(left).ReportForApplicationAsync(MakeReport(403, "same", 250), 41)).IsSuccess);
                        var replay = Assert.Single(await left.Queryable<GameOrderEntity>().ToListAsync());
                        Assert.Equal(original.Id, replay.Id);
                        Assert.Equal("provider-transaction", replay.OrderId);
                        Assert.Equal("same", replay.ReportKey);
                        Assert.Equal(250, replay.RealMoney);
                        Assert.False((await Controller(left).ReportForApplicationAsync(MakeReport(404, "same", 200), 41)).IsSuccess);
                        Assert.False((await Controller(right).ReportForApplicationAsync(MakeReport(403, "same", 300), 42)).IsSuccess);
                        Assert.False((await Controller(left).ReportForApplicationAsync(MakeReport(403, "same", 400, 8), 41)).IsSuccess);
                        Assert.False((await Controller(left).ReportForApplicationAsync(MakeReport(403, "same", 400, 0), 41)).IsSuccess);
                        var final = Assert.Single(await left.Queryable<GameOrderEntity>().ToListAsync());
                        Assert.Equal(JsonSerializer.Serialize(replay), JsonSerializer.Serialize(final));
                    }
                }
            }
        }
    }

    private static GameUserPayController CreateController(ClientApiTestDb db, FakePayReceiptVerifier verifier, bool withAppContext = false, long userId = 7001)
    {
        db.InitBusinessTables(typeof(GameOrderEntity), typeof(ClientApiPolicyEntity));
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
            { db.SeedPackage(CommerceTestContext.PackageId, "pay.fixture"); }
        db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
        SeedVersions(db.MainDb, db.TestApplication.Id);
        var accessor = new HttpContextAccessor();
        var controller = new GameUserPayController(CreatePayRepository(db), new ClientApiOptionsProvider(db.MainDb, accessor), verifier);
        db.InitBusinessTables(typeof(GameRoleEntity), typeof(GameAreaEntity));
        if (!db.MainDb.Queryable<GameAreaEntity>().Any(x => x.Id == 2001))
        {
            db.SeedAreaClassify(10);
            db.SeedArea(2001, 10);
        }
        if (!db.MainDb.Queryable<GameRoleEntity>().Any(x => x.Id == userId + 10000))
            { db.SeedRole(userId + 10000, userId, 2001, isSandbox: userId is 7002 or 7401); }
        PlayerBusinessTestContext.Attach(controller, db, userId, packageId: CommerceTestContext.PackageId);
        accessor.HttpContext = controller.HttpContext;

        return controller;
    }


    private static Repository<GameOrderEntity> CreatePayRepository(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameOrderEntity));
        var dbProvider = db.MainDb;
        return new Repository<GameOrderEntity>(db.MainDb);
    }

    private static Repository<ClientApiPolicyEntity> CreatePolicyRepository(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(ClientApiPolicyEntity));
        var dbProvider = db.MainDb;
        return new Repository<ClientApiPolicyEntity>(db.MainDb);
    }

    internal static void SeedVersions(global::SqlSugar.ISqlSugarClient db, long app, long packageId = CommerceTestContext.PackageId)
    {
        if (db.Queryable<GamePaymentConfigEntity>().Any(c => c.ApplicationId == app && c.PackageId == packageId)) { return; }
        long id = 50000 + packageId * 1000;
        foreach (var channel in new[] { "apple", "google" })
        { foreach (var sandbox in new[] { false, true })
        {
            id++;
            GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(db, new GamePaymentConfigEntity
            {
                Id = id, ApplicationId = app, PackageId = packageId, PayChannel = channel,
                IsSandbox = sandbox, IsEnabled = true, CurrentVersionId = id + 100, ConfigJson = "{}", Remark = ""
            });
            GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(db, new GamePaymentConfigVersionEntity
            {
                Id = id + 100, ConfigId = id, ApplicationId = app, PackageId = packageId,
                PayChannel = channel, IsSandbox = sandbox, VersionNumber = 1, ConfigJson = "{}", MerchantFingerprint = "fixture"
            });
        } }
    }

    private static GameUserPayCreateRequest MakeCreate(long userId, string sku, int payChannel = 100)
    {
        return new GameUserPayCreateRequest
        {
            UserId = userId,
            PackageId = CommerceTestContext.PackageId,
            Sku = sku,
            PayChannel = payChannel,
            Platform = 1,
            Channel = 2,
            Country = "US",
            Amount = 990,
            ClientIp = "127.0.0.1",
        };
    }

    private static GameUserPayReportRequest MakeReport(long userId, string orderId, long realMoney, int payChannel = 7)
    {
        return new GameUserPayReportRequest
        {
            PackageId = CommerceTestContext.PackageId,
            UserId = userId,
            OrderId = orderId,
            RealMoney = realMoney,
            Currency = "USD",
            ProductId = "sku.gem",
            Level = 12,
            PayChannel = payChannel,
            StrScene = "shop",
            Channel = 2,
        };
    }

    private static GameOrderEntity MakeOrder(ClientApiTestDb db, long userId, string orderId, string sku = "sku.gold",
        int status = (int)OrderStatusEnum.Unpaid, long? amount = 990, int payChannel = 100, long id = 0)
    {
        return new GameOrderEntity
        {
            Id = id,
            ApplicationId = db.TestApplication.Id,
            SourcePackageId = CommerceTestContext.PackageId,
            EffectivePackageId = CommerceTestContext.PackageId,
            AccountId = userId.ToString(),
            PlayerId = (userId + 10000).ToString(),
            AreaId = 2001,
            OrderId = orderId,
            Sku = 0,
            ProductId = sku,
            Status = (OrderStatusEnum)status,
            Amount = amount.HasValue && amount.Value > 0 ? (uint)amount.Value : 0,
            PayChannel = payChannel.ToString(),
            Platform = "1",
            Channel = string.Empty,
            SubChannel = string.Empty,
            Country = "US",
            Content = string.Empty,
            AdventureSuffix = string.Empty,
        };
    }

    private static ClientApiPolicyEntity MakePolicy(long applicationId, bool enableSandbox)
    {
        return new ClientApiPolicyEntity
        {
            ApplicationId = applicationId,
            EnableSandBoxRecharge = enableSandbox,
            IsEnabled = true,
        };
    }

    /// <summary>
    /// 验真器假实现（成功 / pending / 拒绝三态由 Result 注入；CallCount 锁幂等不重跑）
    /// </summary>
    private sealed class FakePayReceiptVerifier : IPayReceiptVerifier
    {
        public int CallCount { get; private set; }
        public bool? LastSandbox { get; private set; }

        public GamePayVerifyResponse Result { get; set; } = GamePayVerifyResponse.Pending("默认 pending");

        public Task<GamePayVerifyResponse> VerifyAsync(GameOrderEntity order, GameUserPayVerifyRequest request)
        {
            CallCount++;
            LastSandbox = order.IsSandbox;
            return Task.FromResult(Result);
        }
    }
}
