using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.Dashboard.GameHome.Dto;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Application.ServerCenter.Mail;
using GameFrameX.Application.ServerCenter.GameAreaMerge;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.ServerCenter.Online;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Application.Dashboard.GameHome;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Application;

/// <summary>隔离 PostgreSQL 上的正式读取管线：正常结果、跨应用分页和独立动作权限。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OperationsReadIsolationTests : IClassFixture<OperationsReadIsolationTests.Fixture>
{
    private sealed record SamplePair(long Own, long Foreign, string Marker);

    private readonly Fixture _host;

    public OperationsReadIsolationTests(Fixture host)
    {
        _host = host;
    }

    [SkippableFact]
    public async Task OrderSummary_AndHome_IncludeBothOwnServers_ExcludeForeignAndUnknown()
    {
        _host.EnsureAvailable();
        var db = _host.Database.Db;
        var a = _host.ApplicationA;
        var b = _host.ApplicationB;
        var existingAreas = await db.Queryable<GameAreaEntity>().CountAsync(area => area.ApplicationId == a && area.IsDeleted == false);
        var one = await Insert(new GameAreaEntity { ApplicationId = a, Name = "read-area-one", IsEnabled = true });
        var two = await Insert(new GameAreaEntity { ApplicationId = a, Name = "read-area-two", IsEnabled = true });
        var foreign = await Insert(new GameAreaEntity { ApplicationId = b, Name = "read-area-foreign", IsEnabled = true });
        var ownOrder = await Insert(new GamePlayerOrderEntity { ApplicationId = a, AreaId = one.Id, Amount = 11, Status = GamePlayerOrderStatusEnum.NotShipped });
        await Insert(new GamePlayerOrderEntity { ApplicationId = a, AreaId = two.Id, Amount = 23, Status = GamePlayerOrderStatusEnum.NotShipped });
        await Insert(new GamePlayerOrderEntity { ApplicationId = a, AreaId = one.Id, Amount = 5, Status = GamePlayerOrderStatusEnum.Unpaid });
        await Insert(new GamePlayerOrderEntity { ApplicationId = b, AreaId = foreign.Id, Amount = 900, Status = GamePlayerOrderStatusEnum.NotShipped });
        var brokenOrder = await Insert(new GamePlayerOrderEntity { ApplicationId = a, AreaId = foreign.Id, Amount = 800, Status = GamePlayerOrderStatusEnum.NotShipped });
        using (var client = _host.CreateClient())
        {
            using (var ownDetail = await _host.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrder/detail?id={ownOrder.Id}", OperatorA, applicationId: a))
            {
                Assert.Equal(HttpStatusCode.OK, ownDetail.StatusCode);
                using (var brokenDetail = await _host.SendAsync(client, HttpMethod.Get, $"api/gamePlayerOrder/detail?id={brokenOrder.Id}", OperatorA, applicationId: a))
                {
                    Assert.Equal(HttpStatusCode.NotFound, brokenDetail.StatusCode);
                    var summary = await Read(client, "gamePlayerOrder/summary", new { });
                    Assert.Equal(39, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.TotalAmount)).GetInt64());
                    Assert.Equal(3, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.TotalCount)).GetInt32());
                    Assert.Equal(34, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.PaidAmount)).GetInt64());
                    Assert.Equal(39, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.PayChannelBreakdown)).EnumerateArray().Sum(row => row.GetProperty(nameof(GamePlayerOrderChannelBreakdownResponse.Amount)).GetInt64()));
                    Assert.Equal(39, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.PackageBreakdown)).EnumerateArray().Sum(row => row.GetProperty(nameof(GamePlayerOrderPackageBreakdownResponse.Amount)).GetInt64()));
                    Assert.All(summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.PackageBreakdown)).EnumerateArray(), row => Assert.True(long.Parse(row.GetProperty(nameof(GamePlayerOrderPackageBreakdownResponse.SourcePackageId)).ToString()) > 0));
                    var orderPage = await Read(client, "gamePlayerOrder/page", new { page = 1, pageSize = 10 });
                    Assert.Equal(3, orderPage.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                    Assert.Equal(39, orderPage.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Sum(row => row.GetProperty(nameof(GamePlayerOrderDetailResponse.Amount)).GetInt64()));
                    Assert.Equal(39, summary.GetProperty(nameof(GamePlayerOrderSummaryResponse.StatusBreakdown)).EnumerateArray().Sum(row => row.GetProperty(nameof(GamePlayerOrderStatusBreakdownResponse.Amount)).GetInt64()));
                    var filtered = await Read(client, "gamePlayerOrder/summary", new { areaId = two.Id });
                    Assert.Equal(23, filtered.GetProperty(nameof(GamePlayerOrderSummaryResponse.TotalAmount)).GetInt64());
                    var hidden = await Read(client, "gamePlayerOrder/summary", new { areaId = foreign.Id });
                    Assert.Equal(0, hidden.GetProperty(nameof(GamePlayerOrderSummaryResponse.TotalCount)).GetInt32());
                    var home = await Read(client, "gameHome/overview", new { });
                    Assert.Equal(2, home.GetProperty(nameof(GameHomeOverviewResponse.PendingShipmentCount)).GetInt32());
                    Assert.Equal(existingAreas + 2, home.GetProperty(nameof(GameHomeOverviewResponse.AreaTotalCount)).GetInt32());
                }
            }
        }
    }

    [SkippableFact]
    public async Task MailAndDashboardPermissions_DoNotRevealCommercialCards_OrOtherReadActions()
    {
        _host.EnsureAvailable();
        var db = _host.Database;
        var role = await db.SeedRoleAsync("read-mail-home", RoleUsageEnum.ApplicationTemplate, false);
        await db.SeedMembershipAsync(_host.ApplicationA, Member, role);
        await Grant(role, "api/gameHome/overview");
        await Grant(role, "api/gameMail/page");
        using (var client = _host.CreateClient())
        {
            var home = await Read(client, "gameHome/overview", new { }, Member);
            Assert.Equal(0, home.GetProperty(nameof(GameHomeOverviewResponse.TodayOrderCount)).GetInt32());
            Assert.Equal(0, home.GetProperty(nameof(GameHomeOverviewResponse.PendingShipmentCount)).GetInt32());
            Assert.Equal(0, home.GetProperty(nameof(GameHomeOverviewResponse.RefundingCount)).GetInt32());
            using (var denied = await _host.SendAsync(client, "api/gamePlayerOrder/summary", Member, new { }, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                using (var otherAction = await _host.SendAsync(client, "api/gameHome/onlineTrend", Member, new { }, applicationId: _host.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, otherAction.StatusCode);
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("gameGoods")]
    [InlineData("gameGoodsCatalogue")]
    [InlineData("gameRedeemCodeChannel")]
    [InlineData("gameWebShop")]
    [InlineData("gameMailTemplate")]
    [InlineData("gameMailTemplateCategory")]
    [InlineData("gameRewardTemplate")]
    [InlineData("gameRewardTemplateGroup")]
    public async Task Selectors_FilterBeforeLimit_AndDetailsHideForeignRows(string service)
    {
        _host.EnsureAvailable();
        var ids = service switch
        {
            "gameGoods" => await Pair<GameGoodsEntity>(),
            "gameGoodsCatalogue" => await Pair<GameGoodsCatalogueEntity>(),
            "gameRedeemCodeChannel" => await Pair<GameRedeemCodeChannelEntity>(),
            "gameWebShop" => await Pair<GameWebShopEntity>(),
            "gameMailTemplate" => await Pair<GameMailTemplateEntity>(),
            "gameMailTemplateCategory" => await Pair<GameMailTemplateCategoryEntity>(),
            "gameRewardTemplate" => await Pair<GameRewardTemplateEntity>(),
            _ => await Pair<GameRewardTemplateGroupEntity>()
        };
        using (var client = _host.CreateClient())
        {
            foreach (var action in new[] { "select", "selectString" })
            {
                var items = await Read(client, $"{service}/{action}", new { searchKey = ids.Marker, pageSize = 1 });
                var item = Assert.Single(items.EnumerateArray());
                Assert.Equal(ids.Own.ToString(), item.GetProperty(nameof(EntityBase.Id)).ToString());
            }

            var page = await Read(client, $"{service}/page", new { searchKey = ids.Marker, name = ids.Marker, page = 1, pageSize = 1 });
            Assert.Equal(1, page.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Equal(ids.Own.ToString(), Assert.Single(page.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray()).GetProperty(nameof(EntityBase.Id)).ToString());
            using (var own = await _host.SendAsync(client, HttpMethod.Get, $"api/{service}/detail?id={ids.Own}", OperatorA, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.OK, own.StatusCode);
                using (var foreign = await _host.SendAsync(client, HttpMethod.Get, $"api/{service}/detail?id={ids.Foreign}", OperatorA, applicationId: _host.ApplicationA))
                {
                    using (var absent = await _host.SendAsync(client, HttpMethod.Get, $"api/{service}/detail?id=999999999999", OperatorA, applicationId: _host.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
                        Assert.Equal(foreign.StatusCode, absent.StatusCode);
                        var foreignBody = await foreign.Content.ReadFromJsonAsync<JsonElement>();
                        var absentBody = await absent.Content.ReadFromJsonAsync<JsonElement>();
                        Assert.Equal(foreignBody.GetProperty("code").GetRawText(), absentBody.GetProperty("code").GetRawText());
                        Assert.Equal(foreignBody.GetProperty("message").GetString(), absentBody.GetProperty("message").GetString());
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task ActiveProfiles_DrivePageStatusSelectorsAndHome_WithoutPlayerResurrection()
    {
        _host.EnsureAvailable();
        var user = await Insert(new GameUserEntity { Name = "profile-read", UserName = "profile-read", Status = GameUserStatus.Active });
        var profile = await Insert(new GameAppPlayerProfileEntity { ApplicationId = _host.ApplicationA, UserId = user.Id, Status = (int)GameUserStatus.Banned });
        await Insert(new GameAppPlayerProfileEntity { ApplicationId = _host.ApplicationB, UserId = user.Id });
        var area = await Insert(new GameAreaEntity { ApplicationId = _host.ApplicationA, Name = "profile-area" });
        await Insert(new GamePlayerEntity { AreaId = area.Id, UserId = user.Id, Name = "retained-player" });
        using (var client = _host.CreateClient())
        {
            var page = await Read(client, "gameUser/page", new { id = user.Id, status = (int)GameUserStatus.Banned, page = 1, pageSize = 10 });
            var row = Assert.Single(page.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray());
            Assert.Equal((int)GameUserStatus.Banned, row.GetProperty(nameof(GameUserResponse.Status)).GetInt32());
            await _host.Database.Db.Updateable<GameAppPlayerProfileEntity>().SetColumns(p => p.IsDeleted == true).Where(p => p.Id == profile.Id).ExecuteCommandAsync();
            var hidden = await Read(client, "gameUser/page", new { id = user.Id, page = 1, pageSize = 10 });
            Assert.Empty(hidden.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray());
            var choices = await Read(client, "gameUser/select", new { searchKey = "profile-read" });
            Assert.Empty(choices.EnumerateArray());
            using (var missing = await _host.SendAsync(client, HttpMethod.Get, $"api/gameUser/detail?id={user.Id}", OperatorA, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                using (var visible = await _host.SendAsync(client, HttpMethod.Get, $"api/gameUser/detail?id={user.Id}", OperatorA, applicationId: _host.ApplicationB))
                {
                    Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
                }
            }
        }
    }

    [SkippableFact]
    public async Task Export_RequiresIndependentReadAndExport_AndRechecksRevocation()
    {
        _host.EnsureAvailable();
        var own = await Insert(new GamePlayerOrderFulfillmentEntity { ApplicationId = _host.ApplicationA, IdempotencyKey = Guid.NewGuid().ToString("N") });
        var foreign = await Insert(new GamePlayerOrderFulfillmentEntity { ApplicationId = _host.ApplicationB, IdempotencyKey = Guid.NewGuid().ToString("N") });
        var role = await _host.Database.SeedRoleAsync("read-export", RoleUsageEnum.ApplicationTemplate, false);
        await _host.Database.SeedMembershipAsync(_host.ApplicationA, Member, role);
        await Grant(role, "api/gamePlayerOrderFulfillment/page");
        using (var client = _host.CreateClient())
        {
            using (var denied = await _host.SendAsync(client, "api/gamePlayerOrderFulfillment/export", Member, new { }, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                await Grant(role, "api/gamePlayerOrderFulfillment/export");
                var request = new { Columns = new[] { new { Field = "idempotencyKey", Header = "Key" } } };
                using (var exported = await _host.SendAsync(client, "api/gamePlayerOrderFulfillment/export", Member, request, applicationId: _host.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
                    using (var stream = new MemoryStream(await exported.Content.ReadAsByteArrayAsync()))
                    {
                        var keys = MiniExcelLibs.MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>().Select(row => row["Key"].ToString()).ToList();
                        Assert.Contains(own.IdempotencyKey, keys);
                        Assert.DoesNotContain(foreign.IdempotencyKey, keys);
                    }
                }

                await _host.Database.Db.Deleteable<ApplicationMemberEntity>().Where(m => m.ApplicationId == _host.ApplicationA && m.UserId == Member && m.RoleId == role).ExecuteCommandAsync();
                using (var revoked = await _host.SendAsync(client, "api/gamePlayerOrderFulfillment/export", Member, new { }, applicationId: _host.ApplicationA))
                {
                    Assert.NotEqual(HttpStatusCode.OK, revoked.StatusCode);
                }
            }
        }
    }

    [SkippableFact]
    public async Task UnifiedAudit_ExcludesGlobalUnknownForeignAndUnauthorizedSources_BeforePaging()
    {
        _host.EnsureAvailable();
        var role = await _host.Database.SeedRoleAsync("read-audit-mail", RoleUsageEnum.ApplicationTemplate, false);
        await _host.Database.SeedMembershipAsync(_host.ApplicationA, Member, role);
        await Grant(role, "api/onlineAuditSearch/page");
        await Grant(role, "api/gameMail/page");
        var marker = Guid.NewGuid().ToString("N");
        await Insert(new Entity.Log.LogOperationEntity { ApplicationId = _host.ApplicationA, EventScope = "Application", SourceModule = "gameMail", Account = marker, LogDateTime = 100, Message = "visible-mail" });
        await Insert(new Entity.Log.LogOperationEntity { ApplicationId = _host.ApplicationA, EventScope = "Application", SourceModule = "gamePlayerOrder", Account = marker, LogDateTime = 200, Message = "secret-order" });
        await Insert(new Entity.Log.LogOperationEntity { ApplicationId = _host.ApplicationB, EventScope = "Application", SourceModule = "gameMail", Account = marker, LogDateTime = 300, Message = "foreign-mail" });
        await Insert(new Entity.Log.LogOperationEntity { ApplicationId = null, EventScope = "Unknown", SourceModule = "gameMail", Account = marker, LogDateTime = 400, Message = "unknown-mail" });
        await Insert(new Entity.Log.SystemLogOperationEntity { EventScope = "Global", SourceModule = "gameMail", Account = marker, LogDateTime = 500, Message = "platform-mail" });
        using (var client = _host.CreateClient())
        {
            await Insert(new Entity.Log.LogOperationEntity { ApplicationId = _host.ApplicationA, EventScope = "Application", SourceModule = "gameMail", Account = "superadmin", RealName = marker, LogDateTime = 600, Message = "private-root-action" });
            var result = await Read(client, "onlineAuditSearch/page", new { @operator = marker, pageSize = 1 }, Member);
            var row = Assert.Single(result.GetProperty(nameof(PageOnlineAuditSearchResponse.Items)).EnumerateArray());
            Assert.Equal("visible-mail", row.GetProperty(nameof(OnlineAuditSearchEntryResponse.Summary)).GetString());
            Assert.False(result.GetProperty(nameof(PageOnlineAuditSearchResponse.HasMore)).GetBoolean());
        }
    }

    [SkippableFact]
    public async Task RecipientPreview_RejectsForeignAndUnknownAssociationsBeforeRemoteRead()
    {
        _host.EnsureAvailable();
        var ownArea = await Insert(new GameAreaEntity { ApplicationId = _host.ApplicationA, Name = "preview-own" });
        var otherArea = await Insert(new GameAreaEntity { ApplicationId = _host.ApplicationB, Name = "preview-hidden" });
        var otherTemplate = await Insert(new GameMailTemplateEntity { ApplicationId = _host.ApplicationB, Name = "preview-template-hidden" });
        using (var client = _host.CreateClient())
        {
            foreach (var target in new[] { otherArea.Id, 999999999999L })
            {
                var campaign = await Insert(new GameMailCampaignEntity
                {
                    ApplicationId = _host.ApplicationA, AreaId = ownArea.Id,
                    ServerIdsJson = $"[{target}]", AttachmentsJson = "[]", ChannelIdsJson = "[]"
                });
                using (var denied = await _host.SendAsync(client, "api/gameMailCampaign/preview", OperatorA, new { id = campaign.Id }, applicationId: _host.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                }
            }

            var badTemplate = await Insert(new GameMailCampaignEntity
            {
                ApplicationId = _host.ApplicationA, AreaId = ownArea.Id,
                TemplateId = otherTemplate.Id, ServerIdsJson = "[]", AttachmentsJson = "[]", ChannelIdsJson = "[]"
            });
            using (var hiddenTemplate = await _host.SendAsync(client, "api/gameMailCampaign/preview", OperatorA, new { id = badTemplate.Id }, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.NotFound, hiddenTemplate.StatusCode);
            }
        }
    }


    [SkippableFact]
    public async Task CustomEventAndRolloutReads_KeepOwnRows_ExcludeForeignAndBrokenParents()
    {
        _host.EnsureAvailable();
        var marker = Guid.NewGuid().ToString("N");
        var ownEvent = await Insert(new GameAntiCheatEventEntity { ApplicationId = _host.ApplicationA, TargetId = marker, IdempotencyKey = marker });
        var otherEvent = await Insert(new GameAntiCheatEventEntity { ApplicationId = _host.ApplicationB, TargetId = marker, IdempotencyKey = marker });
        var area = await Insert(new GameAreaEntity { ApplicationId = _host.ApplicationA, Name = marker });
        var segment = await Insert(new GameOnlinePlayerSegmentEntity { ApplicationId = _host.ApplicationA, Name = marker });
        var foreignSegment = await Insert(new GameOnlinePlayerSegmentEntity { ApplicationId = _host.ApplicationB, Name = marker });
        var rollout = await Insert(new GameOnlineConfigRolloutEntity { ServerId = area.Id, SegmentId = segment.Id, ConfigKey = marker, ConfigVersion = 1 });
        await Insert(new GameOnlineConfigRolloutEntity { ServerId = area.Id, SegmentId = foreignSegment.Id, ConfigKey = marker, ConfigVersion = 2 });
        using (var client = _host.CreateClient())
        {
            var events = await Read(client, "gameAntiCheatEvent/page", new { targetId = marker, page = 1, pageSize = 10 });
            Assert.Equal(1, events.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Equal(ownEvent.Id.ToString(), Assert.Single(events.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray()).GetProperty(nameof(EntityBase.Id)).ToString());
            using (var detail = await _host.SendAsync(client, HttpMethod.Get, $"api/gameAntiCheatEvent/detail?id={ownEvent.Id}", OperatorA, applicationId: _host.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
                using (var hidden = await _host.SendAsync(client, HttpMethod.Get, $"api/gameAntiCheatEvent/detail?id={otherEvent.Id}", OperatorA, applicationId: _host.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                    var rollouts = await Read(client, "gameOnlineConfigRollout/page", new { configKey = marker, page = 1, pageSize = 10 });
                    Assert.Equal(1, rollouts.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                    Assert.Equal(rollout.Id.ToString(), Assert.Single(rollouts.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray()).GetProperty(nameof(EntityBase.Id)).ToString());
                    using (var dropdown = await _host.SendAsync(client, HttpMethod.Get, "api/gameRedeemCodeUseRecord/gameAreaEntityAreaIdDropdown", OperatorA, applicationId: _host.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.OK, dropdown.StatusCode);
                        var choices = (await dropdown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
                        Assert.Contains(choices.EnumerateArray(), row => row.GetProperty(nameof(EntityBase.Id)).ToString() == area.Id.ToString());
                    }
                }
            }
        }
    }

    public static IEnumerable<object[]> ReadRoutes()
    {
        var groups = new Dictionary<string, string>
        {
            ["gameCommodity"] = "detail,page", ["gameGoods"] = "detail,page,select,selectString",
            ["gameGoodsCatalogue"] = "detail,page,select,selectString", ["gamePlayerOrder"] = "detail,page,summary",
            ["gamePlayerOrderFulfillment"] = "detail,page,export", ["gameRedeemCode"] = "detail,page",
            ["gameRedeemCodeChannel"] = "detail,page,select,selectString", ["gameWebShop"] = "detail,page,select,selectString",
            ["gameRedeemCodeUseRecord"] = "detail,page,gameAreaEntityAreaIdDropdown", ["gameWebShopOrder"] = "detail,page,select,selectString",
            ["gameAnnouncement"] = "detail,page", ["gameBannerAnnouncement"] = "detail,page", ["gameMail"] = "detail,page",
            ["gameMailCampaign"] = "detail,page,preview", ["gameMailTemplate"] = "detail,page,select,selectString",
            ["gameMailTemplateCategory"] = "detail,page,select,selectString", ["gameRewardTemplate"] = "detail,page,select,selectString",
            ["gameRewardTemplateGroup"] = "detail,page,select,selectString", ["gamePenalty"] = "detail,page",
            ["gameUser"] = "detail,page,select,selectString", ["gamePenaltyAppeal"] = "detail,page", ["gamePlayer"] = "detail,page,select,selectString",
            ["onlineAuditSearch"] = "page", ["gameAntiCheatEvent"] = "detail,page", ["gameReport"] = "detail,page",
            ["gameOnlinePlayerSegment"] = "detail,page", ["onlineAssetAuditQuery"] = "page", ["onlineAssetLedgerQuery"] = "page",
            ["onlineAssetTransactionQuery"] = "detail", ["onlineOverviewQuery"] = "snapshot", ["onlinePlayerTimelineQuery"] = "query",
            ["gameOnlineConfigRollout"] = "page", ["onlineMatchQueueQuery"] = "overview", ["onlineMatchTicketQuery"] = "abnormalPage,failurePage",
            ["onlineMessageAuditQuery"] = "page", ["onlineReportCase"] = "page", ["gameHome"] = "getOnline,onlineTrend,overview"
        };
        foreach (var (service, actions) in groups)
        {
            foreach (var action in actions.Split(','))
            {
                yield return new object[] { $"api/{service}/{action}", action is "detail" or "gameAreaEntityAreaIdDropdown" ? "GET" : "POST" };
            }
        }
    }

    [SkippableTheory]
    [MemberData(nameof(ReadRoutes))]
    public async Task EveryOwnedRead_HidesUnknownAndUnownedApplications(string route, string method)
    {
        _host.EnsureAvailable();
        using (var client = _host.CreateClient())
        {
            var target = method == "GET" ? route + "?id=99999999&serverId=99999999&transactionId=unknown" : route;
            var body = new { id = 99999999, serverId = 99999999, playerId = "unknown", page = 1, pageSize = 10 };
            using (var foreign = await _host.SendAsync(client, new HttpMethod(method), target, Outsider, body, applicationId: _host.ApplicationA))
            {
                using (var unknown = await _host.SendAsync(client, new HttpMethod(method), target, Outsider, body, applicationId: 99999999999))
                {
                    Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
                    Assert.Equal(foreign.StatusCode, unknown.StatusCode);
                }
            }
        }
    }

    private async Task Grant(long role, string route)
    {
        var endpoint = await _host.Database.Db.Queryable<GlobalApiEndpointEntity>().FirstAsync(e => e.RoutePath == route.ToLowerInvariant());
        Assert.NotNull(endpoint);
        var menu = await Insert(new GlobalMenuEntity { Key = Guid.NewGuid().ToString("N"), Permission = route, Type = MenuTypeEnum.Button, IsEnabled = true });
        await Insert(new GlobalMenuEndpointEntity { MenuId = menu.Id, EndpointId = endpoint.Id });
        await Insert(new RoleMenuEntity { RoleId = role, MenuId = menu.Id });
        using (var scope = _host.App.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<Service.Menu.GlobalMenuService>().InvalidateEndpointPermissionMap();
        }
    }

    private async Task<SamplePair> Pair<T>() where T : EntityBase, new()
    {
        var marker = Guid.NewGuid().ToString("N");
        var foreign = new T { IsEnabled = true };
        var own = new T { IsEnabled = true };
        typeof(T).GetProperty(ApplicationOwnedEntities.ApplicationIdentifierMember)!.SetValue(foreign, _host.ApplicationB);
        typeof(T).GetProperty(ApplicationOwnedEntities.ApplicationIdentifierMember)!.SetValue(own, _host.ApplicationA);
        typeof(T).GetProperty(nameof(GameGoodsEntity.Name))!.SetValue(foreign, marker + "-foreign");
        typeof(T).GetProperty(nameof(GameGoodsEntity.Name))!.SetValue(own, marker + "-own");
        await Insert(foreign);
        await Insert(own);
        return new SamplePair(own.Id, foreign.Id, marker);
    }

    private async Task<T> Insert<T>(T row) where T : class, new()
    {
        if (row is GamePlayerOrderEntity order)
        {
            await OrderPackageFixture.BindAsync(_host.Database.Db, order);
            order.AppleTransactionId = Guid.NewGuid().ToString("N");
            order.ProviderTransactionId = Guid.NewGuid().ToString("N");
        }

        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string) && !OrderPackageFixture.IsNullableString(p)))
        {
            if (property.GetValue(row) == null)
            {
                property.SetValue(row, string.Empty);
            }
        }

        await _host.Database.Db.Insertable(row).ExecuteCommandAsync();
        return row;
    }

    private async Task<JsonElement> Read(HttpClient client, string route, object body, long user = OperatorA)
    {
        using (var response = await _host.SendAsync(client, "api/" + route, user, body, applicationId: _host.ApplicationA))
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{route}: {response.StatusCode}: {text}");
            var root = JsonDocument.Parse(text).RootElement;
            Assert.Equal(0, root.GetProperty("code").GetInt32());
            return root.GetProperty("data").Clone();
        }
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture() : base("c412_operations")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            Database.Db.CodeFirst.InitTables(typeof(GameUserEntity).Assembly.GetTypes().Where(t => t.GetCustomAttributes(typeof(SugarTable), false).Length > 0).ToArray());
            services.AddHttpClient();
            services.AddScoped<OnlineScopeContextFactory>();
            services.AddHttpClient<IMailCampaignServerClient, MailCampaignServerClient>();
            services.AddScoped<IOnlineServerEndpointResolver, OnlineServerEndpointResolver>();
            services.AddHttpClient<IOnlineServerClient, OnlineServerClient>();
            services.AddScoped<IOnlineLiveOpsDispatchService, OnlineLiveOpsDispatchService>();
            services.AddGameAreaMergeClient();
            services.AddControllersWithViews().PartManager.ApplicationParts.Add(new AssemblyPart(typeof(GameHomeService).Assembly));
        }
    }
}