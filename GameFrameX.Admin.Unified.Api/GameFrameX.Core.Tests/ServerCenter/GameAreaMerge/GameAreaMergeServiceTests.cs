using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.ServerCenter.GameAreaMerge;

public sealed class GameAreaMergeServiceTests
{
    [Fact]
    public async Task OtherApplicationsMalformedActivePlan_DoesNotHideLocalConflict()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            Application.ReadServiceTestAuthorization.Insert(context.Database, new GameAreaEntity
            {
                Id = 901, ApplicationId = context.OtherApplicationId, Name = "foreign", IsEnabled = true
            });
            Application.ReadServiceTestAuthorization.Insert(context.Database, new GameAreaMergePlanEntity
            {
                Id = 902, TargetServerId = 901, SourceServerIds = "damaged,102", Status = GameAreaMergePlanStatus.Draft
            });
            var first = await context.CreateAsync();
            Assert.True(first.Id > 0);
            var conflict = await Assert.ThrowsAsync<BusinessException>(() => context.CreateAsync());
            Assert.Equal((int)AreaMergeErrorCode.SourceReserved, Convert.ToInt32(conflict.ErrorCode));
            Assert.Equal("damaged,102", (await context.Database.Queryable<GameAreaMergePlanEntity>().InSingleAsync(902)).SourceServerIds);
        }
    }

    [Theory]
    [InlineData("add", false)]
    [InlineData("dryRun", false)]
    [InlineData("approve", false)]
    [InlineData("execute", false)]
    [InlineData("cancel", false)]
    [InlineData("detail", false)]
    [InlineData("add", true)]
    [InlineData("dryRun", true)]
    [InlineData("approve", true)]
    [InlineData("execute", true)]
    [InlineData("cancel", true)]
    [InlineData("detail", true)]
    public async Task ApplicationAccess_RejectedWithoutMembershipOrAction_LeavesPlanServersAndDispatchUnchanged(string action, bool revokeMembership)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.ApproveAsync();
            context.Login(13);
            if (revokeMembership)
            {
                context.Login(12);
                await context.Database.Deleteable<ApplicationMemberEntity>()
                    .Where(member => member.ApplicationId == context.ApplicationId && member.UserId == 12).ExecuteCommandAsync();
            }

            var beforePlan = JsonHelper.Serialize(await context.Database.Queryable<GameAreaMergePlanEntity>().InSingleAsync(plan.Id));
            var beforeAreas = JsonHelper.Serialize(await context.Database.Queryable<GameAreaEntity>().OrderBy(area => area.Id).ToListAsync());
            var beforeCalls = context.Handler.Actions.ToArray();
            var service = context.For(action);
            var exception = await Assert.ThrowsAsync<BusinessException>(() => action switch
            {
                "add" => service.AddAsync(new CreateGameAreaMergePlanRequest { TargetServerId = 101, SourceServerIds = new List<long> { 102, 103 }, Reason = "拒绝" }),
                "dryRun" => service.DryRunAsync(new BaseIdRequest { Id = plan.Id }),
                "approve" => service.ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, ReviewerOperatorId = 13, Reason = "拒绝" }),
                "execute" => service.ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "denied" }),
                "cancel" => service.CancelAsync(new CancelGameAreaMergePlanRequest { Id = plan.Id, Reason = "拒绝" }),
                "detail" => service.DetailAsync(new BaseIdRequest { Id = plan.Id }),
                _ => throw new ArgumentOutOfRangeException(nameof(action))
            });
            Assert.Equal(revokeMembership ? (int)CommonErrorCode.NotFound : (int)AuthErrorCode.Unauthorized, exception.Code);
            Assert.Equal(beforePlan, JsonHelper.Serialize(await context.Database.Queryable<GameAreaMergePlanEntity>().InSingleAsync(plan.Id)));
            Assert.Equal(beforeAreas, JsonHelper.Serialize(await context.Database.Queryable<GameAreaEntity>().OrderBy(area => area.Id).ToListAsync()));
            Assert.Equal(beforeCalls, context.Handler.Actions);
        }
    }

    [Fact]
    public async Task Create_MixedApplicationParticipants_IsRejectedWithoutPlanOrRemoteCall()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            await context.Database.Updateable<GameAreaEntity>().SetColumns(area => area.ApplicationId == context.OtherApplicationId)
                .Where(area => area.Id == 103).ExecuteCommandAsync();
            var before = JsonHelper.Serialize(await context.Database.Queryable<GameAreaEntity>().OrderBy(area => area.Id).ToListAsync());
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.CreateAsync());
            Assert.Equal((int)CommonErrorCode.NotFound, exception.Code);
            Assert.Empty(await context.Database.Queryable<GameAreaMergePlanEntity>().ToListAsync());
            Assert.Empty(context.Handler.Actions);
            Assert.Equal(before, JsonHelper.Serialize(await context.Database.Queryable<GameAreaEntity>().OrderBy(area => area.Id).ToListAsync()));
        }
    }

    [Fact]
    public async Task Workflow_PersistsEveryPhase_AndIgnoresDisconnectedRequest()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            using (var disconnected = new CancellationTokenSource())
            {
                var plan = await context.CreateAsync();
                Assert.Equal(GameAreaMergePlanStatus.Draft, plan.Status);
                plan = await context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id });
                Assert.Equal(GameAreaMergePlanStatus.DryRunCompleted, plan.Status);
                Assert.NotNull(plan.DryRunReportSnapshot);
                context.Login(12);
                plan = await context.For("approve").ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, Reason = "复核", ReviewerOperatorId = 12 });
                Assert.Equal(GameAreaMergePlanStatus.Approved, plan.Status);
                context.Accessor.HttpContext!.RequestAborted = disconnected.Token;
                context.Handler.OnExecuteAsync = () =>
                {
                    disconnected.Cancel();
                    Assert.Equal(GameAreaMergePlanStatus.Executing, context.Database.Queryable<GameAreaMergePlanEntity>().InSingle(plan.Id).Status);
                    return Task.CompletedTask;
                };
                plan = await context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "backup-001" });
                Assert.Equal(GameAreaMergePlanStatus.Completed, plan.Status);
                Assert.NotNull(plan.CompletedTime);
                Assert.NotNull(plan.ExecutionStartedTime);
                Assert.Equal("backup-001", plan.BackupIdentifier);
                Assert.Equal(11, plan.ApplicantOperatorId);
                Assert.Equal(12, plan.ReviewerOperatorId);
                Assert.Equal(new[] { "plan_server_merge", "dry_run_server_merge", "execute_server_merge" }, context.Handler.Actions);
            }
        }
    }

    [Theory]
    [InlineData(11, 11)]
    [InlineData(12, 11)]
    [InlineData(12, 0)]
    [InlineData(12, 13)]
    public async Task Approve_RejectsSelfMissingOrForgedReviewer(long currentOperator, long reviewer)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.CreateAsync();
            await context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id });
            context.Login(currentOperator);
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.For("approve").ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, ReviewerOperatorId = reviewer, Reason = "复核" }));
            Assert.Equal((int)AreaMergeErrorCode.ReviewRequired, exception.Code);
        }
    }

    [Fact]
    public async Task Approve_RejectsGlobalDomainWrites()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.CreateAsync();
            context.Handler.GlobalRowsTouched = 1;
            await context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id });
            context.Login(12);
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.For("approve").ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, ReviewerOperatorId = 12, Reason = "复核" }));
            Assert.Equal((int)AreaMergeErrorCode.GlobalDomainTouched, exception.Code);
        }
    }

    [Theory]
    [InlineData(false, "backup")]
    [InlineData(true, " ")]
    public async Task Execute_RequiresConfirmedBackup(bool confirmed, string identifier)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.ApproveAsync();
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = confirmed, BackupIdentifier = identifier }));
            Assert.Equal((int)AreaMergeErrorCode.BackupRequired, exception.Code);
            Assert.DoesNotContain("execute_server_merge", context.Handler.Actions);
        }
    }

    [Fact]
    public async Task Execute_AlreadyExecutedReplay_CompletesAndDoesNotDispatchAgain()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.ApproveAsync();
            context.Handler.AlreadyExecuted = true;
            var completed = await context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "backup" });
            Assert.Equal(GameAreaMergePlanStatus.Completed, completed.Status);
            Assert.Contains("\"AlreadyExecuted\":true", completed.ExecutionReportSnapshot);
            await context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id });
            Assert.Single(context.Handler.Actions, action => action == "execute_server_merge");
        }
    }

    [Theory]
    [InlineData("dry_run_server_merge")]
    [InlineData("execute_server_merge")]
    public async Task FailedDispatch_IsPersisted_AndRequiresFreshRehearsalAndApproval(string action)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = action == "dry_run_server_merge" ? await context.CreateAsync() : await context.ApproveAsync();
            context.Handler.FailAction = action;
            if (action == "dry_run_server_merge")
            {
                await Assert.ThrowsAsync<HttpRequestException>(() => context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id }));
            }
            else
            {
                await Assert.ThrowsAsync<HttpRequestException>(() => context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "backup" }));
            }

            var failed = await context.For("detail").DetailAsync(new BaseIdRequest { Id = plan.Id });
            Assert.Equal(GameAreaMergePlanStatus.Failed, failed.Status);
            Assert.NotNull(failed.FailedTime);
            await Assert.ThrowsAsync<BusinessException>(() => context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "backup" }));
            context.Handler.FailAction = null;
            var rehearsed = await context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id });
            Assert.Equal(GameAreaMergePlanStatus.DryRunCompleted, rehearsed.Status);
            Assert.Null(rehearsed.ReviewerOperatorId);
            Assert.False(rehearsed.BackupConfirmed);
        }
    }

    [Theory]
    [InlineData(GameAreaMergePlanStatus.Draft)]
    [InlineData(GameAreaMergePlanStatus.DryRunCompleted)]
    [InlineData(GameAreaMergePlanStatus.Approved)]
    [InlineData(GameAreaMergePlanStatus.Executing)]
    [InlineData(GameAreaMergePlanStatus.Completed)]
    [InlineData(GameAreaMergePlanStatus.Failed)]
    public async Task StateMachine_RejectsDisallowedTransitions(GameAreaMergePlanStatus state)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var plan = await context.CreateAsync();
            await context.Database.Updateable<GameAreaMergePlanEntity>().SetColumns(item => item.Status == state).Where(item => item.Id == plan.Id).ExecuteCommandAsync();
            if (state != GameAreaMergePlanStatus.Draft && state != GameAreaMergePlanStatus.Failed)
            {
                await Assert.ThrowsAsync<BusinessException>(() => context.For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id }));
            }

            if (state != GameAreaMergePlanStatus.DryRunCompleted)
            {
                context.Login(12);
                await Assert.ThrowsAsync<BusinessException>(() => context.For("approve").ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, ReviewerOperatorId = 12, Reason = "复核" }));
            }

            if (state != GameAreaMergePlanStatus.Approved && state != GameAreaMergePlanStatus.Completed)
            {
                await Assert.ThrowsAsync<BusinessException>(() => context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "backup" }));
            }
        }
    }

    [Theory]
    [InlineData(101, 101)]
    [InlineData(0, 102)]
    public async Task Create_RejectsInvalidServers(long target, long source)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.For("add").AddAsync(new CreateGameAreaMergePlanRequest { TargetServerId = target, SourceServerIds = new List<long> { source }, Reason = "合服" }));
            Assert.Equal((int)AreaMergeErrorCode.InvalidServers, exception.Code);
        }
    }

    [Theory]
    [InlineData(101, 999)]
    [InlineData(999, 102)]
    public async Task Create_HidesMissingServer(long target, long source)
    {
        using (var context = new GameAreaMergeTestContext())
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.For("add").AddAsync(new CreateGameAreaMergePlanRequest { TargetServerId = target, SourceServerIds = new List<long> { source }, Reason = "合服" }));
            Assert.Equal(404, exception.HttpStatusCode);
            Assert.Equal(20000001, exception.Code);
        }
    }

    [Fact]
    public void PlanEntity_IsBusinessOwnedTable()
    {
        var entityType = typeof(GameAreaMergePlanEntity);
        Assert.True(GameFrameX.Core.SqlSugar.SqlSugarEntityBoundary.IsBusinessTable(entityType));
        Assert.Equal("game_area_merge_plan_entity", GameFrameX.Core.SqlSugar.SqlSugarEntityBoundary.GetPhysicalTableName(entityType, entityType.Name));
    }

    [Fact]
    public async Task Create_RejectsReservedSource()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            await context.CreateAsync();
            var exception = await Assert.ThrowsAsync<BusinessException>(() => context.CreateAsync());
            Assert.Equal((int)AreaMergeErrorCode.SourceReserved, exception.Code);
        }
    }
}