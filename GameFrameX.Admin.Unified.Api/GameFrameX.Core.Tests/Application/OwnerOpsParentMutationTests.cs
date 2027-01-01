using GameFrameX.Core.Tests.HttpTesting;
using System.Reflection;
using System.Net;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using GameFrameX.Core.Tests.ClientApi;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>自定义父链写入口的正常授权回归；真实 MVC、guard、SQL 与本机 HTTP 协议对端。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OwnerOpsParentMutationTests
{
    private sealed record AreaAndPlayer(GameAreaEntity Area, GamePlayerEntity Player);

    private sealed record PaidShopOrder(GamePlayerOrderEntity Order, GamePlayerOrderFulfillmentEntity Ledger);

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public bool? UseSigningSection { get; init; }

        public Fixture() : base(true, "c411_owner_ops")
        {
        }

        public async Task Prepare()
        {
            await InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GameAppPlayerProfileEntity),
                typeof(GamePenaltyEntity), typeof(GamePenaltyAppealEntity), typeof(GameWebShopEntity), typeof(GameWebShopOrderEntity), typeof(GameAppPackageEntity),
                typeof(GameGoodsEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity),
                typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderFulfillmentEntity), typeof(GamePlayerOrderChannelTransactionEntity),
                typeof(OperationsParentMutationEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(GameOnlineConfigRolloutEntity),
                typeof(GameAppRemoteConfigEntity));
            var buttons = new List<long>();
            long next = 780000;
            foreach (var group in new[]
                     {
                         "gamePlayer:add,update,delete,updateToSandBox,updateToUnSandBox,sync",
                         "gamePenaltyAppeal:add,update,delete,review", "gameWebShopOrder:update,delete,redo", "gamePlayerOrderFulfillment:resend",
                         "gameRedeemCodeUseRecord:update,delete", "gameOnlineConfigRollout:publish,rollback"
                     })
            {
                var parts = group.Split(':');
                foreach (var action in parts[1].Split(','))
                {
                    var key = parts[0] + "Entity:" + action;
                    var existing = await Database.Db.Queryable<Entity.Global.GlobalMenuEntity>().FirstAsync(row => row.Key == key);
                    var button = existing?.Id ?? ++next;
                    buttons.Add(button);
                    if (existing == null)
                    {
                        await Database.SeedButtonAsync(button, key);
                    }

                    await Database.BindEndpointAsync("POST", $"api/{parts[0]}/{action}".ToLowerInvariant(), button);
                }
            }

            var writer = await Database.SeedRoleAsync("OWNER_OPS_WRITER", RoleUsageEnum.ApplicationTemplate, false, buttons.ToArray());
            await Database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.Member, writer);
            await ReloadEndpointCatalogAsync();
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            // 共享管线的创建应用探针与新增首装按钮重名；只为隔离夹具的探针换名，保留真实按钮及其全部授权。
            if (Database.Db.Queryable<Entity.Global.GlobalMenuEntity>().Any(row => row.Key == "application:add"
                                                                                   && row.Id != AuthorizationPipelineDatabase.CreateApplicationButton))
            {
                Database.Db.Updateable<Entity.Global.GlobalMenuEntity>()
                    .SetColumns(row => row.Key == "authorizationProbe:createApplication")
                    .Where(row => row.Id == AuthorizationPipelineDatabase.CreateApplicationButton && row.Key == "application:add")
                    .ExecuteCommand();
            }

            if (UseSigningSection is bool useSection)
            {
                var key = useSection
                    ? $"{FulfillmentOptions.SectionName}:{nameof(FulfillmentOptions.HttpSignSecret)}"
                    : FulfillmentOptions.HttpSignSecretEnvironmentVariable;
                var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [key] = FulfillmentTestOptions.SignSecret
                }).Build();
                services.AddSingleton(FulfillmentOptions.FromConfiguration(configuration));
            }

            services.AddHttpClient();
            services.AddScoped<IOnlineServerEndpointResolver, OnlineServerEndpointResolver>();
            services.AddHttpClient<IOnlineServerClient, OnlineServerClient>();
            services.AddScoped<IOnlineLiveOpsDispatchService, OnlineLiveOpsDispatchService>();
        }
    }

    [SkippableTheory]
    [InlineData("updateToSandBox")]
    [InlineData("updateToUnSandBox")]
    [InlineData("sync")]
    public async Task AuthorizedPlayerRemoteAction_CommitsClaimBeforeHttp_ThenUpdatesOnlyOriginalPlayer(string action)
    {
        var fixture = new Fixture();
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            {
                var db = fixture.Database.Db;
                var a = await Parents(db, fixture.ApplicationA, remote.Url);
                var b = await Parents(db, fixture.ApplicationB, remote.Url);
                using (var client = fixture.CreateClient())
                {
                    using (var reader = await fixture.SendAsync(client, "api/gamePlayer/" + action, AuthorizationPipelineDatabase.Member,
                               new { playerId = b.Player.Id.ToString() }, applicationId: fixture.ApplicationB))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
                        Assert.Equal(0, remote.Calls);
                        Assert.Equal(0, await db.Queryable<OperationsParentMutationEntity>().CountAsync());
                        var pending = fixture.SendAsync(client, "api/gamePlayer/" + action, AuthorizationPipelineDatabase.Member,
                            new { playerId = a.Player.Id.ToString(), rowVersion = a.Player.RowVersion }, applicationId: fixture.ApplicationA);
                        await remote.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
                        using (var observer = db.CopyNew())
                        {
                            var claim = await observer.Queryable<OperationsParentMutationEntity>().SingleAsync();
                            Assert.False(claim.Completed);
                            Assert.Equal(fixture.ApplicationA, claim.ApplicationId);
                            Assert.Equal(a.Player.Id, claim.TargetId);
                            Assert.Contains(a.Area.Id.ToString(), claim.SnapshotJson);
                        }

                        remote.Release.TrySetResult();
                        using (var response = await pending)
                        {
                            await Success(response);
                            var player = await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id);
                            if (action == "sync")
                            {
                                Assert.Equal(42, player.Level);
                            }
                            else
                            {
                                Assert.Equal(action == "updateToSandBox", player.IsSandbox);
                            }

                            Assert.True((await db.Queryable<OperationsParentMutationEntity>().SingleAsync()).Completed);
                            Assert.Null((await db.Queryable<GamePlayerEntity>().InSingleAsync(b.Player.Id)).IsSandbox);
                            Assert.Equal(1, remote.Calls);
                            using (var otherApplication = await fixture.SendAsync(client, "api/gamePlayer/" + action, AuthorizationPipelineDatabase.OperatorA,
                                       new { playerId = b.Player.Id.ToString(), rowVersion = b.Player.RowVersion }, applicationId: fixture.ApplicationB))
                            {
                                await Success(otherApplication);
                                var otherPlayer = await db.Queryable<GamePlayerEntity>().InSingleAsync(b.Player.Id);
                                if (action == "sync")
                                {
                                    Assert.Equal(42, otherPlayer.Level);
                                }
                                else
                                {
                                    Assert.Equal(action == "updateToSandBox", otherPlayer.IsSandbox);
                                }

                                Assert.Equal(2, remote.Calls);
                                Assert.True((await db.Queryable<OperationsParentMutationEntity>().SingleAsync(row => row.ApplicationId == fixture.ApplicationB)).Completed);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [SkippableFact]
    public async Task PlayerNetworkInterruption_KeepsOriginalState_AndBlocksAnotherActionUntilReconciled()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            {
                remote.Unknown = true;
                remote.Release.TrySetResult();
                var db = fixture.Database.Db;
                var a = await Parents(db, fixture.ApplicationA, remote.Url);
                using (var client = fixture.CreateClient())
                {
                    using (var interrupted = await fixture.SendAsync(client, "api/gamePlayer/updateToSandBox", AuthorizationPipelineDatabase.Member,
                               new { playerId = a.Player.Id.ToString(), rowVersion = a.Player.RowVersion }, applicationId: fixture.ApplicationA))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, interrupted.StatusCode);
                        using (var followup = await fixture.SendAsync(client, "api/gamePlayer/sync", AuthorizationPipelineDatabase.Member,
                                   new { playerId = a.Player.Id.ToString(), rowVersion = a.Player.RowVersion }, applicationId: fixture.ApplicationA))
                        {
                            Assert.NotEqual(HttpStatusCode.OK, followup.StatusCode);
                            Assert.Equal(1, remote.Calls);
                            var player = await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id);
                            Assert.Null(player.IsSandbox);
                            Assert.Equal(a.Player.RowVersion, player.RowVersion);
                            var operation = await db.Queryable<OperationsParentMutationEntity>().SingleAsync();
                            Assert.False(operation.Completed);
                            Assert.Equal(fixture.ApplicationA, operation.ApplicationId);
                            Assert.Equal("api/gamePlayer/updateToSandBox", operation.Route);
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthorizedShopRedo_ResendsThroughLedgerOnce_AndRejectsRepeatedOrUnlinkedRequests(bool useSigningSection)
    {
        // 两组数据均使用独占 PostgreSQL。第二组覆盖显式配置节，第一组覆盖环境变量回退。
        var fixture = new Fixture { UseSigningSection = useSigningSection };
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            {
                remote.Release.TrySetResult();
                var db = fixture.Database.Db;
                var a = await Parents(db, fixture.ApplicationA, remote.Url);
                var shop = await Insert(db, new GameWebShopEntity { ApplicationId = fixture.ApplicationA, Name = "shop", ItemJson = "[]" });
                // 关联订单：已认领未发货的网页商城订单，采购账本行「发送前失败耗尽」转人工（可重投），等待人工补发。
                var paid = await InsertPaidShopOrder(db, fixture.ApplicationA, a, shop);
                var order = paid.Order;
                var ledger = paid.Ledger;
                var orderRow = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id, OrderId = order.OrderId });
                var unlinked = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id, OrderId = "missing-" + Guid.NewGuid().ToString("N") });
                await InsertOrder(db, new GamePlayerOrderEntity
                {
                    ApplicationId = fixture.ApplicationA, SourcePackageId = (await Package(db, fixture.ApplicationA)).Id, EffectivePackageId = (await Package(db, fixture.ApplicationA)).Id,
                    AreaId = a.Area.Id, PlayerId = a.Player.Id.ToString(), AccountId = "77", OrderId = "shop-unledgred",
                    Amount = 100, Status = GamePlayerOrderStatusEnum.NotShipped, Content = Snapshot(), GrantDigest = FulfillmentItems.CanonicalDigest(Snapshot()), PayChannel = "网页支付"
                });
                var unledgred = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id, OrderId = "shop-unledgred" });
                using (var client = fixture.CreateClient())
                {
                    async Task<HttpResponseMessage> Redo(GameWebShopOrderEntity row, long actor = AuthorizationPipelineDatabase.Member, long? applicationId = null)
                    {
                        var current = await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(row.Id);
                        return await fixture.SendAsync(client, "api/gameWebShopOrder/redo", actor, new { id = row.Id, rowVersion = current.RowVersion }, applicationId: applicationId ?? fixture.ApplicationA);
                    }

                    using (var success = await Redo(orderRow))
                    {
                        var dispatched = await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(ledger.Id);
                        Assert.True(success.IsSuccessStatusCode, $"派发次数 {remote.Calls}，账本状态 {dispatched.Status}，原因 {dispatched.FailureReason}");
                        await Success(success);
                        // 与账本页「重发」同一服务方法：发送前失败耗尽的采购行复位重投恰一次，订单已发货、累充入账、失败单标记已补发。
                        Assert.Equal(1, remote.Calls);
                        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(ledger.Id)).Status);
                        Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await db.Queryable<GamePlayerOrderEntity>().InSingleAsync(order.Id)).Status);
                        Assert.Equal(100, (await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id)).AllRecharge);
                        Assert.True((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(orderRow.Id)).OrderStatus);
                    }

                    using (var repeated = await Redo(orderRow))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, repeated.StatusCode);
                        Assert.Equal(1, remote.Calls);
                    }

                    // 无关联订单 / 关联订单没有采购账本行：统一返回参数校验失败，不请求游戏服。
                    using (var missingOrder = await Redo(unlinked))
                    {
                        await AssertMissingPurchase(missingOrder);
                    }

                    using (var missingLedger = await Redo(unledgred))
                    {
                        await AssertMissingPurchase(missingLedger);
                    }

                    Assert.Equal(1, remote.Calls);
                    // 结果不明（超时未查到回执）的行：重做被 70100004 拒绝，不请求游戏服，账本行、订单、累充与侧表标记都不变。
                    var paidUnknown = await InsertPaidShopOrder(db, fixture.ApplicationA, a, shop, "overdue");
                    var unknownRow = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id, OrderId = paidUnknown.Order.OrderId, Reason = "overdue" });
                    using (var unknown = await Redo(unknownRow))
                    {
                        await AssertOutcomeUnknown(unknown);
                        Assert.Equal(1, remote.Calls);
                        var row = await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(paidUnknown.Ledger.Id);
                        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, row.Status);
                        Assert.Equal("overdue", row.FailureReason);
                        Assert.Equal(4, row.AttemptCount);
                        Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await db.Queryable<GamePlayerOrderEntity>().InSingleAsync(paidUnknown.Order.Id)).Status);
                        Assert.False((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(unknownRow.Id)).OrderStatus);
                    }

                    Assert.Equal(100, (await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id)).AllRecharge);
                    // 跨应用：B 的失败单不能被 A 的操作员重做；B 自己的操作员重做成功且只动 B 的订单、账本与角色。
                    var b = await Parents(db, fixture.ApplicationB, remote.Url);
                    var shopB = await Insert(db, new GameWebShopEntity { ApplicationId = fixture.ApplicationB, Name = "other-shop", ItemJson = "[]" });
                    var paidB = await InsertPaidShopOrder(db, fixture.ApplicationB, b, shopB);
                    var orderB = paidB.Order;
                    var ledgerB = paidB.Ledger;
                    var orderRowB = await Insert(db, new GameWebShopOrderEntity { AreaId = b.Area.Id, PlayerId = b.Player.Id, GameShopId = shopB.Id, OrderId = orderB.OrderId });
                    using (var foreign = await Redo(orderRowB))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, foreign.StatusCode);
                        Assert.Equal(1, remote.Calls);
                        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Review, (await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(ledgerB.Id)).Status);
                        Assert.Equal(0, (await db.Queryable<GamePlayerEntity>().InSingleAsync(b.Player.Id)).AllRecharge ?? 0);
                    }

                    using (var otherApplication = await Redo(orderRowB, AuthorizationPipelineDatabase.OperatorA, fixture.ApplicationB))
                    {
                        await Success(otherApplication);
                        Assert.Equal(2, remote.Calls);
                        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, (await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(ledgerB.Id)).Status);
                        Assert.True((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(orderRowB.Id)).OrderStatus);
                        Assert.Equal(100, (await db.Queryable<GamePlayerEntity>().InSingleAsync(b.Player.Id)).AllRecharge);
                        Assert.Equal(100, (await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id)).AllRecharge);
                    }

                    // 合法重发后对端中断：账本行转待核对、订单与累充不变，重做按已受理标记；该行从此只能核对，再经账本页重发会被 70100004 拒绝。
                    remote.Unknown = true;
                    var paidInterrupted = await InsertPaidShopOrder(db, fixture.ApplicationA, a, shop);
                    var interruptedRow = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id, OrderId = paidInterrupted.Order.OrderId, Reason = "second" });
                    using (var interrupted = await Redo(interruptedRow))
                    {
                        await Success(interrupted);
                        Assert.Equal(3, remote.Calls);
                        Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.AwaitingReceipt, (await db.Queryable<GamePlayerOrderFulfillmentEntity>().InSingleAsync(paidInterrupted.Ledger.Id)).Status);
                        Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await db.Queryable<GamePlayerOrderEntity>().InSingleAsync(paidInterrupted.Order.Id)).Status);
                        Assert.Equal(100, (await db.Queryable<GamePlayerEntity>().InSingleAsync(a.Player.Id)).AllRecharge);
                        Assert.True((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(interruptedRow.Id)).OrderStatus);
                    }

                    using (var afterUnknown = await Redo(interruptedRow))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, afterUnknown.StatusCode);
                        Assert.Equal(3, remote.Calls);
                    }

                    using (var ledgerResend = await fixture.SendAsync(client, "api/gamePlayerOrderFulfillment/resend", AuthorizationPipelineDatabase.Member, new { id = paidInterrupted.Ledger.Id, reason = "结果不明禁止重投" }, applicationId: fixture.ApplicationA))
                    {
                        await AssertOutcomeUnknown(ledgerResend);
                        Assert.Equal(3, remote.Calls);
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    /// <summary>结果不明的行被重发 / 重做拒绝：稳定错误码 70100004，消息说明只能核对。</summary>
    private static async Task AssertOutcomeUnknown(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        var root = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal((int)GamePlayerOrderOperationErrorCode.FulfillmentOutcomeUnknown, root.GetProperty("code").GetInt32());
        var message = global::System.Text.RegularExpressions.Regex.Replace(root.GetProperty("message").GetString()!, @"\\u([0-9A-Fa-f]{4})", match => ((char)Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
        Assert.Contains("只能核对", message, StringComparison.Ordinal);
    }

    /// <summary>与 Buy 同口径的奖励快照原文。</summary>
    private static string Snapshot()
    {
        return JsonSerializer.Serialize(new { RewardsItem = new[] { new { Id = 1, Count = 1 } } });
    }

    /// <summary>网页商城已认领未发货订单及其转人工的采购账本行（账本键沿用公开单号）；原因缺省为发送前失败耗尽（可重传）。</summary>
    private static async Task<PaidShopOrder> InsertPaidShopOrder(ISqlSugarClient db, long application, AreaAndPlayer parents, GameWebShopEntity shop, string reason = "not-sent-exhausted")
    {
        var publicId = "shop-" + Guid.NewGuid().ToString("N");
        // PostgreSQL 上订单的分包列有正数 CHECK 与 (application_id, 分包) 组合外键：按应用登记一张真实分包。
        var package = await Package(db, application);
        var order = await InsertOrder(db, new GamePlayerOrderEntity
        {
            ApplicationId = application, SourcePackageId = package.Id, EffectivePackageId = package.Id,
            AreaId = parents.Area.Id, PlayerId = parents.Player.Id.ToString(), AccountId = "77", OrderId = publicId,
            Amount = 100, Status = GamePlayerOrderStatusEnum.NotShipped, Content = Snapshot(), GrantDigest = FulfillmentItems.CanonicalDigest(Snapshot()),
            PayChannel = "网页支付", ProviderTransactionId = "txn-" + publicId, ProductId = shop.Id.ToString(CultureInfo.InvariantCulture)
        });
        await GamePlayerOrder.FulfillmentTestSeed.SeedConfirmedTransactionAsync(db, order.Id);
        var ledger = await Insert(db, new GamePlayerOrderFulfillmentEntity
        {
            ApplicationId = application, OrderId = order.Id, PayChannel = "网页支付", ProviderTransactionId = "txn-" + publicId, ProductId = shop.Id.ToString(CultureInfo.InvariantCulture),
            PlayerId = parents.Player.Id.ToString(), AreaId = parents.Area.Id, AccountId = "77", Amount = 100, ItemsJson = "[]", Type = GamePlayerOrderFulfillmentTypeEnum.Purchase,
            Status = GamePlayerOrderFulfillmentStatusEnum.Review, FailureReason = reason, IdempotencyKey = "purchase:" + application + ":" + publicId, AttemptCount = 4
        });
        return new PaidShopOrder(order, ledger);
    }

    /// <summary>应用下的一张分包（幂等）：网页商城订单的来源包与生效包都指向它。</summary>
    private static async Task<GameAppPackageEntity> Package(ISqlSugarClient db, long application)
    {
        var existing = await db.Queryable<GameAppPackageEntity>().FirstAsync(row => row.ApplicationId == application);
        if (existing != null)
        {
            return existing;
        }

        return await Insert(db, new GameAppPackageEntity
        {
            ApplicationId = application, Name = "shop-package", PackageName = "shop-" + application.ToString(CultureInfo.InvariantCulture),
            PlatformCode = "web", PlatformName = "Web", ChannelCode = "official", ChannelName = "Official", IsEnabled = true
        });
    }

    [SkippableFact]
    public async Task AuthorizedRollout_PublishAndRollbackPreserveHistory_AndUnknownVersionRemainsPending()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            {
                remote.Release.TrySetResult();
                var db = fixture.Database.Db;
                var a = await Parents(db, fixture.ApplicationA, remote.Url);
                var source = await Insert(db, new GameAppRemoteConfigEntity { ApplicationId = fixture.ApplicationA });
                var segment = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = fixture.ApplicationA, SyncStatus = OnlinePlayerSegmentSyncStatus.Synced });
                using (var client = fixture.CreateClient())
                {
                    object Publish(int percent)
                    {
                        return new { serverId = a.Area.Id, configKind = 1, configKey = source.Id.ToString(), segmentId = segment.Id, percent, reason = "normal publication" };
                    }

                    foreach (var percent in new[] { 1, 100 })
                    {
                        using (var response = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                   Publish(percent), applicationId: fixture.ApplicationA))
                        {
                            await Success(response);
                        }
                    }

                    using (var rollback = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/rollback", AuthorizationPipelineDatabase.Member,
                               new { serverId = a.Area.Id, configKind = 1, configKey = source.Id.ToString(), targetVersion = 1, reason = "normal rollback" }, applicationId: fixture.ApplicationA))
                    {
                        await Success(rollback);
                        var versions = await db.Queryable<GameOnlineConfigRolloutEntity>().OrderBy(row => row.ConfigVersion).ToListAsync();
                        Assert.Equal(new[] { 1, 2, 3 }, versions.Select(row => row.ConfigVersion));
                        Assert.All(versions.Take(2), row => Assert.Equal(OnlineConfigRolloutStatus.RolledBack, row.Status));
                        Assert.Equal(OnlineConfigRolloutStatus.Published, versions[2].Status);
                        Assert.Equal(1, versions[2].TargetVersion);
                        Assert.Equal(1, versions[2].Percent);
                        Assert.Equal("confirmed", versions[2].OnlineConfirmVersion);
                        using (var missingHistory = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/rollback", AuthorizationPipelineDatabase.Member,
                                   new { serverId = a.Area.Id, configKind = 1, configKey = source.Id.ToString(), targetVersion = 999, reason = "missing history version" }, applicationId: fixture.ApplicationA))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, missingHistory.StatusCode);
                            Assert.Equal(3, remote.Calls);
                            Assert.Equal(3, await db.Queryable<GameOnlineConfigRolloutEntity>().CountAsync());
                            var anotherArea = await Insert(db, new GameAreaEntity { ApplicationId = fixture.ApplicationA, HttpManageUrl = remote.Url, ServerStatus = GameServerStatus.Online });
                            using (var anotherServer = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/rollback", AuthorizationPipelineDatabase.Member,
                                       new { serverId = anotherArea.Id, configKind = 1, configKey = source.Id.ToString(), targetVersion = 1, reason = "restore history to another owned server" },
                                       applicationId: fixture.ApplicationA))
                            {
                                await Success(anotherServer);
                                var restored = await db.Queryable<GameOnlineConfigRolloutEntity>().SingleAsync(row => row.ServerId == anotherArea.Id);
                                Assert.Equal(4, restored.ConfigVersion);
                                Assert.Equal(1, restored.TargetVersion);
                                Assert.Equal(1, restored.Percent);
                                Assert.Equal(OnlineConfigRolloutStatus.Published, restored.Status);
                                remote.Unknown = true;
                                using (var unknown = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                           Publish(50), applicationId: fixture.ApplicationA))
                                {
                                    Assert.NotEqual(HttpStatusCode.OK, unknown.StatusCode);
                                    using (var retry = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                               Publish(50), applicationId: fixture.ApplicationA))
                                    {
                                        Assert.NotEqual(HttpStatusCode.OK, retry.StatusCode);
                                        Assert.Equal(5, remote.Calls);
                                        var pending = await db.Queryable<GameOnlineConfigRolloutEntity>().SingleAsync(row => row.ConfigVersion == 5);
                                        Assert.Equal(OnlineConfigRolloutStatus.Dispatching, pending.Status);
                                        Assert.Null(pending.OnlineConfirmVersion);
                                        Assert.Equal(OnlineConfigRolloutStatus.Published, (await db.Queryable<GameOnlineConfigRolloutEntity>().InSingleAsync(versions[2].Id)).Status);
                                        remote.Unknown = false;
                                        var b = await Parents(db, fixture.ApplicationB, remote.Url);
                                        var sourceB = await Insert(db, new GameAppRemoteConfigEntity { ApplicationId = fixture.ApplicationB });
                                        var segmentB = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = fixture.ApplicationB, SyncStatus = OnlinePlayerSegmentSyncStatus.Synced });
                                        using (var otherApplication = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.OperatorA,
                                                   new { serverId = b.Area.Id, configKind = 1, configKey = sourceB.Id.ToString(), segmentId = segmentB.Id, percent = 50, reason = "other application normal publish" },
                                                   applicationId: fixture.ApplicationB))
                                        {
                                            await Success(otherApplication);
                                            Assert.Equal(6, remote.Calls);
                                            Assert.Equal(OnlineConfigRolloutStatus.Published, (await db.Queryable<GameOnlineConfigRolloutEntity>().SingleAsync(row => row.ServerId == b.Area.Id)).Status);
                                            remote.MissingConfirmation = true;
                                            var uncertainSource = await Insert(db, new GameAppRemoteConfigEntity { ApplicationId = fixture.ApplicationA });
                                            var uncertainKey = uncertainSource.Id.ToString();
                                            var unconfirmedRequest = new { serverId = a.Area.Id, configKind = 1, configKey = uncertainKey, segmentId = segment.Id, percent = 50, reason = "optional confirmation version" };
                                            using (var withoutVersion = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                                       unconfirmedRequest, applicationId: fixture.ApplicationA))
                                            {
                                                await Success(withoutVersion);
                                                var withoutVersionRow = await db.Queryable<GameOnlineConfigRolloutEntity>().SingleAsync(row => row.ConfigKey == uncertainKey);
                                                Assert.Equal(OnlineConfigRolloutStatus.Published, withoutVersionRow.Status);
                                                Assert.Null(withoutVersionRow.OnlineConfirmVersion);
                                                remote.MissingConfirmation = false;
                                                using (var nextVersion = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                                           unconfirmedRequest, applicationId: fixture.ApplicationA))
                                                {
                                                    await Success(nextVersion);
                                                    Assert.Equal(8, remote.Calls);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [SkippableFact]
    public async Task AuthorizedAppeal_CreateReviewAndDelete_PreservePenaltyAndReviewerFacts()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.Prepare();
            var db = fixture.Database.Db;
            var penalty = await Insert(db, new GamePenaltyEntity { ApplicationId = fixture.ApplicationA, Status = PenaltyStatusEnum.Active });
            using (var client = fixture.CreateClient())
            {
                using (var add = await fixture.SendAsync(client, "api/gamePenaltyAppeal/add", AuthorizationPipelineDatabase.Member,
                           new { penaltyId = penalty.Id, appellantId = 77, reason = "normal appeal", status = 2 }, applicationId: fixture.ApplicationA))
                {
                    await Success(add);
                    var appeal = await db.Queryable<GamePenaltyAppealEntity>().SingleAsync();
                    Assert.Equal(AppealStatusEnum.Pending, appeal.Status);
                    using (var review = await fixture.SendAsync(client, "api/gamePenaltyAppeal/review", AuthorizationPipelineDatabase.Member,
                               new { id = appeal.Id, approve = true, remark = "reviewed" }, applicationId: fixture.ApplicationA))
                    {
                        await Success(review);
                        appeal = await db.Queryable<GamePenaltyAppealEntity>().InSingleAsync(appeal.Id);
                        penalty = await db.Queryable<GamePenaltyEntity>().InSingleAsync(penalty.Id);
                        Assert.Equal(AppealStatusEnum.Approved, appeal.Status);
                        Assert.Equal(AuthorizationPipelineDatabase.Member, appeal.ReviewerId);
                        Assert.Equal(PenaltyStatusEnum.Revoked, penalty.Status);
                        Assert.Equal(appeal.Id, penalty.SourceAppealId);
                        using (var delete = await fixture.SendAsync(client, "api/gamePenaltyAppeal/delete", AuthorizationPipelineDatabase.Member,
                                   new { id = appeal.Id, rowVersion = appeal.RowVersion }, applicationId: fixture.ApplicationA))
                        {
                            await Success(delete);
                            Assert.True((await db.Queryable<GamePenaltyAppealEntity>().ClearFilter().InSingleAsync(appeal.Id)).IsDeleted);
                            Assert.Equal(PenaltyStatusEnum.Revoked, (await db.Queryable<GamePenaltyEntity>().InSingleAsync(penalty.Id)).Status);
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [SkippableTheory]
    [InlineData("gamePlayer")]
    [InlineData("gamePenaltyAppeal")]
    [InlineData("gameWebShopOrder")]
    [InlineData("gameRedeemCodeUseRecord")]
    public async Task AuthorizedParentCrud_KeepsNewParentValidationAndOptimisticConcurrency(string group)
    {
        var fixture = new Fixture();
        try
        {
            await fixture.Prepare();
            var db = fixture.Database.Db;
            foreach (var scope in new[]
                     {
                         new { Application = fixture.ApplicationA, Actor = AuthorizationPipelineDatabase.Member },
                         new { Application = fixture.ApplicationB, Actor = AuthorizationPipelineDatabase.OperatorA }
                     })
            {
                var a = await Parents(db, scope.Application, "http://127.0.0.1:1");
                var shop = await Insert(db, new GameWebShopEntity { ApplicationId = scope.Application, ItemJson = "[]" });
                var code = await Insert(db, new GameRedeemCodeEntity { ApplicationId = scope.Application, AreaId = a.Area.Id, Code = "normal-code" });
                var penalty = await Insert(db, new GamePenaltyEntity { ApplicationId = scope.Application, Status = PenaltyStatusEnum.Active });
                EntityBase entity;
                switch (group)
                {
                    case "gamePlayer": entity = a.Player; break;
                    case "gamePenaltyAppeal": entity = await Insert(db, new GamePenaltyAppealEntity { PenaltyId = penalty.Id, Reason = "before" }); break;
                    case "gameWebShopOrder": entity = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, GameShopId = shop.Id }); break;
                    default: entity = await Insert(db, new GameRedeemCodeUseRecordEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, Code = code.Code }); break;
                }

                async Task<EntityBase> Read()
                {
                    return group switch
                    {
                        "gamePlayer" => await db.Queryable<GamePlayerEntity>().ClearFilter().InSingleAsync(entity.Id),
                        "gamePenaltyAppeal" => await db.Queryable<GamePenaltyAppealEntity>().ClearFilter().InSingleAsync(entity.Id),
                        "gameWebShopOrder" => await db.Queryable<GameWebShopOrderEntity>().ClearFilter().InSingleAsync(entity.Id),
                        _ => await db.Queryable<GameRedeemCodeUseRecordEntity>().ClearFilter().InSingleAsync(entity.Id)
                    };
                }

                using (var client = fixture.CreateClient())
                {
                    var body = new Dictionary<string, object>
                    {
                        ["id"] = entity.Id, ["rowVersion"] = entity.RowVersion ?? 0,
                        ["playerId"] = group == "gamePlayer" ? (object)entity.Id.ToString() : a.Player.Id,
                        ["areaId"] = a.Area.Id, ["userId"] = 77,
                        ["gameShopId"] = shop.Id, ["penaltyId"] = penalty.Id, ["code"] = code.Code,
                        ["reason"] = "normal edit", ["name"] = "normal edit"
                    };
                    using (var update = await fixture.SendAsync(client, "api/" + group + "/update", scope.Actor,
                               body, applicationId: scope.Application))
                    {
                        await Success(update);
                        var updated = await Read();
                        Assert.NotEqual(entity.RowVersion, updated.RowVersion);
                        var beforeStale = JsonSerializer.Serialize(updated, updated.GetType());
                        body["name"] = "stale edit";
                        body["reason"] = "stale edit";
                        using (var stale = await fixture.SendAsync(client, "api/" + group + "/update", scope.Actor,
                                   body, applicationId: scope.Application))
                        {
                            Assert.NotEqual(HttpStatusCode.OK, stale.StatusCode);
                            var afterStale = await Read();
                            Assert.Equal(beforeStale, JsonSerializer.Serialize(afterStale, afterStale.GetType()));
                            using (var delete = await fixture.SendAsync(client, "api/" + group + "/delete", scope.Actor,
                                       new { id = entity.Id, rowVersion = updated.RowVersion }, applicationId: scope.Application))
                            {
                                await Success(delete);
                                Assert.True((await Read()).IsDeleted);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task<AreaAndPlayer> Parents(ISqlSugarClient db, long application, string url)
    {
        var area = await Insert(db, new GameAreaEntity { ApplicationId = application, HttpManageUrl = url, ServerStatus = GameServerStatus.Online });
        var player = await Insert(db, new GamePlayerEntity { AreaId = area.Id, UserId = 77, Name = "player", IsSandbox = null });
        await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = application, UserId = 77 });
        return new AreaAndPlayer(area, player);
    }

    private static async Task<T> Insert<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        // 保留账本 NULL 历史，与首次创建的未投递行一致。
        foreach (var property in typeof(T).GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)
                                                                                               && (typeof(T) != typeof(GamePlayerOrderFulfillmentEntity) || property.Name != nameof(GamePlayerOrderFulfillmentEntity.ConsumedNegativeReceipts))))
        {
            if (property.GetValue(entity) == null)
            {
                property.SetValue(entity, string.Empty);
            }
        }

        await db.Insertable(entity).ExecuteCommandAsync();
        return entity;
    }

    /// <summary>订单行：可空字符串列保持 NULL。通用 Insert 把 null 字符串填成空串，会撞上 apple_transaction_id 等唯一索引。</summary>
    private static async Task<GamePlayerOrderEntity> InsertOrder(ISqlSugarClient db, GamePlayerOrderEntity order)
    {
        foreach (var property in typeof(GamePlayerOrderEntity).GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)
                                                                                                                   && property.GetCustomAttribute<SugarColumn>()?.IsNullable != true))
        {
            if (property.GetValue(order) == null)
            {
                property.SetValue(order, string.Empty);
            }
        }

        await db.Insertable(order).ExecuteCommandAsync();
        return order;
    }

    private static async Task Success(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.Equal(0, JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetInt32());
    }

    /// <summary>缺少订单和缺少账本使用相同的枚举错误文案，不暴露具体关联状态。</summary>
    private static async Task AssertMissingPurchase(HttpResponseMessage response)
    {
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        var root = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        const CommonErrorCode expected = CommonErrorCode.ParameterValidationFailed;
        Assert.Equal((int)expected, root.GetProperty("code").GetInt32());
        Assert.Equal(Localization.Errors.ErrorLocalizer.Localize(expected), root.GetProperty("message").GetString());
    }

    private sealed class Remote : IAsyncDisposable
    {
        private WebApplication _app = null!;
        public string Url => _app.Urls.Single();
        public int Calls;
        public bool Unknown;
        public bool MissingConfirmation;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static async Task<Remote> Start()
        {
            var remote = new Remote();
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            remote._app = IsolatedControllerHost<RemoteDispatchTestController>.Build<RequestDelegate>(builder, async (HttpContext context) =>
            {
                var body = await context.Request.ReadFromJsonAsync<JsonElement>();
                Interlocked.Increment(ref remote.Calls);
                remote.Entered.TrySetResult();
                await remote.Release.Task;
                if (remote.Unknown)
                {
                    context.Abort();
                    return;
                }

                var path = context.Request.Path.Value!;
                // 角色中心发货线协议：回显请求的意图键与公开单号，声明已持久发放（统一信封 data 为回执 JSON 字符串）。
                object data = path.Contains("req_player_send_item", StringComparison.Ordinal)
                    ? new
                    {
                        granted = true, final = true, receiptId = "receipt-" + Field(body, "idempotencyKey"), committedAt = 1800000100,
                        grantDigest = Field(body, "grantDigest"), orderId = Field(body, "orderId"), idempotencyKey = Field(body, "idempotencyKey")
                    }
                    : path.Contains("online/admin", StringComparison.Ordinal)
                        ? new { Code = 0, Data = new { ConfirmVersion = remote.MissingConfirmation ? null : "confirmed" } }
                        : new { PlayerInfo = new { Level = 42, Avatar = 3, State = 1, Gender = false, AvatarFrame = 4, CurrentLevelConfigId = 5, CurrentExp = 6 } };
                await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(data) });
            });
            await remote._app.StartAsync();
            return remote;
        }

        public async ValueTask DisposeAsync()
        {
            Release.TrySetResult();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        /// <summary>按名称忽略大小写读取请求 JSON 的字符串字段（线协议请求为 camelCase）。</summary>
        private static string Field(JsonElement body, string name)
        {
            return body.EnumerateObject().First(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value.GetString() ?? string.Empty;
        }
    }
}