using GameFrameX.Application.PlayerCenter.GamePenalty;
using GameFrameX.Application.PlayerCenter.GamePenaltyAppeal;
using GameFrameX.Application.GmCenter.GameReport;
using GameFrameX.Application.GmCenter.GameReport.Dto;
using GameFrameX.Application.PlayerCenter.GamePenalty.Dto;
using GameFrameX.Application.PlayerCenter.GamePenaltyAppeal.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Exceptions;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.C116;

public sealed class MainDatabaseGovernanceServiceTests
{
    [Fact]
    public async Task PenaltyAndAppeal_KeepStateTransitionsWithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gamePenalty/add", "gamePenalty/page", "gamePenaltyAppeal/add", "gamePenaltyAppeal/review"))
        {
            database.InitBusinessTables(typeof(GamePenaltyEntity), typeof(GamePenaltyAppealEntity));
            database.SeedUser(1);
            var penalties = new SqlSugarRepository<GamePenaltyEntity> { Context = database.MainDb };
            var appeals = new SqlSugarRepository<GamePenaltyAppealEntity> { Context = database.MainDb };
            var user = new CurrentUserContext(new HttpContextAccessor());
            var penaltyService = new GamePenaltyService(penalties, user, null!);
            var appealService = new GamePenaltyAppealService(appeals, penalties, user);
            await database.AssertDeniedAsync("gamePenalty/add", () => penaltyService.AddAsync(new AddGamePenaltyEntityRequest { TargetId = "1", Reason = "test", ActionType = PenaltyActionTypeEnum.Ban }));
            var penalty = await database.CallAsync("gamePenalty/add", () => penaltyService.AddAsync(new AddGamePenaltyEntityRequest { TargetId = "1", Reason = "test", ActionType = PenaltyActionTypeEnum.Ban }));
            Assert.Equal(PenaltyStatusEnum.Active, penalty.Status);
            Assert.Single((await database.CallAsync("gamePenalty/page", () => penaltyService.PageAsync(new PageGamePenaltyEntityRequest { TargetId = "1" }))).Items);
            var appeal = await database.CallAsync("gamePenaltyAppeal/add", () => appealService.AddAsync(new AddGamePenaltyAppealEntityRequest { PenaltyId = penalty.Id, Reason = "appeal" }));
            await database.AssertDeniedAsync("gamePenaltyAppeal/review", () => appealService.ReviewAsync(new ReviewGamePenaltyAppealEntityRequest { Id = appeal.Id, Approve = true }));
            await Assert.ThrowsAnyAsync<Exception>(() => database.CallAsync("gamePenaltyAppeal/add", () => appealService.AddAsync(new AddGamePenaltyAppealEntityRequest { PenaltyId = penalty.Id, Reason = "duplicate" })));
            await database.CallAsync("gamePenaltyAppeal/review", () => appealService.ReviewAsync(new ReviewGamePenaltyAppealEntityRequest { Id = appeal.Id, Approve = true, Remark = "approved" }));
            Assert.Equal(PenaltyStatusEnum.Revoked, (await penalties.GetFirstAsync(x => x.Id == penalty.Id)).Status);
            await Assert.ThrowsAnyAsync<Exception>(() => database.CallAsync("gamePenaltyAppeal/review", () => appealService.ReviewAsync(new ReviewGamePenaltyAppealEntityRequest { Id = appeal.Id, Approve = true })));
        }
    }

    [Fact]
    public async Task Report_RequiresConfirmationBeforeLinkingPenalty()
    {
        using (var database = new LegacyAdminTestDatabase("gameReport/add", "gameReport/linkPenalty", "gameReport/page"))
        {
            database.InitBusinessTables(typeof(GamePenaltyEntity), typeof(GameReportEntity));
            database.SeedUser(1);
            var reports = new SqlSugarRepository<GameReportEntity> { Context = database.MainDb };
            var service = new GameReportService(reports,
                new SqlSugarRepository<GamePenaltyEntity> { Context = database.MainDb },
                new CurrentUserContext(new HttpContextAccessor()));
            var report = await database.CallAsync("gameReport/add", () => service.AddAsync(new AddGameReportEntityRequest { ReporterId = 1, TargetId = "1", EvidenceJson = "{}" }));
            Assert.Equal(ReportStatusEnum.Pending, report.Status);
            await database.AssertDeniedAsync("gameReport/page", () => service.PageAsync(new PageGameReportEntityRequest { TargetId = "1" }));
            Assert.Single((await database.CallAsync("gameReport/page", () => service.PageAsync(new PageGameReportEntityRequest { TargetId = "1" }))).Items);
            var confirmation = await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameReport/linkPenalty", () => service.LinkPenaltyAsync(new LinkPenaltyGameReportEntityRequest { Id = report.Id, PenaltyId = 1 })));
            Assert.Contains("举报不是已坐实状态", confirmation.Message);
            await Assert.ThrowsAnyAsync<Exception>(() => database.CallAsync("gameReport/add", () => service.AddAsync(new AddGameReportEntityRequest { TargetId = "1", EvidenceJson = "" })));
        }
    }
}