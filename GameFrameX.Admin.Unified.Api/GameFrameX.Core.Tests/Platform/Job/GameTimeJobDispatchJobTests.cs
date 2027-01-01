using GameFrameX.Application.Platform.Job;
using System.Collections.Concurrent;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Job;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace GameFrameX.Core.Tests.Platform.Job;

/// <summary>
/// 业务定时任务扫描派发作业（GameTimeJobDispatchJob）语义测试——调度合一后的行为契约：
/// cron 到期执行、IsOnce 只执行一次且删行、增删改后调度随之更新、任务名解析失败不空转。
/// <para>时钟与类型解析器均经 internal 钩子替换，测试内直接调用 ExecuteAsync（引擎侧由
/// SchedulerTriggerLoopTests 覆盖）。与 BusinessJobTypeResolutionTests 共享静态钩子，同 Collection 禁止并行。</para>
/// </summary>
[Collection(nameof(GameTimeJobDispatchJobTests))]
public sealed class GameTimeJobDispatchJobTests : IDisposable
{
    private readonly ClientApiTestDb _database = new();
    private readonly ConcurrentQueue<ApplicationExecutionContext> _executions = new();
    private readonly ServiceProvider _provider;
    private readonly GameTimeJobDispatchJob _dispatcher;
    private DateTime _fakeNow = new(2026, 11, 5, 10, 0, 0);

    public GameTimeJobDispatchJobTests()
    {
        _database.InitBusinessTables(typeof(GameTimeJobEntity), typeof(GameMailEntity));
        ApplicationJobTestIdentity.Seed(_database);

        var services = new ServiceCollection();
        ApplicationJobTestIdentity.RegisterDatabase(services, _database);
        services.AddSingleton(_executions);
        services.AddTransient<ProbeScheduleJob>();
        _provider = services.BuildServiceProvider();

        _dispatcher = new GameTimeJobDispatchJob(_provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<GameTimeJobDispatchJob>.Instance);

        GameTimeJobDispatchJob.ResetTrackingForTests();
        GameTimeJobDispatchJob.BusinessJobTypeResolver = name => name == "probe" ? typeof(ProbeScheduleJob) : null;
        GameTimeJobDispatchJob.Clock = () => _fakeNow;
        ProbeScheduleJob.ReceivedMailIdentifiers.Clear();
    }

    public void Dispose()
    {
        GameTimeJobDispatchJob.ResetRuntimeHooksForTests();
        GameTimeJobDispatchJob.ResetTrackingForTests();
        _provider.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task CronDue_ExecutesOncePerOccurrence()
    {
        InsertRow(9001, "* * * * * *", false, 777);

        // 首次扫描：初始化 NextRun（下一个整秒），不执行——与旧引擎"加载时从当下起算"语义一致。
        await DispatchAsync();
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);
        // 时间越过下一秒：到期执行一次，MailId 经异步流局部上下文传入。
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        Assert.Equal(new[] { 777L }, ProbeScheduleJob.ReceivedMailIdentifiers);

        // 同一周期内重复扫描不重复执行（NextRun 已推进到下一秒）。
        _fakeNow = _fakeNow.AddMilliseconds(500);
        await DispatchAsync();
        Assert.Single(ProbeScheduleJob.ReceivedMailIdentifiers);
        Assert.Equal(1, CountRows());
    }

    [Fact]
    public async Task IsOnceTask_ExecutesOnceAndDeletesRow()
    {
        InsertRow(9002, "* * * * * *", true, 888);

        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();

        Assert.Equal(new[] { 888L }, ProbeScheduleJob.ReceivedMailIdentifiers);
        Assert.Equal(0, CountRows());

        // 行已删除：此后即使时间推进也不再执行（只执行一次语义）。
        _fakeNow = _fakeNow.AddSeconds(5);
        await DispatchAsync();
        Assert.Single(ProbeScheduleJob.ReceivedMailIdentifiers);
    }

    [Fact]
    public async Task ScheduleChanges_AppliedWithoutRestart()
    {
        // 修改：远期 cron（每年一次）初始化后，改成每秒触发——指纹变化重置 NextRun，随后到期执行。
        InsertRow(9003, "0 0 3 1 1 *", false, 1);
        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(10);
        await DispatchAsync();
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);

