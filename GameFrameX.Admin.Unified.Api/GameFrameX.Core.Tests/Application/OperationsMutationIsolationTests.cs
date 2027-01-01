using GameFrameX.Core.Service.PlatformJwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.GmCenter.GameReport;
using GameFrameX.Application.NoticeCenter.GameMail;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Web.Api.DependencyInjection;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>运营写入口的真实 HTTP/PostgreSQL 隔离回归，每个分配路由独立验证授权边界。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OperationsMutationIsolationTests : IClassFixture<OperationsMutationIsolationTests.Host>
{
    private readonly Host _host;

    public OperationsMutationIsolationTests(Host host)
    {
        _host = host;
    }

    public static IEnumerable<object[]> Routes()
    {
        var groups = new[]
        {
            "gameCommodity:add,delete,update", "gameGoods:add,delete,update", "gameGoodsCatalogue:add,delete,update",
            "gamePlayerOrder:delete,send,update", "gamePlayerOrderFulfillment:compensate,refund,resend",
            "gameRedeemCode:add,delete,update", "gameRedeemCodeChannel:add,delete,update", "gameWebShop:add,delete,update",
            "gameAntiCheatEvent:review,submit", "gameReport:add,delete,linkPenalty,update",
            "gameOnlinePlayerSegment:add,delete,syncOnline,update", "gameAnnouncement:add,delete,dispatchOnline,update",
            "gameBannerAnnouncement:add,delete,update", "gameMail:add,delete,send,update",
            "gameMailCampaign:add,delete,dispatchOnline,publish,revoke,update", "gameMailTemplate:add,delete,update",
            "gameMailTemplateCategory:add,delete,update", "gameRewardTemplate:add,copySnapshot,delete,update",
            "gameRewardTemplateGroup:add,delete,update", "gamePenalty:add,delete,revoke,syncOnlineRuntime,update",
            "gameUser:add,addByMail,ban,delete,unseal,update", "gameRedeemCodeUseRecord:add,delete,update",
            "gameWebShopOrder:add,delete,redo,update", "onlineAssetGrantCommand:grant,revoke",
            "onlineControlledCommand:execute", "gameOnlineConfigRollout:publish,rollback", "onlineLiveOpsDispatch:dispatch",
            "onlinePenaltyLinkCommand:execute", "onlineReportCase:handle", "gamePenaltyAppeal:add,delete,review,update",
            "gamePlayer:add,delete,sync,update,updateToSandBox,updateToUnSandBox"
        };
        foreach (var group in groups)
        {
            var parts = group.Split(':');
            foreach (var action in parts[1].Split(','))
            {
                yield return new object[] { $"api/{parts[0]}/{action}" };
            }
        }
    }

    [SkippableTheory]
    [InlineData("api/sessionKey/delete")]
    [InlineData("api/appSignatureKey/delete")]
    [InlineData("api/gamePlayerOrder/add")]
    [InlineData("api/gameAntiCheatEvent/delete")]
    [InlineData("api/gamePlayerOrderFulfillment/add")]
    [InlineData("api/gamePlayerOrderFulfillment/update")]
    [InlineData("api/gamePlayerOrderFulfillment/delete")]
    [InlineData("api/gameAdvertisementReward/add")]
    [InlineData("api/gameAdvertisementReward/update")]
    [InlineData("api/gameAdvertisementReward/delete")]
    [InlineData("api/gameAppAssetPackageVersionHistory/add")]
    [InlineData("api/gameAppAssetPackageVersionHistory/update")]
    [InlineData("api/gameAppAssetPackageVersionHistory/delete")]
    public async Task UnsupportedWrites_AreNotRoutedEvenForAdministrators(string route)
    {
        _host.EnsureAvailable();
        using (var member = await _host.Post(route, ApplicationTestHost.Member, _host.A, new { }))
        using (var reader = await _host.Post(route, ApplicationTestHost.Member, _host.B, new { }))
        using (var administrator = await _host.Post(route, ApplicationTestHost.SuperAdministrator, _host.B, new { }, true))
        {
            Assert.All(new[] { member, reader, administrator }, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        }
    }

    [SkippableTheory]
    [MemberData(nameof(Routes))]
    public async Task EveryAssignedRoute_RejectsMissingMembership_ForgedTarget_AndReadOnlyMember(string route)
    {
        _host.EnsureAvailable();
        using (var outsider = await _host.Post(route, ApplicationTestHost.Outsider, _host.A, new { }))
        {
            using (var forged = await _host.Post(route, ApplicationTestHost.Member, 999999999, new { }))
            {
                using (var reader = await _host.Post(route, ApplicationTestHost.Member, _host.B, new { }))
                {
                    using (var super = await _host.Post(route, ApplicationTestHost.SuperAdministrator, _host.B, new { }, true))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
                        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
                        Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
                        Assert.Equal(HttpStatusCode.NotFound, super.StatusCode);
                        var outsideBody = await outsider.Content.ReadFromJsonAsync<JsonElement>();
                        var forgedBody = await forged.Content.ReadFromJsonAsync<JsonElement>();
                        Assert.Equal(20000001, outsideBody.GetProperty("code").GetInt32());
                        Assert.Equal(outsideBody.GetProperty("message").GetString(), forgedBody.GetProperty("message").GetString());
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task MailDraft_MixedRecipientsOrGoodsRejectWholeWrite_AndSameApplicationSucceeds()
    {
        _host.EnsureAvailable();
        var before = await _host.Db.Queryable<GameMailEntity>().CountAsync();
        var mixedRecipients = Mail(_host.AreaA, $"[\"{_host.PlayerA}\",\"{_host.PlayerB}\"]", "[]");
        using (var recipients = await _host.Post("api/gameMail/add", ApplicationTestHost.Member, _host.A, mixedRecipients))
        {
            Assert.Equal(HttpStatusCode.NotFound, recipients.StatusCode);
            using (var goods = await _host.Post("api/gameMail/add", ApplicationTestHost.Member, _host.A,
                       Mail(_host.AreaA, $"[\"{_host.PlayerA}\"]", $"[{{\"id\":{_host.GoodsA},\"count\":1}},{{\"id\":{_host.GoodsB},\"count\":1}}]")))
            {
                Assert.Equal(HttpStatusCode.NotFound, goods.StatusCode);
                Assert.Equal(before, await _host.Db.Queryable<GameMailEntity>().CountAsync());
                using (var accepted = await _host.Post("api/gameMail/add", ApplicationTestHost.Member, _host.A,
                           Mail(_host.AreaA, $"[\"{_host.PlayerA}\"]", $"[{{\"id\":{_host.GoodsA},\"count\":1}}]")))
                {
                    Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
                    var row = await _host.Db.Queryable<GameMailEntity>().OrderByDescending(u => u.Id).FirstAsync();
                    Assert.Equal(_host.A, row.ApplicationId);
                    Assert.Contains("101", row.AttachmentsJson);
                    using (var crossSend = await _host.Post("api/gameMail/send", ApplicationTestHost.OperatorA, _host.B, new { row.Id }))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, crossSend.StatusCode);
                        Assert.Equal(GameMailStatus.Draft, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(row.Id)).Status);
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task PlayerBanAndDelete_ChangeOnlyApplicationProfile_AndNeverSharedIdentity()
    {
        _host.EnsureAvailable();
        using (var ban = await _host.Post("api/gameUser/ban", ApplicationTestHost.Member, _host.A, new { id = _host.Player }))
        {
            Assert.Equal(HttpStatusCode.OK, ban.StatusCode);
            Assert.Equal((int)GameUserStatus.Banned, (await _host.Profile(_host.A)).Status);
            Assert.Equal(0, (await _host.Profile(_host.B)).Status);
            Assert.Equal(GameUserStatus.Active, (await _host.Db.Queryable<GameUserEntity>().InSingleAsync(_host.Player)).Status);
            using (var unseal = await _host.Post("api/gameUser/unseal", ApplicationTestHost.Member, _host.A, new { id = _host.Player }))
            {
                Assert.Equal(HttpStatusCode.OK, unseal.StatusCode);
                Assert.Equal(0, (await _host.Profile(_host.A)).Status);
                using (var edit = await _host.Post("api/gameUser/update", ApplicationTestHost.Member, _host.A, new { id = _host.Player, password = "must-not-write" }))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
                    using (var delete = await _host.Post("api/gameUser/delete", ApplicationTestHost.Member, _host.A, new { id = _host.Player }))
                    {
                        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
                        var deactivated = await _host.Db.Queryable<GameAppPlayerProfileEntity>().ClearFilter()
                            .SingleAsync(u => u.ApplicationId == _host.A && u.UserId == _host.Player);
                        Assert.True(deactivated.IsDeleted);
                        Assert.Equal(ApplicationTestHost.Member, deactivated.DeletedId);
                        Assert.Equal(0, deactivated.Status);
                        Assert.NotNull(await _host.Profile(_host.B));
                        Assert.True(await _host.Db.Queryable<GameUserEntity>().AnyAsync(u => u.Id == _host.Player));
                        await _host.Db.Updateable<GameAppPlayerProfileEntity>().SetColumns(u => u.IsDeleted == false)
                            .Where(u => u.Id == deactivated.Id).ExecuteCommandAsync();
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task ReportLinkAndAppeal_MixedApplicationParentsLeaveBothFactsUnchanged()
    {
        _host.EnsureAvailable();
        var report = new GameReportEntity { ApplicationId = _host.A, TargetId = _host.Player.ToString(), Status = ReportStatusEnum.Confirmed };
        var penalty = new GamePenaltyEntity { ApplicationId = _host.B, TargetId = _host.Player.ToString(), Status = PenaltyStatusEnum.Active };
        await _host.Insert(report);
        await _host.Insert(penalty);
        using (var response = await _host.Post("api/gameReport/linkPenalty", ApplicationTestHost.Member, _host.A,
                   new { id = report.Id, penaltyId = penalty.Id }))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Null((await _host.Db.Queryable<GameReportEntity>().InSingleAsync(report.Id)).ResultPenaltyId);
            var appeal = new GamePenaltyAppealEntity { PenaltyId = penalty.Id, Status = AppealStatusEnum.Pending };
            await _host.Insert(appeal);
            using (var review = await _host.Post("api/gamePenaltyAppeal/review", ApplicationTestHost.Member, _host.A,
                       new { id = appeal.Id, approve = true, remark = "cross application" }))
            {
                Assert.Equal(HttpStatusCode.NotFound, review.StatusCode);
                Assert.Equal(AppealStatusEnum.Pending, (await _host.Db.Queryable<GamePenaltyAppealEntity>().InSingleAsync(appeal.Id)).Status);
                Assert.Equal(PenaltyStatusEnum.Active, (await _host.Db.Queryable<GamePenaltyEntity>().InSingleAsync(penalty.Id)).Status);
            }
        }
    }

    [SkippableFact]
    public async Task SameApplicationCrud_ExplicitOwnership_AndCrossApplicationCategoryRejected()
    {
        _host.EnsureAvailable();
        using (var add = await _host.Post("api/gameMailTemplateCategory/add", ApplicationTestHost.Member, _host.A,
                   new { name = "ops-category", isEnabled = true, applicationId = _host.B }))
        {
            Assert.Equal(HttpStatusCode.OK, add.StatusCode);
            var row = await _host.Db.Queryable<GameMailTemplateCategoryEntity>().FirstAsync(u => u.Name == "ops-category");
            Assert.Equal(_host.A, row.ApplicationId);
            using (var edit = await _host.Post("api/gameMailTemplateCategory/update", ApplicationTestHost.Member, _host.A,
                       new { id = row.Id, rowVersion = row.RowVersion, name = "ops-category-updated", isEnabled = true }))
            {
                Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
                using (var cross = await _host.Post("api/gameMailTemplate/add", ApplicationTestHost.OperatorA, _host.B,
                           new { name = "cross-template", categoryId = row.Id, titleTemplate = "title", bodyTemplate = "body", defaultAttachmentsJson = "[]", isEnabled = true }))
                {
                    Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
                    Assert.False(await _host.Db.Queryable<GameMailTemplateEntity>().AnyAsync(u => u.Name == "cross-template"));
                    using (var delete = await _host.Post("api/gameMailTemplateCategory/delete", ApplicationTestHost.Member, _host.A, new { row.Id }))
                    {
                        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
                        Assert.True((await _host.Db.Queryable<GameMailTemplateCategoryEntity>().InSingleAsync(row.Id)).IsDeleted);
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task DelayedMail_AuthorizationRevokedAfterEnqueue_DoesNotSendOrChangeDraft()
    {
        _host.EnsureAvailable();
        await _host.PrepareDelayedActor();
        var mail = new GameMailEntity
        {
            ApplicationId = _host.A, AreaId = _host.AreaA, Title = "delayed-mail",
            Status = GameMailStatus.Draft, IsAllPost = true, AttachmentsJson = "[]", PlayerIdListJson = "[]"
        };
        await _host.Insert(mail);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = Task.Run(async () =>
        {
            using (var execution = new ApplicationExecutionContext(_host.A, ApplicationTestHost.OperatorB, mail.Id).Enter())
            {
                await ApplicationMutationGuard.RequireAsync(_host.Db, "api/gameMail/send", _host.A, ApplicationTestHost.OperatorB);
                ready.SetResult();
                await gate.Task;
                await _host.RunMailJob();
            }
        });
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await _host.Db.Deleteable<ApplicationMemberEntity>().Where(u => u.ApplicationId == _host.A && u.UserId == ApplicationTestHost.OperatorB).ExecuteCommandAsync();
        gate.SetResult();
        var failure = await Assert.ThrowsAsync<Exceptions.BusinessException>(() => job);
        Assert.Equal(20000001, failure.Code);
        Assert.Equal(GameMailStatus.Draft, (await _host.Db.Queryable<GameMailEntity>().InSingleAsync(mail.Id)).Status);
    }

    [SkippableFact]
    public async Task SameAccount_HasRealReadPermissionInB_AndWritePermissionOnlyInA()
    {
        _host.EnsureAvailable();
        using (var page = await _host.Post("api/gamePlayerOrder/page", ApplicationTestHost.Member, _host.B, new { page = 1, pageSize = 1 }))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            using (var write = await _host.Post("api/gameMailTemplateCategory/add", ApplicationTestHost.Member, _host.A,
                       new { name = "a-writer", isEnabled = true }))
            {
                Assert.Equal(HttpStatusCode.OK, write.StatusCode);
                using (var forbidden = await _host.Post("api/gameMailTemplateCategory/add", ApplicationTestHost.Member, _host.B,
                           new { name = "b-reader-must-not-write", isEnabled = true }))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                    Assert.False(await _host.Db.Queryable<GameMailTemplateCategoryEntity>().AnyAsync(u => u.Name == "b-reader-must-not-write"));
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("api/gamePlayerOrder/send")]
    [InlineData("api/gamePlayerOrderFulfillment/refund")]
    [InlineData("api/gamePlayerOrderFulfillment/compensate")]
    [InlineData("api/gamePlayerOrderFulfillment/resend")]
    public async Task Fulfillment_CrossApplicationOrderAssociationDoesNotWriteLedger(string route)
    {
        _host.EnsureAvailable();
        var order = new GamePlayerOrderEntity
        {
            ApplicationId = _host.A, AreaId = _host.AreaB,
            PlayerId = _host.PlayerB.ToString(), Status = GamePlayerOrderStatusEnum.NotShipped, Content = "{}",
            AppleTransactionId = Guid.NewGuid().ToString("N"), ProviderTransactionId = Guid.NewGuid().ToString("N")
        };
        await OrderPackageFixture.BindAsync(_host.Db, order);
        await _host.Insert(order);
        var before = await _host.Db.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync();
        using (var result = await _host.Post(route, ApplicationTestHost.Member, _host.A, new { id = order.Id, reason = "cross order" }))
        {
            Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
            Assert.Equal(before, await _host.Db.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
            Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await _host.Db.Queryable<GamePlayerOrderEntity>().InSingleAsync(order.Id)).Status);
        }
    }

    [SkippableTheory]
    [InlineData("api/onlineAssetGrantCommand/grant")]
    [InlineData("api/onlineAssetGrantCommand/revoke")]
    [InlineData("api/onlineControlledCommand/execute")]
    [InlineData("api/onlineReportCase/handle")]
    public async Task OnlineMutation_CrossApplicationServerIsRejectedBeforeDispatch(string route)
    {
        _host.EnsureAvailable();
        var before = await _host.Db.Queryable<GamePenaltyEntity>().CountAsync();
        using (var response = await _host.Post(route, ApplicationTestHost.Member, _host.A,
                   new { serverId = _host.AreaB, reason = "cross server", playerId = _host.Player.ToString() }))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(before, await _host.Db.Queryable<GamePenaltyEntity>().CountAsync());
        }
    }

    [SkippableFact]
    public async Task CampaignMixedServerBatch_AndSegmentCrossServer_KeepDraftAndSyncState()
    {
        _host.EnsureAvailable();
        var campaign = new GameMailCampaignEntity
        {
            ApplicationId = _host.A, AreaId = _host.AreaA,
            ServerIdsJson = $"[{_host.AreaA},{_host.AreaB}]", AttachmentsJson = "[]", ChannelIdsJson = "[]"
        };
        await _host.Insert(campaign);
        using (var publish = await _host.Post("api/gameMailCampaign/publish", ApplicationTestHost.Member, _host.A, new { id = campaign.Id }))
        {
            Assert.Equal(HttpStatusCode.NotFound, publish.StatusCode);
            var stored = await _host.Db.Queryable<GameMailCampaignEntity>().InSingleAsync(campaign.Id);
            Assert.Equal(campaign.PublishStatus, stored.PublishStatus);
            Assert.Equal(0, stored.ServerCampaignId);
            var segment = new GameFrameX.Entity.Business.Game.Online.GameOnlinePlayerSegmentEntity { ApplicationId = _host.A, Name = "cross-segment" };
            await _host.Insert(segment);
            using (var sync = await _host.Post("api/gameOnlinePlayerSegment/syncOnline", ApplicationTestHost.Member, _host.A,
                       new { id = segment.Id, serverId = _host.AreaB, reason = "cross-server" }))
            {
                Assert.Equal(HttpStatusCode.NotFound, sync.StatusCode);
                var after = await _host.Db.Queryable<GameFrameX.Entity.Business.Game.Online.GameOnlinePlayerSegmentEntity>().InSingleAsync(segment.Id);
                Assert.Equal(segment.SyncStatus, after.SyncStatus);
                Assert.Equal(0, after.LastSyncTime);
            }
        }
    }

    [SkippableTheory]
    [InlineData("gamePlayer", false)]
    [InlineData("gamePlayer", true)]
    [InlineData("gameWebShopOrder", false)]
    [InlineData("gameWebShopOrder", true)]
    [InlineData("gameRedeemCodeUseRecord", false)]
    [InlineData("gameRedeemCodeUseRecord", true)]
    [InlineData("gamePenaltyAppeal", false)]
    [InlineData("gamePenaltyAppeal", true)]
    public async Task ParentScopedUpdateAndDelete_UsePersistedParent_AndDoNotReparentForeignRows(string group, bool foreign)
    {
        _host.EnsureAvailable();
        var applicationId = foreign ? _host.B : _host.A;
        var areaId = foreign ? _host.AreaB : _host.AreaA;
        var playerId = foreign ? _host.PlayerB : _host.PlayerA;
        var penalty = new GamePenaltyEntity { ApplicationId = applicationId, AreaId = areaId, TargetId = _host.Player.ToString() };
        var ownPenalty = new GamePenaltyEntity { ApplicationId = _host.A, AreaId = _host.AreaA, TargetId = _host.Player.ToString() };
        await _host.Insert(penalty);
        await _host.Insert(ownPenalty);
        var shop = new GameWebShopEntity { ApplicationId = _host.A, Name = "scoped-shop", ItemJson = "[]" };
        await _host.Insert(shop);
        var redeem = new GameRedeemCodeEntity { ApplicationId = _host.A, AreaId = _host.AreaA, Code = Guid.NewGuid().ToString("N"), Contents = "[]" };
        await _host.Insert(redeem);
        EntityBase entity;
        Func<Task<EntityBase>> read;
        switch (group)
        {
            case "gamePlayer":
                var player = new GamePlayerEntity { AreaId = areaId, UserId = _host.Player, Name = "parent-player" };
                await _host.Insert(player);
                entity = player;
                read = async () => await _host.Db.Queryable<GamePlayerEntity>().InSingleAsync(player.Id);
                break;
            case "gameWebShopOrder":
                var order = new GameWebShopOrderEntity { AreaId = areaId, PlayerId = playerId, GameShopId = shop.Id };
                await _host.Insert(order);
                entity = order;
                read = async () => await _host.Db.Queryable<GameWebShopOrderEntity>().InSingleAsync(order.Id);
                break;
            case "gameRedeemCodeUseRecord":
                var record = new GameRedeemCodeUseRecordEntity { AreaId = areaId, PlayerId = playerId, Code = redeem.Code };
                await _host.Insert(record);
                entity = record;
                read = async () => await _host.Db.Queryable<GameRedeemCodeUseRecordEntity>().InSingleAsync(record.Id);
                break;
            default:
                var appeal = new GamePenaltyAppealEntity { PenaltyId = penalty.Id, Reason = "parent-appeal" };
                await _host.Insert(appeal);
                entity = appeal;
                read = async () => await _host.Db.Queryable<GamePenaltyAppealEntity>().InSingleAsync(appeal.Id);
                break;
        }

        var body = new Dictionary<string, object>
        {
            ["id"] = entity.Id, ["rowVersion"] = entity.RowVersion ?? 0, ["areaId"] = _host.AreaA,
            ["playerId"] = group == "gamePlayer" ? (object)entity.Id.ToString() : _host.PlayerA,
            ["userId"] = _host.Player, ["gameShopId"] = shop.Id,
            ["penaltyId"] = ownPenalty.Id, ["code"] = redeem.Code, ["reason"] = "updated", ["name"] = "updated-parent"
        };
        using (var update = await _host.Post($"api/{group}/update", ApplicationTestHost.Member, _host.A, body))
        {
            Assert.Equal(foreign ? HttpStatusCode.NotFound : HttpStatusCode.OK, update.StatusCode);
            var after = await read();
            if (foreign)
            {
                Assert.Equal(entity.RowVersion, after.RowVersion);
            }

            using (var delete = await _host.Post($"api/{group}/delete", ApplicationTestHost.Member, _host.A,
                       new { id = entity.Id, rowVersion = after.RowVersion }))
            {
                Assert.Equal(foreign ? HttpStatusCode.NotFound : HttpStatusCode.OK, delete.StatusCode);
                Assert.Equal(!foreign, (await read()).IsDeleted);
            }
        }
    }

    private static object Mail(long area, string players, string attachments)
    {
        return new
        {
            areaId = area.ToString(), title = "ops-mail", subTitle = "subject", body = "body", playerIdListJson = players,
            attachmentsJson = attachments, isAllPost = false, mailType = 0, expirationTime = 1999999999
        };
    }

    /// <summary>仅使用显式授权的测试实例，新建 c411_ops_* 库；真实 MVC 路由与授权管线。</summary>
    public sealed class Host : IAsyncLifetime
    {
        private ApplicationTestHost _identity = null!;
        private WebApplication _app = null!;
        private string _maintenance = string.Empty;
        private string _database = string.Empty;
        private string _unavailable = string.Empty;
        public ISqlSugarClient Db => _identity.Db;
        public long A { get; private set; }
        public long B { get; private set; }
        public long AreaA { get; private set; }
        public long AreaB { get; private set; }
        public long PlayerA { get; private set; }
        public long PlayerB { get; private set; }
        public long GoodsA { get; private set; }
        public long GoodsB { get; private set; }
        public long Player { get; private set; }

        public void EnsureAvailable()
        {
            Skip.If(_unavailable.Length > 0, _unavailable);
        }

        public async Task InitializeAsync()
        {
            _maintenance = Environment.GetEnvironmentVariable(PostgresTestDatabase.ConnectionStringEnvironmentVariable) ?? string.Empty;
            if (_maintenance.Length == 0)
            {
                _unavailable = "Requires explicitly authorized PostgreSQL test instance";
                return;
            }

            _database = "c411_ops_" + Guid.NewGuid().ToString("N");
            await ExecuteMaintenance($"CREATE DATABASE \"{_database}\"");
            var connection = new NpgsqlConnectionStringBuilder(_maintenance) { Database = _database };
            var config = new DbConnectionConfig
            {
                ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = connection.ConnectionString,
                DbSettings = new DbSettings { EnableInitDb = true, EnableDiffLog = false },
                TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false },
                SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false },
                AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit }
            };
            _identity = new ApplicationTestHost(config);
            var entities = typeof(GameMailEntity).Assembly.GetTypes().Where(type => type.GetCustomAttributes(typeof(SugarTable), false).Length > 0).ToArray();
            Db.CodeFirst.InitTables(entities);
            await _identity.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "ops-root");
            await _identity.SeedBusinessUserAsync(ApplicationTestHost.Member, "ops-member");
            await _identity.SeedBusinessUserAsync(ApplicationTestHost.OperatorA, "ops-operator");
            await _identity.SeedBusinessUserAsync(ApplicationTestHost.Outsider, "ops-outsider");
            A = await _identity.SeedApplicationAsync("OPS_A");
            B = await _identity.SeedApplicationAsync("OPS_B");
            var administrator = await _identity.AdministratorTemplateIdAsync();
            await _identity.GrantFromSuperAdministratorAsync(A, ApplicationTestHost.Member, administrator);
            await _identity.GrantFromSuperAdministratorAsync(B, ApplicationTestHost.OperatorA, administrator);
            var reader = new RoleEntity { Name = "OPS_READER", Code = "OPS_READER", Usage = RoleUsageEnum.ApplicationTemplate, IsEnabled = true };
            await Insert(reader);
            var pageButton = await Db.Queryable<GlobalMenuEntity>().FirstAsync(u => u.Key == "gamePlayerOrder:page");
            Assert.NotNull(pageButton);
            await Insert(new RoleMenuEntity { RoleId = reader.Id, MenuId = pageButton.Id });
            await _identity.GrantFromSuperAdministratorAsync(B, ApplicationTestHost.Member, reader.Id);
            // 创建应用的超管只对自己创建的应用有权限；移除 B 显式授权，证明超管不绕过成员边界。
            await Db.Deleteable<ApplicationMemberEntity>().Where(u => u.ApplicationId == B && u.UserId == ApplicationTestHost.SuperAdministrator).ExecuteCommandAsync();
            var areaA = new GameAreaEntity { ApplicationId = A, Name = "ops-area-a" };
            var areaB = new GameAreaEntity { ApplicationId = B, Name = "ops-area-b" };
            await Insert(areaA);
            await Insert(areaB);
            AreaA = areaA.Id;
            AreaB = areaB.Id;
            var player = new GameUserEntity { Name = "ops-player", UserName = "ops-player", Status = GameUserStatus.Active };
            await Insert(player);
            Player = player.Id;
            await Insert(new GameAppPlayerProfileEntity { ApplicationId = A, UserId = Player });
            await Insert(new GameAppPlayerProfileEntity { ApplicationId = B, UserId = Player });
            var playerA = new GamePlayerEntity { AreaId = AreaA, UserId = Player, Name = "ops-player-a" };
            var playerB = new GamePlayerEntity { AreaId = AreaB, UserId = Player, Name = "ops-player-b" };
            await Insert(playerA);
            await Insert(playerB);
            PlayerA = playerA.Id;
            PlayerB = playerB.Id;
            var goodsA = new GameGoodsEntity { ApplicationId = A, Name = "ops-good-a", ConfigId = 101 };
            var goodsB = new GameGoodsEntity { ApplicationId = B, Name = "ops-good-b", ConfigId = 102 };
            await Insert(goodsA);
            await Insert(goodsB);
            GoodsA = goodsA.Id;
            GoodsB = goodsB.Id;

            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole().SetMinimumLevel(LogLevel.Error);
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton<GameFrameX.Core.Extension.Cache.ICache>(new MemoryCacheService());
            builder.Services.AddSingleton<ISqlSugarClient>(Db);
            builder.Services.AddScoped(typeof(SqlSugarRepository<>));
            builder.Services.AddProjectDependencyInjection();
            builder.Services.AddHttpClient();
            builder.Services.AddHttpClient<GameFrameX.Application.ServerCenter.Mail.IMailCampaignServerClient, GameFrameX.Application.ServerCenter.Mail.MailCampaignServerClient>();
            builder.Services.AddScoped<GameFrameX.Application.ServerCenter.Online.IOnlineServerEndpointResolver, GameFrameX.Application.ServerCenter.Online.OnlineServerEndpointResolver>();
            builder.Services.AddHttpClient<GameFrameX.Application.ServerCenter.Online.IOnlineServerClient, GameFrameX.Application.ServerCenter.Online.OnlineServerClient>();
            builder.Services.AddScoped<GameFrameX.Application.GmCenter.LiveOps.Dispatch.IOnlineLiveOpsDispatchService, GameFrameX.Application.GmCenter.LiveOps.Dispatch.OnlineLiveOpsDispatchService>();
            var mvc = builder.Services.AddAdminControllers();
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(ApplicationService).Assembly));
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(GameMailService).Assembly));
            mvc.AddMvcOptions(options =>
            {
                options.Filters.Add(new AuthorizeFilter());
            });
            builder.Services.AddPlatformJwt();
            builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
            builder.Services.PostConfigure<AuthorizationOptions>(options => options.DefaultPolicy =
                new AuthorizationPolicyBuilder(options.DefaultPolicy).AddAuthenticationSchemes(TestAuthenticationHandler.SchemeName).Build());
            _app = builder.Build();
            _app.UseRouting();
            _app.UseAuthentication();
            _app.UseAuthorization();
            _app.MapControllers();
            await _app.StartAsync();
            await ActivatorUtilities.CreateInstance<PlatformJwtStartupValidator>(_app.Services).StartAsync(CancellationToken.None);
            await ActivatorUtilities.CreateInstance<ApiEndpointCatalogSync>(_app.Services).StartAsync(CancellationToken.None);
        }

        public async Task<HttpResponseMessage> Post(string route, long userId, long app, object body, bool super = false)
        {
            var client = new HttpClient { BaseAddress = new Uri(_app.Urls.Single()) };
            using (var request = new HttpRequestMessage(HttpMethod.Post, route))
            {
                request.Headers.Add(TestAuthenticationHandler.UserHeader, userId.ToString());
                request.Headers.Add(ApplicationAuthorizationService.ApplicationIdHeaderName, app.ToString());
                if (super)
                {
                    request.Headers.Add(TestAuthenticationHandler.SuperAdministratorHeader, "1");
                }

                request.Content = JsonContent.Create(body);
                var response = await client.SendAsync(request);
                client.Dispose();
                return response;
            }
        }

        public Task<GameAppPlayerProfileEntity> Profile(long applicationId)
        {
            return Db.Queryable<GameAppPlayerProfileEntity>()
                .FirstAsync(u => u.ApplicationId == applicationId && u.UserId == Player);
        }

        public async Task Insert<T>(T entity) where T : class, new()
        {
            foreach (var property in typeof(T).GetProperties().Where(u => u.CanWrite && u.PropertyType == typeof(string) && !OrderPackageFixture.IsNullableString(u)))
            {
                if (property.GetValue(entity) == null)
                {
                    property.SetValue(entity, string.Empty);
                }
            }

            await Db.Insertable(entity).ExecuteCommandAsync();
        }

        private async Task ExecuteMaintenance(string command)
        {
            await using (var connection = new NpgsqlConnection(_maintenance))
            {
                await connection.OpenAsync();
                await using (var query = new NpgsqlCommand(command, connection))
                {
                    await query.ExecuteNonQueryAsync();
                }
            }
        }

        public async Task PrepareDelayedActor()
        {
            await _identity.SeedBusinessUserAsync(ApplicationTestHost.OperatorB, "ops-delayed");
            await _identity.GrantFromSuperAdministratorAsync(A, ApplicationTestHost.OperatorB, await _identity.AdministratorTemplateIdAsync());
        }

        public async Task RunMailJob()
        {
            using (var scope = _app.Services.CreateScope())
            {
                var job = ActivatorUtilities.CreateInstance<GameMailDeliveryJob>(scope.ServiceProvider);
                await job.ExecuteAsync(CancellationToken.None);
            }
        }

        public async Task DisposeAsync()
        {
            if (_app != null)
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }

            _identity?.Dispose();
            NpgsqlConnection.ClearAllPools();
            if (_database.Length > 0)
            {
                await ExecuteMaintenance($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
            }
        }
    }
}