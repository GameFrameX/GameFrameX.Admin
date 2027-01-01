using GameFrameX.Client.Api.GameUserArchive;
using GameFrameX.Client.Api.GameUserArchive.Dto;
using GameFrameX.Client.Api.GameUserMisc;
using GameFrameX.Client.Api.GameUserMisc.Dto;
using GameFrameX.Client.Api.GameUserRace;
using GameFrameX.Client.Api.GameUserRace.Dto;
using GameFrameX.Client.Api.GameUserRank;
using GameFrameX.Client.Api.GameUserRank.Dto;
using GameFrameX.Client.Api.GameUserReward;
using GameFrameX.Client.Api.GameUserReward.Dto;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.GameApi;

/// <summary>真实 SqlSugar/PostgreSQL 的双应用玩家业务回归，不依赖现有服务或数据库。</summary>
public sealed class PlayerApplicationIsolationTests
{
    private const long User = 81001;
    private const long AppB = 82002;

    [Fact]
    public async Task Archive_SameIdentity_RoundTripsIndependentBytesAndConflictVersions()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(AppB, "players-b");
            db.InitBusinessTables(typeof(GameUserArchiveEntity));
            var controller = new GameUserArchiveController(db.Repository<GameUserArchiveEntity>());
            PlayerBusinessTestContext.Attach(controller, db, User);
            var a = await controller.Upload(Upload("甲,1,字节"));
            PlayerBusinessTestContext.Attach(controller, db, User, AppB);
            var emptyB = await controller.Download(new GameUserArchiveDownloadRequest { UserId = User });
            Assert.Equal(1, emptyB.Data.Rcode);
            await controller.Upload(Upload("乙,2,独立"));
            Assert.Equal("乙,2,独立", (await controller.Download(new GameUserArchiveDownloadRequest { UserId = User })).Data.Item.Single());
            Assert.Equal("乙,2,独立", (await controller.GetOtherProgress(new GameUserArchiveOtherProgressRequest { OtherId = User })).Data.CurrentTask);
            PlayerBusinessTestContext.Attach(controller, db, User);
            Assert.Equal("甲,1,字节", (await controller.Download(new GameUserArchiveDownloadRequest { UserId = User })).Data.Item.Single());
            var stale = Upload("不得覆盖");
            stale.SyncTime = a.Data.NewSyncTime + 1;
            Assert.Equal(3, (await controller.Upload(stale)).Data.Rcode);
            Assert.Equal("甲,1,字节", (await controller.GetOtherProgress(new GameUserArchiveOtherProgressRequest { OtherId = User })).Data.CurrentTask);
            var rows = await db.MainDb.Queryable<GameUserArchiveEntity>().ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, x => x.ApplicationId == AppB && x.CurrentTask == "乙,2,独立");
            Assert.Equal(2, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Rank_SameGroupAndIdentity_QueryHeartbeatAndEnrollmentStayInApplication()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(AppB, "players-b");
            db.InitBusinessTables(typeof(GameRankEntryEntity), typeof(GameUserArchiveEntity));
            foreach (var app in new[] { db.TestApplication.Id, AppB })
            {
                await db.MainDb.Insertable(new GameRankEntryEntity { ApplicationId = app, RankType = 1, GroupId = "same-group", UserId = User, Score = app == AppB ? 900 : 100, Name = app == AppB ? "乙" : "甲" }).ExecuteCommandAsync();
            }

            var controller = new GameUserRankController(db.Repository<GameRankEntryEntity>(), db.Repository<GameUserArchiveEntity>());
            PlayerBusinessTestContext.Attach(controller, db, User);
            Assert.Equal("甲", (await controller.Query(new GameUserRankQueryRequest { UserId = User, RankType = 1, GroupId = "same-group" })).Data.Ranks.Single().Name);
            Assert.Equal(1, (await controller.HeartBeat(new GameUserRankHeartBeatRequest { UserId = User, BakeoutToken = 555 })).Data.BakeoutRank);
            PlayerBusinessTestContext.Attach(controller, db, User, AppB);
            Assert.Equal(900, (await controller.Query(new GameUserRankQueryRequest { UserId = User, RankType = 1, GroupId = "same-group" })).Data.Ranks.Single().Score);
            Assert.Equal(1, (await controller.HeartBeat(new GameUserRankHeartBeatRequest { UserId = User, BakeoutToken = 777 })).Data.BakeoutRank);
            Assert.Equal(555, (await db.MainDb.Queryable<GameRankEntryEntity>().SingleAsync(x => x.ApplicationId == db.TestApplication.Id)).Score);
            var joinedB = await controller.JoinRank(new GameUserRankJoinRequest { UserId = User, RankType = 2, Token = 10, Name = "乙报名" });
            PlayerBusinessTestContext.Attach(controller, db, User);
            Assert.Empty((await controller.Query(new GameUserRankQueryRequest { UserId = User, RankType = 2, GroupId = joinedB.Data.GroupId })).Data.Ranks);
            var joinedA = await controller.JoinRank(new GameUserRankJoinRequest { UserId = User, RankType = 2, Token = 10, Name = "甲报名" });
            Assert.NotEqual(joinedA.Data.GroupId, joinedB.Data.GroupId);
            Assert.Equal(GameUserRankController.BoardSize, await db.MainDb.Queryable<GameRankEntryEntity>().CountAsync(x => x.ApplicationId == AppB && x.RankType == 2));
            Assert.Equal(GameUserRankController.BoardSize, await db.MainDb.Queryable<GameRankEntryEntity>().CountAsync(x => x.ApplicationId == db.TestApplication.Id && x.RankType == 2));
        }
    }

    [Fact]
    public async Task RewardLogoutAndRobotPools_IsolateApplicationAndReplay()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(AppB, "players-b");
            db.InitBusinessTables(typeof(GameUserRewardEntity), typeof(GameUserLogoutRecordEntity), typeof(GameUserArchiveEntity));
            var rewards = new GameUserRewardController(db.Repository<GameUserRewardEntity>());
            var misc = new GameUserMiscController(db.Repository<GameUserLogoutRecordEntity>(), db.Repository<GameUserArchiveEntity>());
            var race = new GameUserRaceController(db.Repository<GameUserArchiveEntity>());
            foreach (var app in new[] { db.TestApplication.Id, AppB })
            {
                PlayerBusinessTestContext.Attach(rewards, db, User, app);
                Assert.Empty((await rewards.GetUserRewards(new GameUserRewardListRequest { UserId = User, RewardKeys = new List<string> { "same" } })).Data.Rewards);
                Assert.Equal(0, (await rewards.ReceiveRewards(new GameUserRewardReceiveRequest { UserId = User, Key = "same", Token = "first" })).Data.Rcode);
                Assert.Equal(0, (await rewards.ReceiveRewards(new GameUserRewardReceiveRequest { UserId = User, Key = "same", Token = "first" })).Data.Rcode);
                Assert.Equal(1, (await rewards.ReceiveRewards(new GameUserRewardReceiveRequest { UserId = User, Key = "same", Token = "second" })).Data.Rcode);
                PlayerBusinessTestContext.Attach(misc, db, User, app);
                await misc.MarkLogout(new GameUserMarkLogoutRequest { UserId = User, Version = app.ToString() });
                await db.MainDb.Insertable(new GameUserArchiveEntity { ApplicationId = app, UserId = app, Name = "robot", NickName = app == AppB ? "乙机器人" : "甲机器人", Icon = "icon" }).ExecuteCommandAsync();
            }

            PlayerBusinessTestContext.Attach(misc, db, User);
            Assert.Equal("甲机器人", (await misc.RandomRobots(new GameUserRandomRobotsRequest { UserId = User, RobotCount = 1 })).Data.Robots.Single().Name);
            PlayerBusinessTestContext.Attach(race, db, User, AppB);
            Assert.Equal("乙机器人", (await race.Entry(new GameUserRaceEntryRequest { UserId = User, RobotCount = 1, RaceType = 1 })).Data.Robots.Single().Name);
            Assert.Equal(2, await db.MainDb.Queryable<GameUserRewardEntity>().CountAsync());
            Assert.Equal(1, await db.MainDb.Queryable<GameUserLogoutRecordEntity>().CountAsync(x => x.ApplicationId == AppB));
            Assert.Equal(1, await db.MainDb.Queryable<GameUserLogoutRecordEntity>().CountAsync(x => x.ApplicationId == db.TestApplication.Id));
        }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task BlockedProfile_RemainsUnchanged_WhileOtherApplicationContinues(bool deleted, int status)
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(AppB, "players-b");
            db.InitBusinessTables(typeof(GameUserArchiveEntity));
            var controller = PlayerBusinessTestContext.Attach(new GameUserArchiveController(db.Repository<GameUserArchiveEntity>()), db, User);
            await controller.Upload(Upload("甲原档"));
            var profile = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().SingleAsync();
            profile.IsDeleted = deleted;
            profile.Status = status;
            profile.DeleteTime = 123;
            profile.DeletedId = 456;
            profile.DeletedName = "停用证据";
            await db.MainDb.Updateable(profile).ExecuteCommandAsync();
            db.MainDb.QueryFilter.AddTableFilter<GameAppPlayerProfileEntity>(x => x.IsDeleted == false);
            var error = await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Upload(Upload("不得复活")));
            Assert.Equal(403, error.StatusCode);
            var saved = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().SingleAsync();
            Assert.Equal(profile.Id, saved.Id);
            Assert.Equal(deleted, saved.IsDeleted);
            Assert.Equal(status, saved.Status);
            Assert.Equal(123, saved.DeleteTime);
            Assert.Equal(456, saved.DeletedId);
            Assert.Equal("停用证据", saved.DeletedName);
            PlayerBusinessTestContext.Attach(controller, db, User, AppB);
            await controller.Upload(Upload("乙可用"));
            Assert.Equal("乙可用", (await controller.Download(new GameUserArchiveDownloadRequest { UserId = User })).Data.Item.Single());
            Assert.Equal("甲原档", (await db.MainDb.Queryable<GameUserArchiveEntity>().SingleAsync(x => x.ApplicationId == db.TestApplication.Id)).CurrentTask);
            Assert.Equal(Entity.Enum.GameUserStatus.Active, (await db.MainDb.Queryable<GameUserEntity>().SingleAsync()).Status);
        }
    }

    [Fact]
    public async Task MissingProofForgedIdentityAndCrossApplicationToken_RejectWithoutWrites()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(AppB, "players-b");
            db.InitBusinessTables(typeof(GameUserArchiveEntity));
            var controller = PlayerBusinessTestContext.Attach(new GameUserArchiveController(db.Repository<GameUserArchiveEntity>()), db, User);
            var originalAuthorization = controller.HttpContext.Request.Headers.Authorization;
            controller.HttpContext.Request.Headers.Authorization = "";
            Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Upload(Upload("无凭证")))).StatusCode);
            controller.HttpContext.Request.Headers.Authorization = originalAuthorization;
            var forged = Upload("伪造身份");
            forged.UserId = User + 1;
            Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Upload(forged))).StatusCode);
            controller.HttpContext.Items.Clear();
            Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Upload(Upload("无应用")))).StatusCode);
            PlayerBusinessTestContext.Attach(controller, db, User, AppB);
            controller.HttpContext.Request.Headers.Authorization = originalAuthorization;
            Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Upload(Upload("跨应用令牌")))).StatusCode);
            Assert.Equal(0, await db.MainDb.Queryable<GameUserArchiveEntity>().CountAsync());
            Assert.Equal(0, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
        }
    }

    private static GameUserArchiveUploadRequest Upload(string content)
    {
        return new GameUserArchiveUploadRequest
        {
            UserId = User, SyncList = new List<string> { "item" }, Item = new List<string> { content }, CurrentTask = content
        };
    }
}