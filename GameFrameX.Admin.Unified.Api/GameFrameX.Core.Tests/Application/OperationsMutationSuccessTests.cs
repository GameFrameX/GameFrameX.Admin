using GameFrameX.Application.NoticeCenter.GameRewardTemplate.Dto;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>获授权运营人员通过真实 HTTP 写入后，以隔离 PostgreSQL 核对归属和状态。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OperationsMutationSuccessTests : IClassFixture<OperationsMutationIsolationTests.Host>
{
    private readonly OperationsMutationIsolationTests.Host _host;

    public OperationsMutationSuccessTests(OperationsMutationIsolationTests.Host host)
    {
        _host = host;
    }

    [SkippableTheory]
    [InlineData("gameCommodity")]
    [InlineData("gameGoods")]
    [InlineData("gameGoodsCatalogue")]
    [InlineData("gameRedeemCode")]
    [InlineData("gameRedeemCodeChannel")]
    [InlineData("gameWebShop")]
    [InlineData("gameAnnouncement")]
    [InlineData("gameBannerAnnouncement")]
    [InlineData("gameMailTemplate")]
    [InlineData("gameMailTemplateCategory")]
    [InlineData("gameRewardTemplate")]
    [InlineData("gameRewardTemplateGroup")]
    [InlineData("gameOnlinePlayerSegment")]
    [InlineData("gamePenalty")]
    [InlineData("gameReport")]
    public async Task AuthorizedCrud_PersistsTargetApplication_UpdatesAndDeletesOnlyOwnRow(string group)
    {
        _host.EnsureAvailable();
        var catalogue = new GameGoodsCatalogueEntity { ApplicationId = _host.A, Name = Guid.NewGuid().ToString("N") };
        var category = new GameMailTemplateCategoryEntity { ApplicationId = _host.A, Name = Guid.NewGuid().ToString("N") };
        var rewards = new GameRewardTemplateGroupEntity { ApplicationId = _host.A, Name = Guid.NewGuid().ToString("N"), IsEnabled = true };
        await _host.Insert(catalogue);
        await _host.Insert(category);
        await _host.Insert(rewards);
        var name = Guid.NewGuid().ToString("N");
        var items = $"[{{\"id\":{_host.GoodsA},\"count\":1}}]";
        switch (group)
        {
            case "gameCommodity":
                await Crud(group, new GameCommodityEntity { Status = "active", CategoryId = catalogue.Id, Number = 1 }); break;
            case "gameGoods":
                await Crud(group, new GameGoodsEntity { Name = name, Description = "goods", ConfigId = 901, ClassifyId = catalogue.Id }); break;
            case "gameGoodsCatalogue":
                await Crud(group, new GameGoodsCatalogueEntity { Name = name, Description = "catalogue" }); break;
            case "gameRedeemCode":
                await Crud(group, new GameRedeemCodeEntity { Code = name, AreaId = _host.AreaA, Contents = items, Description = "redeem", IsActive = true, UsageLimit = 1, EndTime = 1999999999 }); break;
            case "gameRedeemCodeChannel":
                await Crud(group, new GameRedeemCodeChannelEntity { Name = name, Description = "channel" }); break;
            case "gameWebShop":
                await Crud(group, new GameWebShopEntity { Name = name, Logo = "https://example.test/item.png", Price = "1", RealPrice = "1", ItemJson = items, Weight = 0 }); break;
            case "gameAnnouncement":
                await Crud(group, new GameAnnouncementEntity { Title = name, Content = "announcement", AreaId = _host.AreaA, EndTime = 1999999999 }); break;
            case "gameBannerAnnouncement":
                await Crud(group, new GameBannerAnnouncementEntity { Content = name, AreaId = _host.AreaA, RepeatCount = 1, EndTime = 1999999999 }); break;
            case "gameMailTemplate":
                await Crud(group, new GameMailTemplateEntity { Name = name, CategoryId = category.Id, TitleTemplate = "title", BodyTemplate = "body", DefaultAttachmentsJson = items, IsEnabled = true }); break;
            case "gameMailTemplateCategory":
                await Crud(group, new GameMailTemplateCategoryEntity { Name = name }); break;
            case "gameRewardTemplate":
                await Crud(group, new GameRewardTemplateEntity { Name = name, GroupId = rewards.Id, RewardItemsJson = items, IsEnabled = true }); break;
            case "gameRewardTemplateGroup":
                await Crud(group, new GameRewardTemplateGroupEntity { Name = name }); break;
            case "gameOnlinePlayerSegment":
                await Crud(group, new GameOnlinePlayerSegmentEntity { Name = name, ConditionsJson = "[]" }); break;
            case "gamePenalty":
                await Crud(group, new GamePenaltyEntity { AreaId = _host.AreaA, TargetType = PenaltyTargetTypeEnum.Account, TargetId = _host.Player.ToString(), Reason = "test penalty", ActionType = PenaltyActionTypeEnum.Ban }); break;
            case "gameReport":
                await Crud(group, new GameReportEntity { AreaId = _host.AreaA, TargetType = PenaltyTargetTypeEnum.Account, TargetId = _host.Player.ToString(), EvidenceJson = "{}" }); break;
        }
    }

    private async Task Crud<T>(string group, T entity) where T : EntityBase, new()
    {
        var body = typeof(T).GetProperties().Where(p => p.CanRead && p.CanWrite)
            .ToDictionary(p => p.Name, p => p.GetValue(entity), StringComparer.OrdinalIgnoreCase);
        foreach (var key in body.Keys.ToArray())
        {
            if (typeof(T).GetProperty(key)!.PropertyType == typeof(string) && body[key] == null)
            {
                body[key] = string.Empty;
            }
        }

        body[nameof(GameGoodsEntity.ApplicationId)] = _host.B;
        using (var add = await _host.Post($"api/{group}/add", ApplicationTestHost.Member, _host.A, body))
        {
            await Success(add);
            var envelope = await add.Content.ReadFromJsonAsync<JsonElement>();
            var id = long.Parse(envelope.GetProperty("data").GetProperty(nameof(EntityBase.Id)).ToString());
            var stored = await _host.Db.Queryable<T>().InSingleAsync(id);
            Assert.NotNull(stored);
            Assert.Equal(_host.A, typeof(T).GetProperty(GameFrameX.Core.SqlSugar.ApplicationOwnedEntities.ApplicationIdentifierMember)!.GetValue(stored));
            body[nameof(stored.Id)] = id;
            body[nameof(stored.RowVersion)] = stored.RowVersion;
            if (body.ContainsKey(nameof(GameGoodsEntity.Description)))
            {
                body[nameof(GameGoodsEntity.Description)] = "updated-ops";
            }

            if (body.ContainsKey(nameof(GameAnnouncementEntity.Content)))
            {
                body[nameof(GameAnnouncementEntity.Content)] = "updated-content";
            }

            if (body.ContainsKey(nameof(GameCommodityEntity.Number)))
            {
                body[nameof(GameCommodityEntity.Number)] = 2;
            }

            using (var update = await _host.Post($"api/{group}/update", ApplicationTestHost.Member, _host.A, body))
            {
                await Success(update);
                stored = await _host.Db.Queryable<T>().InSingleAsync(id);
                Assert.Equal(_host.A, typeof(T).GetProperty(GameFrameX.Core.SqlSugar.ApplicationOwnedEntities.ApplicationIdentifierMember)!.GetValue(stored));
                if (body.ContainsKey(nameof(GameGoodsEntity.Description)))
                {
                    Assert.Equal("updated-ops", typeof(T).GetProperty(nameof(GameGoodsEntity.Description))!.GetValue(stored));
                }

                if (body.ContainsKey(nameof(GameAnnouncementEntity.Content)))
                {
                    Assert.Equal("updated-content", typeof(T).GetProperty(nameof(GameAnnouncementEntity.Content))!.GetValue(stored));
                }

                using (var foreignDelete = await _host.Post($"api/{group}/delete", ApplicationTestHost.OperatorA, _host.B, new { id }))
                {
                    Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);
                    Assert.False((await _host.Db.Queryable<T>().InSingleAsync(id)).IsDeleted);
                    using (var delete = await _host.Post($"api/{group}/delete", ApplicationTestHost.Member, _host.A, new { id, rowVersion = stored.RowVersion }))
                    {
                        await Success(delete);
                        Assert.True((await _host.Db.Queryable<T>().InSingleAsync(id)).IsDeleted);
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task PenaltyAppealApproval_RevokesOnlyLinkedApplicationPenalty_WithReviewerAudit()
    {
        _host.EnsureAvailable();
        var penaltyA = new GamePenaltyEntity { ApplicationId = _host.A, TargetId = _host.Player.ToString(), Status = PenaltyStatusEnum.Active };
        var penaltyB = new GamePenaltyEntity { ApplicationId = _host.B, TargetId = _host.Player.ToString(), Status = PenaltyStatusEnum.Active };
        await _host.Insert(penaltyA);
        await _host.Insert(penaltyB);
        using (var add = await _host.Post("api/gamePenaltyAppeal/add", ApplicationTestHost.Member, _host.A, new { penaltyId = penaltyA.Id, reason = "appeal" }))
        {
            await Success(add);
            var body = await add.Content.ReadFromJsonAsync<JsonElement>();
            var id = long.Parse(body.GetProperty("data").GetProperty(nameof(EntityBase.Id)).ToString());
            using (var review = await _host.Post("api/gamePenaltyAppeal/review", ApplicationTestHost.Member, _host.A, new { id, approve = true, remark = "approved" }))
            {
                await Success(review);
                var appeal = await _host.Db.Queryable<GamePenaltyAppealEntity>().InSingleAsync(id);
                Assert.Equal(AppealStatusEnum.Approved, appeal.Status);
                Assert.Equal(ApplicationTestHost.Member, appeal.ReviewerId);
                var revoked = await _host.Db.Queryable<GamePenaltyEntity>().InSingleAsync(penaltyA.Id);
                Assert.Equal(PenaltyStatusEnum.Revoked, revoked.Status);
                Assert.Equal(id, revoked.SourceAppealId);
                Assert.Equal(PenaltyStatusEnum.Active, (await _host.Db.Queryable<GamePenaltyEntity>().InSingleAsync(penaltyB.Id)).Status);
            }
        }
    }

    [SkippableFact]
    public async Task PenaltyRevokeAndReportLink_PersistApplicationAndOperator()
    {
        _host.EnsureAvailable();
        var penalty = new GamePenaltyEntity { ApplicationId = _host.A, TargetId = _host.Player.ToString(), Status = PenaltyStatusEnum.Active };
        var report = new GameReportEntity { ApplicationId = _host.A, TargetId = _host.Player.ToString(), Status = ReportStatusEnum.Confirmed };
        await _host.Insert(penalty);
        await _host.Insert(report);
        using (var link = await _host.Post("api/gameReport/linkPenalty", ApplicationTestHost.Member, _host.A, new { id = report.Id, penaltyId = penalty.Id }))
        {
            await Success(link);
            var linked = await _host.Db.Queryable<GameReportEntity>().InSingleAsync(report.Id);
            Assert.Equal(penalty.Id, linked.ResultPenaltyId);
            Assert.Equal(ApplicationTestHost.Member, linked.HandlerId);
            using (var revoke = await _host.Post("api/gamePenalty/revoke", ApplicationTestHost.Member, _host.A, new { id = penalty.Id, reason = "resolved" }))
            {
                await Success(revoke);
                var revoked = await _host.Db.Queryable<GamePenaltyEntity>().InSingleAsync(penalty.Id);
                Assert.Equal(PenaltyStatusEnum.Revoked, revoked.Status);
                Assert.Equal(_host.A, revoked.ApplicationId);
                Assert.Equal(ApplicationTestHost.Member, revoked.RevokeOperatorId);
            }
        }
    }

    [SkippableFact]
    public async Task AntiCheat_SubmitReplayReviewDelete_UsesIndependentApplicationKeys()
    {
        _host.EnsureAvailable();
        var key = Guid.NewGuid().ToString("N");
        var payload = new
        {
            targetType = 0, targetId = _host.Player.ToString(), evidenceSummary = "test evidence",
            idempotencyKey = key, providerName = "test", providerEventId = key, suggestedActionNote = "review"
        };
        using (var submitA = await _host.Post("api/gameAntiCheatEvent/submit", ApplicationTestHost.Member, _host.A, payload))
        {
            await Success(submitA);
            using (var replayA = await _host.Post("api/gameAntiCheatEvent/submit", ApplicationTestHost.Member, _host.A, payload))
            {
                await Success(replayA);
                using (var submitB = await _host.Post("api/gameAntiCheatEvent/submit", ApplicationTestHost.OperatorA, _host.B, payload))
                {
                    await Success(submitB);
                    var events = await _host.Db.Queryable<GameAntiCheatEventEntity>().Where(u => u.IdempotencyKey == key).ToListAsync();
                    Assert.Equal(2, events.Count);
                    var own = Assert.Single(events, u => u.ApplicationId == _host.A);
                    var foreign = Assert.Single(events, u => u.ApplicationId == _host.B);
                    using (var review = await _host.Post("api/gameAntiCheatEvent/review", ApplicationTestHost.Member, _host.A,
                               new { id = own.Id, rowVersion = own.RowVersion, manualReviewState = ManualReviewStateEnum.Approved, reviewNote = "approved" }))
                    {
                        await Success(review);
                        own = await _host.Db.Queryable<GameAntiCheatEventEntity>().InSingleAsync(own.Id);
                        Assert.Equal(ManualReviewStateEnum.Approved, own.ManualReviewState);
                        Assert.Equal(ApplicationTestHost.Member, own.ReviewerId);
                        Assert.Equal(ManualReviewStateEnum.Pending, (await _host.Db.Queryable<GameAntiCheatEventEntity>().InSingleAsync(foreign.Id)).ManualReviewState);
                        using (var delete = await _host.Post("api/gameAntiCheatEvent/delete", ApplicationTestHost.Member, _host.A,
                                   new { id = own.Id, rowVersion = own.RowVersion }))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
                            Assert.False((await _host.Db.Queryable<GameAntiCheatEventEntity>().InSingleAsync(own.Id)).IsDeleted);
                            Assert.False((await _host.Db.Queryable<GameAntiCheatEventEntity>().InSingleAsync(foreign.Id)).IsDeleted);
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task RewardSnapshot_CopiesOwnItems_RejectsForeignTemplate()
    {
        _host.EnsureAvailable();
        var group = new GameRewardTemplateGroupEntity { ApplicationId = _host.A, Name = "snapshot-group", IsEnabled = true };
        await _host.Insert(group);
        var items = $"[{{\"id\":{_host.GoodsA},\"count\":2}}]";
        var template = new GameRewardTemplateEntity
        {
            ApplicationId = _host.A, GroupId = group.Id,
            Name = "snapshot", RewardItemsJson = items, IsEnabled = true
        };
        await _host.Insert(template);
        using (var copy = await _host.Post("api/gameRewardTemplate/copySnapshot", ApplicationTestHost.Member, _host.A, new { id = template.Id }))
        {
            await Success(copy);
            var body = await copy.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(items, body.GetProperty("data").GetProperty(nameof(GameRewardTemplateSnapshotResponse.RewardItemsJson)).GetString());
            using (var foreign = await _host.Post("api/gameRewardTemplate/copySnapshot", ApplicationTestHost.OperatorA, _host.B, new { id = template.Id }))
            {
                Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            }
        }
    }

    [SkippableTheory]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task RewardItems_NullArrayOrEntryRejectsWithoutWriting(string items)
    {
        _host.EnsureAvailable();
        var before = await _host.Db.Queryable<GameWebShopEntity>().CountAsync();
        using (var add = await _host.Post("api/gameWebShop/add", ApplicationTestHost.Member, _host.A,
                   new { name = "invalid-items", logo = "item.png", price = "1", realPrice = "1", itemJson = items }))
        {
            Assert.Equal(HttpStatusCode.NotFound, add.StatusCode);
            Assert.Equal(before, await _host.Db.Queryable<GameWebShopEntity>().CountAsync());
        }
    }

    private static async Task Success(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {text}");
        using (var json = JsonDocument.Parse(text))
        {
            Assert.Equal(0, json.RootElement.GetProperty("code").GetInt32());
        }
    }
}