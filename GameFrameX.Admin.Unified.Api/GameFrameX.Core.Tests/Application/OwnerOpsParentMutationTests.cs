using System.Net;
using System.Text.Json;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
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
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>自定义父链写入口的正常授权回归；真实 MVC、guard、SQL 与本机 HTTP 协议对端。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OwnerOpsParentMutationTests
{
    private sealed record AreaAndRole(GameAreaEntity Area, GameRoleEntity Role);

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture(bool postgres) : base(postgres, "c411_owner_ops") { }
        public async Task Prepare()
        {
            await InitializeAsync(); EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GameRoleEntity), typeof(GameAppPlayerProfileEntity),
                typeof(GamePenaltyEntity), typeof(GamePenaltyAppealEntity), typeof(GameWebShopEntity), typeof(GameWebShopOrderEntity),
                typeof(GameGoodsEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity),
                typeof(OperationsParentMutationEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(GameOnlineConfigRolloutEntity),
                typeof(GameAppRemoteConfigEntity));
            var buttons = new List<long>();
            long next = 780000;
            foreach (var group in new[] { "gameRole:add,update,delete,updateToSandBox,updateToUnSandBox,sync",
                         "gamePenaltyAppeal:add,update,delete,review", "gameWebShopOrder:update,delete,redo",
                         "gameRedeemCodeUseRecord:update,delete", "gameOnlineConfigRollout:publish,rollback" })
            {
                var parts = group.Split(':');
                foreach (var action in parts[1].Split(','))
                {
                    var key = parts[0] + "Entity:" + action;
                    var existing = await Database.Db.Queryable<GameFrameX.Entity.Global.GlobalMenuEntity>().FirstAsync(row => row.Key == key);
                    var button = existing?.Id ?? ++next; buttons.Add(button);
                    if (existing == null) { await Database.SeedButtonAsync(button, key); }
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
            if (Database.Db.Queryable<GameFrameX.Entity.Global.GlobalMenuEntity>().Any(row => row.Key == "application:add"
                && row.Id != AuthorizationPipelineDatabase.CreateApplicationButton))
                { Database.Db.Updateable<GameFrameX.Entity.Global.GlobalMenuEntity>()
                    .SetColumns(row => row.Key == "authorizationProbe:createApplication")
                    .Where(row => row.Id == AuthorizationPipelineDatabase.CreateApplicationButton && row.Key == "application:add")
                    .ExecuteCommand(); }
            services.AddHttpClient();
            services.AddScoped<IOnlineServerEndpointResolver, OnlineServerEndpointResolver>();
            services.AddHttpClient<IOnlineServerClient, OnlineServerClient>();
            services.AddScoped<IOnlineLiveOpsDispatchService, OnlineLiveOpsDispatchService>();
        }
    }

    [SkippableTheory]
    [InlineData(false, "updateToSandBox")]
    [InlineData(true, "updateToSandBox")]
    [InlineData(false, "updateToUnSandBox")]
    [InlineData(true, "updateToUnSandBox")]
    [InlineData(false, "sync")]
    [InlineData(true, "sync")]
    public async Task AuthorizedRoleRemoteAction_CommitsClaimBeforeHttp_ThenUpdatesOnlyOriginalRole(bool postgres, string action)
    {
        var fixture = new Fixture(postgres);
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
                    using (var reader = await fixture.SendAsync(client, "api/gameRole/" + action, AuthorizationPipelineDatabase.Member,
                        new { roleId = b.Role.Id.ToString() }, applicationId: fixture.ApplicationB))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
                        Assert.Equal(0, remote.Calls);
                        Assert.Equal(0, await db.Queryable<OperationsParentMutationEntity>().CountAsync());
                        var pending = fixture.SendAsync(client, "api/gameRole/" + action, AuthorizationPipelineDatabase.Member,
                            new { roleId = a.Role.Id.ToString(), rowVersion = a.Role.RowVersion }, applicationId: fixture.ApplicationA);
                        await remote.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
                        using (var observer = db.CopyNew())
                        {
                            var claim = await observer.Queryable<OperationsParentMutationEntity>().SingleAsync();
                            Assert.False(claim.Completed); Assert.Equal(fixture.ApplicationA, claim.ApplicationId);
                            Assert.Equal(a.Role.Id, claim.TargetId); Assert.Contains(a.Area.Id.ToString(), claim.SnapshotJson);
                        }
                        remote.Release.TrySetResult();
                        using (var response = await pending)
                        {
                            await Success(response);
                            var role = await db.Queryable<GameRoleEntity>().InSingleAsync(a.Role.Id);
                            if (action == "sync") { Assert.Equal(42, role.Level); }
                            else { Assert.Equal(action == "updateToSandBox", role.IsSandbox); }
                            Assert.True((await db.Queryable<OperationsParentMutationEntity>().SingleAsync()).Completed);
                            Assert.Null((await db.Queryable<GameRoleEntity>().InSingleAsync(b.Role.Id)).IsSandbox);
                            Assert.Equal(1, remote.Calls);
                            using (var otherApplication = await fixture.SendAsync(client, "api/gameRole/" + action, AuthorizationPipelineDatabase.OperatorA,
                                new { roleId = b.Role.Id.ToString(), rowVersion = b.Role.RowVersion }, applicationId: fixture.ApplicationB))
                            {
                                await Success(otherApplication);
                                var otherRole = await db.Queryable<GameRoleEntity>().InSingleAsync(b.Role.Id);
                                if (action == "sync") { Assert.Equal(42, otherRole.Level); }
                                else { Assert.Equal(action == "updateToSandBox", otherRole.IsSandbox); }
                                Assert.Equal(2, remote.Calls);
                                Assert.True((await db.Queryable<OperationsParentMutationEntity>().SingleAsync(row => row.ApplicationId == fixture.ApplicationB)).Completed);
                            }
                        }
                    }
                }
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RoleNetworkInterruption_KeepsOriginalState_AndBlocksAnotherActionUntilReconciled(bool postgres)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            { remote.Unknown = true; remote.Release.TrySetResult();
            var db = fixture.Database.Db;
            var a = await Parents(db, fixture.ApplicationA, remote.Url);
            using (var client = fixture.CreateClient())
            {
                using (var interrupted = await fixture.SendAsync(client, "api/gameRole/updateToSandBox", AuthorizationPipelineDatabase.Member,
                    new { roleId = a.Role.Id.ToString(), rowVersion = a.Role.RowVersion }, applicationId: fixture.ApplicationA))
                {
                    Assert.NotEqual(HttpStatusCode.OK, interrupted.StatusCode);
                    using (var followup = await fixture.SendAsync(client, "api/gameRole/sync", AuthorizationPipelineDatabase.Member,
                        new { roleId = a.Role.Id.ToString(), rowVersion = a.Role.RowVersion }, applicationId: fixture.ApplicationA))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, followup.StatusCode); Assert.Equal(1, remote.Calls);
                        var role = await db.Queryable<GameRoleEntity>().InSingleAsync(a.Role.Id);
                        Assert.Null(role.IsSandbox); Assert.Equal(a.Role.RowVersion, role.RowVersion);
                        var operation = await db.Queryable<OperationsParentMutationEntity>().SingleAsync();
                        Assert.False(operation.Completed); Assert.Equal(fixture.ApplicationA, operation.ApplicationId);
                        Assert.Equal("api/gameRole/updateToSandBox", operation.Route);
                    }
                }
            }
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthorizedShopRedo_CommitsOnlyOnce_AndUnknownResultKeepsPendingOperation(bool postgres)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            {
                var db = fixture.Database.Db;
                var a = await Parents(db, fixture.ApplicationA, remote.Url);
                var shop = await Insert(db, new GameWebShopEntity { ApplicationId = fixture.ApplicationA, Name = "shop", ItemJson = "[]" });
                var order = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, RoleId = a.Role.Id, GameShopId = shop.Id });
                using (var client = fixture.CreateClient())
                {
                    var pending = fixture.SendAsync(client, "api/gameWebShopOrder/redo", AuthorizationPipelineDatabase.Member,
                        new { id = order.Id, rowVersion = order.RowVersion }, applicationId: fixture.ApplicationA);
                    await remote.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
                    using (var observer = db.CopyNew())
                    {
                        Assert.False((await observer.Queryable<OperationsParentMutationEntity>().SingleAsync()).Completed);
                        Assert.False((await observer.Queryable<GameWebShopOrderEntity>().InSingleAsync(order.Id)).OrderStatus);
                    }
                    remote.Release.TrySetResult();
                    using (var success = await pending)
                    { await Success(success);
                    Assert.True((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(order.Id)).OrderStatus);
                    using (var repeated = await fixture.SendAsync(client, "api/gameWebShopOrder/redo", AuthorizationPipelineDatabase.Member,
                        new { id = order.Id, rowVersion = (await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(order.Id)).RowVersion }, applicationId: fixture.ApplicationA))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, repeated.StatusCode); Assert.Equal(1, remote.Calls);
                        var unknown = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, RoleId = a.Role.Id, GameShopId = shop.Id });
                        remote.Unknown = true;
                        using (var failure = await fixture.SendAsync(client, "api/gameWebShopOrder/redo", AuthorizationPipelineDatabase.Member,
                            new { id = unknown.Id, rowVersion = unknown.RowVersion }, applicationId: fixture.ApplicationA))
                        {
                            Assert.NotEqual(HttpStatusCode.OK, failure.StatusCode);
                            using (var retry = await fixture.SendAsync(client, "api/gameWebShopOrder/redo", AuthorizationPipelineDatabase.Member,
                                new { id = unknown.Id, rowVersion = unknown.RowVersion }, applicationId: fixture.ApplicationA))
                            {
                                Assert.NotEqual(HttpStatusCode.OK, retry.StatusCode); Assert.Equal(2, remote.Calls);
                                Assert.False((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(unknown.Id)).OrderStatus);
                                Assert.False((await db.Queryable<OperationsParentMutationEntity>().SingleAsync(row => row.TargetId == unknown.Id)).Completed);
                                remote.Unknown = false;
                                var b = await Parents(db, fixture.ApplicationB, remote.Url);
                                var shopB = await Insert(db, new GameWebShopEntity { ApplicationId = fixture.ApplicationB, Name = "other-shop", ItemJson = "[]" });
                                var orderB = await Insert(db, new GameWebShopOrderEntity { AreaId = b.Area.Id, RoleId = b.Role.Id, GameShopId = shopB.Id });
                                using (var otherApplication = await fixture.SendAsync(client, "api/gameWebShopOrder/redo", AuthorizationPipelineDatabase.OperatorA,
                                    new { id = orderB.Id, rowVersion = orderB.RowVersion }, applicationId: fixture.ApplicationB))
                                {
                                    await Success(otherApplication); Assert.Equal(3, remote.Calls);
                                    Assert.True((await db.Queryable<GameWebShopOrderEntity>().InSingleAsync(orderB.Id)).OrderStatus);
                                }
                            }
                        }
                    }
                    }
                }
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthorizedRollout_PublishAndRollbackPreserveHistory_AndUnknownVersionRemainsPending(bool postgres)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.Prepare();
            await using (var remote = await Remote.Start())
            { remote.Release.TrySetResult();
            var db = fixture.Database.Db;
            var a = await Parents(db, fixture.ApplicationA, remote.Url);
            var source = await Insert(db, new GameAppRemoteConfigEntity { ApplicationId = fixture.ApplicationA });
            var segment = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = fixture.ApplicationA, SyncStatus = OnlinePlayerSegmentSyncStatus.Synced });
            using (var client = fixture.CreateClient())
            {
                object Publish(int percent) => new { serverId = a.Area.Id, configKind = 1, configKey = source.Id.ToString(), segmentId = segment.Id, percent, reason = "normal publication" };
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
                    Assert.Equal(1, versions[2].TargetVersion); Assert.Equal(1, versions[2].Percent);
                    Assert.Equal("confirmed", versions[2].OnlineConfirmVersion);
                    using (var missingHistory = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/rollback", AuthorizationPipelineDatabase.Member,
                        new { serverId = a.Area.Id, configKind = 1, configKey = source.Id.ToString(), targetVersion = 999, reason = "missing history version" }, applicationId: fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, missingHistory.StatusCode); Assert.Equal(3, remote.Calls);
                        Assert.Equal(3, await db.Queryable<GameOnlineConfigRolloutEntity>().CountAsync());
                        var anotherArea = await Insert(db, new GameAreaEntity { ApplicationId = fixture.ApplicationA, HttpManageUrl = remote.Url, ServerStatus = GameServerStatus.Online });
                        using (var anotherServer = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/rollback", AuthorizationPipelineDatabase.Member,
                            new { serverId = anotherArea.Id, configKind = 1, configKey = source.Id.ToString(), targetVersion = 1, reason = "restore history to another owned server" },
                            applicationId: fixture.ApplicationA))
                        {
                            await Success(anotherServer);
                            var restored = await db.Queryable<GameOnlineConfigRolloutEntity>().SingleAsync(row => row.ServerId == anotherArea.Id);
                            Assert.Equal(4, restored.ConfigVersion); Assert.Equal(1, restored.TargetVersion); Assert.Equal(1, restored.Percent);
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
                                    Assert.Equal(OnlineConfigRolloutStatus.Dispatching, pending.Status); Assert.Null(pending.OnlineConfirmVersion);
                                    Assert.Equal(OnlineConfigRolloutStatus.Published, (await db.Queryable<GameOnlineConfigRolloutEntity>().InSingleAsync(versions[2].Id)).Status);
                                    remote.Unknown = false;
                                    var b = await Parents(db, fixture.ApplicationB, remote.Url);
                                    var sourceB = await Insert(db, new GameAppRemoteConfigEntity { ApplicationId = fixture.ApplicationB });
                                    var segmentB = await Insert(db, new GameOnlinePlayerSegmentEntity { ApplicationId = fixture.ApplicationB, SyncStatus = OnlinePlayerSegmentSyncStatus.Synced });
                                    using (var otherApplication = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.OperatorA,
                                        new { serverId = b.Area.Id, configKind = 1, configKey = sourceB.Id.ToString(), segmentId = segmentB.Id, percent = 50, reason = "other application normal publish" },
                                        applicationId: fixture.ApplicationB))
                                    {
                                        await Success(otherApplication); Assert.Equal(6, remote.Calls);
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
                                            Assert.Equal(OnlineConfigRolloutStatus.Published, withoutVersionRow.Status); Assert.Null(withoutVersionRow.OnlineConfirmVersion);
                                            remote.MissingConfirmation = false;
                                            using (var nextVersion = await fixture.SendAsync(client, "api/gameOnlineConfigRollout/publish", AuthorizationPipelineDatabase.Member,
                                                unconfirmedRequest, applicationId: fixture.ApplicationA))
                                            {
                                                await Success(nextVersion); Assert.Equal(8, remote.Calls);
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
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthorizedAppeal_CreateReviewAndDelete_PreservePenaltyAndReviewerFacts(bool postgres)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.Prepare(); var db = fixture.Database.Db;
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
                        Assert.Equal(AppealStatusEnum.Approved, appeal.Status); Assert.Equal(AuthorizationPipelineDatabase.Member, appeal.ReviewerId);
                        Assert.Equal(PenaltyStatusEnum.Revoked, penalty.Status); Assert.Equal(appeal.Id, penalty.SourceAppealId);
                        using (var delete = await fixture.SendAsync(client, "api/gamePenaltyAppeal/delete", AuthorizationPipelineDatabase.Member,
                            new { id = appeal.Id, rowVersion = appeal.RowVersion }, applicationId: fixture.ApplicationA))
                        {
                            await Success(delete); Assert.True((await db.Queryable<GamePenaltyAppealEntity>().ClearFilter().InSingleAsync(appeal.Id)).IsDeleted);
                            Assert.Equal(PenaltyStatusEnum.Revoked, (await db.Queryable<GamePenaltyEntity>().InSingleAsync(penalty.Id)).Status);
                        }
                    }
                }
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false, "gameRole")]
    [InlineData(true, "gameRole")]
    [InlineData(false, "gamePenaltyAppeal")]
    [InlineData(true, "gamePenaltyAppeal")]
    [InlineData(false, "gameWebShopOrder")]
    [InlineData(true, "gameWebShopOrder")]
    [InlineData(false, "gameRedeemCodeUseRecord")]
    [InlineData(true, "gameRedeemCodeUseRecord")]
    public async Task AuthorizedParentCrud_KeepsNewParentValidationAndOptimisticConcurrency(bool postgres, string group)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.Prepare(); var db = fixture.Database.Db;
            foreach (var scope in new[] { new { Application = fixture.ApplicationA, Actor = AuthorizationPipelineDatabase.Member },
                         new { Application = fixture.ApplicationB, Actor = AuthorizationPipelineDatabase.OperatorA } })
            {
            var a = await Parents(db, scope.Application, "http://127.0.0.1:1");
            var shop = await Insert(db, new GameWebShopEntity { ApplicationId = scope.Application, ItemJson = "[]" });
            var code = await Insert(db, new GameRedeemCodeEntity { ApplicationId = scope.Application, AreaId = a.Area.Id, Code = "normal-code" });
            var penalty = await Insert(db, new GamePenaltyEntity { ApplicationId = scope.Application, Status = PenaltyStatusEnum.Active });
            EntityBase entity;
            switch (group)
            {
                case "gameRole": entity = a.Role; break;
                case "gamePenaltyAppeal": entity = await Insert(db, new GamePenaltyAppealEntity { PenaltyId = penalty.Id, Reason = "before" }); break;
                case "gameWebShopOrder": entity = await Insert(db, new GameWebShopOrderEntity { AreaId = a.Area.Id, RoleId = a.Role.Id, GameShopId = shop.Id }); break;
                default: entity = await Insert(db, new GameRedeemCodeUseRecordEntity { AreaId = a.Area.Id, PlayerId = a.Role.Id, Code = code.Code }); break;
            }
            async Task<EntityBase> Read()
            {
                return group switch
                {
                    "gameRole" => await db.Queryable<GameRoleEntity>().ClearFilter().InSingleAsync(entity.Id),
                    "gamePenaltyAppeal" => await db.Queryable<GamePenaltyAppealEntity>().ClearFilter().InSingleAsync(entity.Id),
                    "gameWebShopOrder" => await db.Queryable<GameWebShopOrderEntity>().ClearFilter().InSingleAsync(entity.Id),
                    _ => await db.Queryable<GameRedeemCodeUseRecordEntity>().ClearFilter().InSingleAsync(entity.Id),
                };
            }
            using (var client = fixture.CreateClient())
            {
                var body = new Dictionary<string, object>
                {
                    ["id"] = entity.Id, ["rowVersion"] = entity.RowVersion ?? 0,
                    ["roleId"] = group == "gameRole" ? (object)entity.Id.ToString() : a.Role.Id,
                    ["areaId"] = a.Area.Id, ["userId"] = 77, ["playerId"] = a.Role.Id,
                    ["gameShopId"] = shop.Id, ["penaltyId"] = penalty.Id, ["code"] = code.Code,
                    ["reason"] = "normal edit", ["name"] = "normal edit",
                };
                using (var update = await fixture.SendAsync(client, "api/" + group + "/update", scope.Actor,
                    body, applicationId: scope.Application))
                {
                    await Success(update);
                    var updated = await Read(); Assert.NotEqual(entity.RowVersion, updated.RowVersion);
                    var beforeStale = JsonSerializer.Serialize(updated, updated.GetType());
                    body["name"] = "stale edit"; body["reason"] = "stale edit";
                    using (var stale = await fixture.SendAsync(client, "api/" + group + "/update", scope.Actor,
                        body, applicationId: scope.Application))
                    {
                        Assert.NotEqual(HttpStatusCode.OK, stale.StatusCode);
                        var afterStale = await Read(); Assert.Equal(beforeStale, JsonSerializer.Serialize(afterStale, afterStale.GetType()));
                        using (var delete = await fixture.SendAsync(client, "api/" + group + "/delete", scope.Actor,
                            new { id = entity.Id, rowVersion = updated.RowVersion }, applicationId: scope.Application))
                        {
                            await Success(delete); Assert.True((await Read()).IsDeleted);
                        }
                    }
                }
            }
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    private static async Task<AreaAndRole> Parents(ISqlSugarClient db, long application, string url)
    {
        var area = await Insert(db, new GameAreaEntity { ApplicationId = application, HttpManageUrl = url, ServerStatus = GameServerStatus.Online });
        var role = await Insert(db, new GameRoleEntity { AreaId = area.Id, UserId = 77, Name = "role", IsSandbox = null });
        await Insert(db, new GameAppPlayerProfileEntity { ApplicationId = application, UserId = 77 });
        return new AreaAndRole(area, role);
    }

    private static async Task<T> Insert<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)))
            { if (property.GetValue(entity) == null) { property.SetValue(entity, string.Empty); } }
        await db.Insertable(entity).ExecuteCommandAsync(); return entity;
    }
    private static async Task Success(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.Equal(0, JsonSerializer.Deserialize<JsonElement>(body).GetProperty("code").GetInt32());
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
            var builder = WebApplication.CreateBuilder(); builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            remote._app = builder.Build();
            remote._app.MapPost("/{**path}", async (HttpContext context) =>
            {
                await context.Request.ReadFromJsonAsync<JsonElement>(); Interlocked.Increment(ref remote.Calls);
                remote.Entered.TrySetResult(); await remote.Release.Task;
                if (remote.Unknown) { context.Abort(); return; }
                object data = context.Request.Path.Value!.Contains("online/admin", StringComparison.Ordinal)
                    ? new { Code = 0, Data = new { ConfirmVersion = remote.MissingConfirmation ? null : "confirmed" } }
                    : new { PlayerInfo = new { Level = 42, Avatar = 3, State = 1, Gender = false, AvatarFrame = 4, CurrentLevelConfigId = 5, CurrentExp = 6 } };
                await context.Response.WriteAsJsonAsync(new { code = 0, data = JsonSerializer.Serialize(data) });
            });
            await remote._app.StartAsync(); return remote;
        }
        public async ValueTask DisposeAsync() { Release.TrySetResult(); await _app.StopAsync(); await _app.DisposeAsync(); }
    }
}