        UpdateRowCron(9003, "* * * * * *");
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        // 变更后从当下重算：本 tick 尚未到期。
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);

        _fakeNow = _fakeNow.AddSeconds(1);
        await DispatchAsync();
        Assert.Single(ProbeScheduleJob.ReceivedMailIdentifiers);
    }

    [Fact]
    public async Task AddedRow_PickedUpWithoutRestart()
    {
        await DispatchAsync();
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);

        // 新增：新行进入跟踪，一个周期后到期执行。
        InsertRow(9004, "* * * * * *", false, 2);
        _fakeNow = _fakeNow.AddSeconds(5);
        await DispatchAsync();
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);

        _fakeNow = _fakeNow.AddSeconds(1);
        await DispatchAsync();
        Assert.Equal(new[] { 2L }, ProbeScheduleJob.ReceivedMailIdentifiers);
    }

    [Fact]
    public async Task DeletedRow_DroppedFromSchedule()
    {
        InsertRow(9005, "* * * * * *", false, 3);
        await DispatchAsync();

        // 删除：行消失后调度移除，时间推进也不执行。
        _database.MainDb.Deleteable<GameTimeJobEntity>().Where(row => row.Id == 9005).ExecuteCommand();
        _fakeNow = _fakeNow.AddSeconds(10);
        await DispatchAsync();

        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);
    }

    [Fact]
    public async Task UnresolvableName_DoesNotExecuteAndDoesNotSpin()
    {
        InsertRow(9006, "* * * * * *", false, 4, "missing");

        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();

        // 解析失败不执行、不抛错（告警路径）；后续扫描 NextRun 已推进，不再是每轮到期。
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);
    }

    [Fact]
    public async Task ConcurrentApplications_KeepPersistedIdentityAndMailIndependent()
    {
        InsertRow(9010, "* * * * * *", false, 71);
        InsertRow(9011, "* * * * * *", false, 72, applicationId: 102, userId: 202);
        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        Assert.Equal(new[] { 71L, 72L }, ProbeScheduleJob.ReceivedMailIdentifiers.OrderBy(id => id));
        Assert.Contains(new ApplicationExecutionContext(101, 201, 71) { JobId = 9010, InstructionVersion = 1 }, _executions);
        Assert.Contains(new ApplicationExecutionContext(102, 202, 72) { JobId = 9011, InstructionVersion = 1 }, _executions);
        Assert.Null(ApplicationExecutionContext.Current);
        Assert.Equal(2, CountRows());
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("send-action")]
    [InlineData("schedule-action")]
    [InlineData("disabled")]
    [InlineData("deleted")]
    [InlineData("missing-creator")]
    [InlineData("mail")]
    public async Task RevokedOrInvalidDueTask_DoesNotExecuteOrDeleteOneShot(string invalid)
    {
        InsertRow(9012, "* * * * * *", true, 73);
        await DispatchAsync();
        if (invalid == "membership")
        {
            _database.MainDb.Deleteable<ApplicationMemberEntity>().Where(row => row.UserId == 201).ExecuteCommand();
        }

        if (invalid == "send-action")
        {
            _database.MainDb.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == 301 && row.MenuId == 401).ExecuteCommand();
        }

        if (invalid == "schedule-action")
        {
            _database.MainDb.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == 301 && row.MenuId == 402).ExecuteCommand();
        }

        if (invalid == "disabled")
        {
            _database.MainDb.Updateable<UserEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 201).ExecuteCommand();
        }

        if (invalid == "deleted")
        {
            _database.MainDb.Deleteable<UserEntity>().Where(row => row.Id == 201).ExecuteCommand();
        }

        if (invalid == "mail")
        {
            _database.MainDb.Updateable<GameMailEntity>().SetColumns(row => row.ApplicationId == 102).Where(row => row.Id == 73).ExecuteCommand();
        }

        if (invalid == "missing-creator")
        {
            _database.MainDb.Updateable<GameTimeJobEntity>().SetColumns(row => new GameTimeJobEntity { CreatedId = null, SubmittedBy = null }).Where(row => row.Id == 9012).ExecuteCommand();
        }

        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        _fakeNow = _fakeNow.AddSeconds(2);
        await DispatchAsync();
        Assert.Empty(_executions);
        Assert.Empty(ProbeScheduleJob.ReceivedMailIdentifiers);
        Assert.Equal(1, CountRows());
        Assert.Equal(GameMailStatus.Draft, _database.MainDb.Queryable<GameMailEntity>().Single(row => row.Id == 73).Status);
    }

    private Task DispatchAsync()
    {
        return _dispatcher.ExecuteAsync(new JobExecutingContext(), CancellationToken.None);
    }

    private void InsertRow(long rowId, string cron, bool isOnce, long mailId, string name = "probe", long applicationId = 101, long userId = 201)
    {
        _database.MainDb.Insertable(new GameMailEntity { Id = mailId, ApplicationId = applicationId, CreatedId = userId, Status = GameMailStatus.Draft, Title = "job-mail", SubTitle = "sub", Body = "body", PlayerIdListJson = "[]", AttachmentsJson = "[]", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
        _database.MainDb.Insertable(new GameTimeJobEntity
        {
            Id = rowId,
            ApplicationId = applicationId,
            CreatedId = userId, SubmittedBy = userId, InstructionVersion = 1,
            Name = name,
            Description = $"业务定时任务 {rowId}",
            Cron = cron,
            IsOnce = isOnce,
            MailId = mailId,
            Source = "Manual",
            IsEnabled = true,
            IsDeleted = false
        }).ExecuteCommand();
    }

    private void UpdateRowCron(long rowId, string cron)
    {
        _database.MainDb.Updateable<GameTimeJobEntity>()
            .SetColumns(row => row.Cron == cron)
            .Where(row => row.Id == rowId)
            .ExecuteCommand();
    }

    private int CountRows()
    {
        return _database.MainDb.Queryable<GameTimeJobEntity>().Count();
    }

    /// <summary>在异步交错点两侧记录完整执行上下文，不替代产品权限判定。</summary>
    private sealed class ProbeScheduleJob : IScheduleJob
    {
        public static readonly ConcurrentQueue<long> ReceivedMailIdentifiers = new();
        private readonly ConcurrentQueue<ApplicationExecutionContext> _executions;

        public ProbeScheduleJob(ConcurrentQueue<ApplicationExecutionContext> executions)
        {
            _executions = executions;
        }

        public async Task<Task> ExecuteAsync(CancellationToken cancellationToken)
        {
            var execution = ApplicationExecutionContext.Current!;
            await Task.Yield();
            Assert.Equal(execution, ApplicationExecutionContext.Current);
            _executions.Enqueue(execution);
            ReceivedMailIdentifiers.Enqueue(execution.MailId);
            return Task.CompletedTask;
        }

        public Task ExecuteAsync(JobExecutingContext context, CancellationToken stoppingToken)
        {
            return ExecuteAsync(stoppingToken);
        }
    }
}