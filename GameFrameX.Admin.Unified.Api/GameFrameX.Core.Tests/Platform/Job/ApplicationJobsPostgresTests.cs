using System.Collections.Concurrent;
using System.Net;
using System.Text;
using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob.Dto;
using Microsoft.AspNetCore.Http;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Job;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Platform.Job;

/// <summary>真实 PostgreSQL 与生产数据库生命周期下的并行派发、投递和执行前撤权回归。</summary>
[Collection(nameof(GameTimeJobDispatchJobTests))]
public sealed class ApplicationJobsPostgresTests
{
    private const long UserA = ApplicationJobTestIdentity.UserA;
    private const long UserB = ApplicationJobTestIdentity.UserB;
    private const long SendButton = ApplicationJobTestIdentity.SendMenu;
    private const long ScheduleButton = ApplicationJobTestIdentity.ScheduleMenu;

    [SkippableTheory]
    [InlineData("membership", 404)]
    [InlineData("send", 403)]
    [InlineData("schedule", 403)]
    public async Task SingletonScope_ConcurrentDeliveryThenRevocation_KeepsApplicationsIndependent(string revocation, int expectedStatus)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason, "c411_jobs_real"), reason);
        using (var database = new AuthorizationPipelineDatabase(postgres!))
        {
            var db = database.Db;
            Assert.IsType<SqlSugarScope>(db);
            Assert.Equal(DbType.PostgreSQL, db.CurrentConnectionConfig.DbType);
            db.CodeFirst.InitTables(typeof(GameMailEntity), typeof(GameAreaEntity), typeof(GameRoleEntity), typeof(GameTimeJobEntity));
            await database.SeedBusinessUserAsync(UserA, "pg-job-a");
            await database.SeedBusinessUserAsync(UserB, "pg-job-b");
            var appA = await database.SeedApplicationAsync("pg-job-a");
            var appB = await database.SeedApplicationAsync("pg-job-b");
            await database.SeedButtonAsync(SendButton, "pg-job:send");
            await database.SeedButtonAsync(ScheduleButton, "pg-job:schedule");
            var roleA = await database.SeedRoleAsync("PG_JOB_A", RoleUsageEnum.ApplicationTemplate, false, SendButton, ScheduleButton);
            var roleB = await database.SeedRoleAsync("PG_JOB_B", RoleUsageEnum.ApplicationTemplate, false, SendButton, ScheduleButton);
            await database.SeedMembershipAsync(appA, UserA, roleA);
            await database.SeedMembershipAsync(appB, UserB, roleB);
            async Task BindAsync(string route, long button)
            {
                var normalized = ApiEndpointIdentity.NormalizeRoutePath(route);
                var endpoint = await db.Queryable<GlobalApiEndpointEntity>().FirstAsync(row => row.HttpMethod == "POST" && row.RoutePath == normalized);
                if (endpoint == null)
                    { await InsertAsync(new GlobalApiEndpointEntity { Id = GameFrameX.Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId(), HttpMethod = "POST", RoutePath = normalized }); }
                await database.BindEndpointAsync("POST", normalized, button);
            }

            async Task SeedMailAndJobAsync(long mailId, long applicationId, long userId, long areaId, long recipient)
            {
                await InsertAsync(new GameMailEntity
                {
                    Id = mailId, ApplicationId = applicationId, CreatedId = userId, AreaId = areaId,
                    PlayerIdListJson = "[\"" + recipient + "\"]", Title = "mail-" + mailId, SubTitle = "subtitle", Body = "body-" + mailId,
                    AttachmentsJson = "[]", Status = GameMailStatus.Draft, MailType = GameMailType.SystemMail,
                    ExpirationTime = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds(),
                });
                await InsertAsync(new GameTimeJobEntity
                {
                    Id = mailId + 1000, ApplicationId = applicationId, CreatedId = userId, SubmittedBy = userId, InstructionVersion = 1, RowVersion = 0, MailId = mailId,
                    Name = nameof(GameMailDeliveryJob), Description = "mail-job-" + mailId, Source = "Manual", Cron = "* * * * * *", IsOnce = true,
                });
            }

            async Task InsertAsync<T>(T entity) where T : GameFrameX.Entity.Base.EntityBasic, new()
            {
                foreach (var property in typeof(T).GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)))
                    { if (property.GetValue(entity) == null) { property.SetValue(entity, string.Empty); } }
                entity.IsEnabled = true;
                entity.IsDeleted = false;
                await db.Insertable(entity).ExecuteCommandAsync();
            }

            await BindAsync("api/gameMail/send", SendButton);
            await BindAsync("api/gameTimeJob/add", ScheduleButton);
            await InsertAsync(new GameAreaEntity { Id = 91, ApplicationId = appA, Name = "area-a", HttpManageUrl = "http://application-a.test:21991" });
            await InsertAsync(new GameAreaEntity { Id = 92, ApplicationId = appB, Name = "area-b", HttpManageUrl = "http://application-b.test:21992" });
            await InsertAsync(new GameRoleEntity { Id = 701, AreaId = 91, UserId = 801, Name = "recipient-a" });
            await InsertAsync(new GameRoleEntity { Id = 702, AreaId = 92, UserId = 802, Name = "recipient-b" });
            await SeedMailAndJobAsync(601, appA, UserA, 91, 701);
            await SeedMailAndJobAsync(602, appB, UserB, 92, 702);

            using (var handler = new OverlappingMailHandler())
            {
                var logger = new ApplicationJobTestLogger<GameTimeJobDispatchJob>();
                var services = new ServiceCollection();
                // 与产品相同：同一 SqlSugarScope 单例，仓储随作业 scope 创建；不按 scope 新建数据库对象。
                services.AddSingleton<ISqlSugarClient>(db);
                services.AddScoped(typeof(SqlSugarRepository<>));
                services.AddSingleton<GameFrameX.Core.Extension.Cache.ICache>(new TestRecordingCache());
                services.AddSingleton<IOptions<CacheOptions>>(Options.Create(new CacheOptions()));
                services.AddSingleton<SystemCacheService>();
                services.AddHttpClient(Options.DefaultName).ConfigurePrimaryHttpMessageHandler(() => handler);
                services.AddSingleton<ILogger<GameMailDeliveryJob>>(NullLogger<GameMailDeliveryJob>.Instance);
                services.AddScoped<GameMailDeliveryJob>();
                using (var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }))
                {
                    using (var firstScope = provider.CreateScope())
                    { using (var secondScope = provider.CreateScope())
                    {
                        Assert.Same(db, firstScope.ServiceProvider.GetRequiredService<ISqlSugarClient>());
                        Assert.Same(db, secondScope.ServiceProvider.GetRequiredService<ISqlSugarClient>());
                        Assert.NotSame(firstScope.ServiceProvider.GetRequiredService<SqlSugarRepository<GameMailEntity>>(),
                            secondScope.ServiceProvider.GetRequiredService<SqlSugarRepository<GameMailEntity>>());
                    } }

                    var now = new DateTime(2026, 12, 12, 12, 0, 0);
                    GameTimeJobDispatchJob.ResetTrackingForTests();
                    GameTimeJobDispatchJob.Clock = () => now;
                    GameTimeJobDispatchJob.BusinessJobTypeResolver = name => name == nameof(GameMailDeliveryJob) ? typeof(GameMailDeliveryJob) : null;
                    try
                    {
                        var dispatcher = new GameTimeJobDispatchJob(provider.GetRequiredService<IServiceScopeFactory>(), logger);
                        await ScanAsync();
                        Assert.Empty(handler.Requests);
                        now = now.AddSeconds(2);
                        await ScanAsync();
                        Assert.True(logger.Errors.IsEmpty, string.Join(Environment.NewLine, logger.Errors));
                        Assert.Equal(2, handler.Requests.Count);
                        Assert.True(handler.FirstPairOverlapped);
                        await AssertMailAsync(601, appA, UserA, 91, GameMailStatus.Sent);
                        await AssertMailAsync(602, appB, UserB, 92, GameMailStatus.Sent);
                        Assert.Empty(await db.Queryable<GameTimeJobEntity>().ToListAsync());
                        AssertDelivery(601, appA, UserA, 701, "application-a.test");
                        AssertDelivery(602, appB, UserB, 702, "application-b.test");
                        now = now.AddSeconds(2);
                        await ScanAsync();
                        Assert.Equal(2, handler.Requests.Count);

                        // 新作业已被扫描，再撤权；消费者必须查实时权限，不能沿用首次扫描时的授权。
                        await SeedMailAndJobAsync(603, appA, UserA, 91, 701);
                        await SeedMailAndJobAsync(604, appB, UserB, 92, 702);
                        await ScanAsync();
                        if (revocation == "membership")
                            { await database.RevokeMembershipAsync(appA, UserA); }
                        else
                        {
                            var button = revocation == "send" ? SendButton : ScheduleButton;
                            await db.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == roleA && row.MenuId == button).ExecuteCommandAsync();
                        }
                        now = now.AddSeconds(2);
                        await ScanAsync();
                        var denied = Assert.IsType<BusinessException>(Assert.Single(logger.Errors));
                        Assert.Equal(expectedStatus, denied.HttpStatusCode);
                        Assert.Equal(3, handler.Requests.Count);
                        Assert.DoesNotContain(handler.Requests, request => request.Execution.MailId == 603);
                        AssertDelivery(604, appB, UserB, 702, "application-b.test");
                        await AssertMailAsync(603, appA, UserA, 91, GameMailStatus.Draft);
                        await AssertMailAsync(604, appB, UserB, 92, GameMailStatus.Sent);
                        var pending = Assert.Single(await db.Queryable<GameTimeJobEntity>().ToListAsync());
                        Assert.Equal(1603, pending.Id);
                        Assert.Equal(appA, pending.ApplicationId);
                        Assert.Equal(UserA, pending.CreatedId);
                        Assert.Equal(603, pending.MailId);
                        now = now.AddSeconds(2);
                        await ScanAsync();
                        Assert.Equal(3, handler.Requests.Count);
                        await AssertMailAsync(601, appA, UserA, 91, GameMailStatus.Sent);
                        await AssertMailAsync(602, appB, UserB, 92, GameMailStatus.Sent);
                        await AssertMailAsync(603, appA, UserA, 91, GameMailStatus.Draft);
                        Assert.True(await db.Queryable<GameTimeJobEntity>().AnyAsync(row => row.Id == 1603));

                        // A 原创建者 UserB 仍持完整权限。编辑者单独授权，过期或撤权的指令均不得到达接收端。
                        await BindAsync("api/gameTimeJob/update", ScheduleButton);
                        await database.SeedMembershipAsync(appA, UserB, roleB);
                        const long editor = 7099;
                        await database.SeedBusinessUserAsync(editor, "mail-editor");
                        var editorRole = await database.SeedRoleAsync("MAIL_EDITOR", RoleUsageEnum.ApplicationTemplate, false, ScheduleButton, SendButton);
                        await database.SeedMembershipAsync(appA, editor, editorRole);
                        await SeedMailAndJobAsync(605, appA, UserB, 91, 701);
                        var contextAccessor = new HttpContextAccessor();
                        var previous = contextAccessor.HttpContext;
                        try
                        {
                            ReadServiceTestAuthorization.Enter("api/gameTimeJob/update", editor, appA);
                            var jobs = new GameTimeJobService(new SqlSugarRepository<GameTimeJobEntity>(db));
                            await jobs.UpdateAsync(new UpdateGameTimeJobEntityRequest { Id = 1605, MailId = 605,
                                Name = nameof(GameMailDeliveryJob), Cron = "* * * * * *", IsOnce = true, RowVersion = 0 });
                        }
                        finally { contextAccessor.HttpContext = previous; }
                        var edited = await db.Queryable<GameTimeJobEntity>().InSingleAsync(1605);
                        Assert.Equal(UserB, edited.CreatedId);
                        Assert.Equal(editor, edited.SubmittedBy);
                        Assert.Equal(2, edited.InstructionVersion);
                        async Task Deliver(long actor, long mail, long version)
                        {
                            using (var scope = provider.CreateScope())
                            {
                                using (var execution = new ApplicationExecutionContext(appA, actor, mail) { JobId = mail + 1000, InstructionVersion = version }.Enter())
                                {
                                    await (await scope.ServiceProvider.GetRequiredService<GameMailDeliveryJob>().ExecuteAsync(CancellationToken.None));
                                }
                            }
                        }
                        await Assert.ThrowsAsync<BusinessException>(() => Deliver(UserB, 605, 1));
                        Assert.Equal(3, handler.Requests.Count);
                        await db.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == editorRole && row.MenuId == SendButton).ExecuteCommandAsync();
                        await Assert.ThrowsAsync<BusinessException>(() => Deliver(editor, 605, 2));
                        Assert.Equal(3, handler.Requests.Count);
                        await AssertMailAsync(605, appA, UserB, 91, GameMailStatus.Draft);
                        await SeedMailAndJobAsync(606, appA, 0, 91, 701);
                        await db.Updateable<GameTimeJobEntity>().SetColumns(row => new GameTimeJobEntity { SubmittedBy = null, CreatedId = 0, Source = "System" })
                            .Where(row => row.Id == 1606).ExecuteCommandAsync();
                        await Deliver(0, 606, 1);
                        Assert.Equal(4, handler.Requests.Count);
                        await AssertMailAsync(606, appA, 0, 91, GameMailStatus.Sent);

                        // 合成 V2 已升级行：来源仍是系统，实际编辑者未知。运行时守卫在迁移前同样拒绝认领。
                        await SeedMailAndJobAsync(607, appA, 0, 91, 701);
                        await db.Updateable<GameTimeJobEntity>().SetColumns(row => new GameTimeJobEntity
                            { SubmittedBy = null, CreatedId = 0, UpdatedId = 0, Source = "System", UpdateCount = 1 })
                            .Where(row => row.Id == 1607).ExecuteCommandAsync();
                        await Assert.ThrowsAsync<BusinessException>(() => Deliver(0, 607, 1));
                        await AssertMailAsync(607, appA, 0, 91, GameMailStatus.Draft);
                        Assert.Equal(4, handler.Requests.Count);

                        // 在此独立 PG 库把新合成的三行还原为旧表结构，再用生产迁移与到期扫描逐单核验。
                        foreach (var id in new long[] { 608, 609, 610 }) { await SeedMailAndJobAsync(id, appA, 0, 91, 701); }
                        await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET source='System', updated_id=0, update_time=0, update_count=0 WHERE id BETWEEN 1608 AND 1610");
                        await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET updated_id=@editor, update_count=1 WHERE id=1609", new { editor });
                        await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET update_count=1 WHERE id=1610");
                        await db.Ado.ExecuteCommandAsync("ALTER TABLE game_time_job_entity DROP COLUMN submitted_by, DROP COLUMN instruction_version");
                        var upgrade = new GameFrameX.Core.SqlSugar.OwnershipMigration.OwnershipMigrationSchema();
                        upgrade.Prepare(db);
                        upgrade.Prepare(db);
                        var reconstructed = await db.Queryable<GameTimeJobEntity>().Where(row => row.Id >= 1608 && row.Id <= 1610).OrderBy(row => row.Id).ToListAsync();
                        Assert.Equal(new long?[] { null, editor, null }, reconstructed.Select(row => row.SubmittedBy));
                        Assert.Equal(new long?[] { 1, 2, 0 }, reconstructed.Select(row => (long?)row.InstructionVersion));
                        await ScanAsync();
                        now = now.AddSeconds(2);
                        await ScanAsync();
                        await AssertMailAsync(608, appA, 0, 91, GameMailStatus.Sent);
                        await AssertMailAsync(609, appA, 0, 91, GameMailStatus.Draft);
                        await AssertMailAsync(610, appA, 0, 91, GameMailStatus.Draft);
                        Assert.Single(handler.Requests, req => req.Execution.MailId == 608);
                        Assert.DoesNotContain(handler.Requests, req => req.Execution.MailId == 609 || req.Execution.MailId == 610);
                        Assert.True(await db.Queryable<GameTimeJobEntity>().AnyAsync(row => row.Id == 1610 && row.InstructionVersion == 0));

                        if (revocation == "send")
                        {
                            // 可追溯编辑者恢复发信权后，到期扫描按其当前权限投递。
                            await db.Insertable(new RoleMenuEntity { Id = 986120, RoleId = editorRole, MenuId = SendButton }).ExecuteCommandAsync();
                            now = now.AddSeconds(2);
                            await ScanAsync();
                            await AssertMailAsync(609, appA, 0, 91, GameMailStatus.Sent);
                            Assert.Single(handler.Requests, req => req.Execution.MailId == 609);

                            // 独立合成缺列变体：保留三条已到期的旧指令和草稿，捕获整表快照验证 Prepare 完全只读。
                            foreach (var id in new long[] { 611, 612, 613 }) { await SeedMailAndJobAsync(id, appA, 0, 91, 701); }
                            await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET source='System', updated_id=0, update_time=0, update_count=0 WHERE id BETWEEN 1611 AND 1613");
                            await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET updated_id=@editor, update_count=1 WHERE id=1612", new { editor });
                            await db.Ado.ExecuteCommandAsync("UPDATE game_time_job_entity SET update_count=1 WHERE id=1613");
                            await ScanAsync();
                            await db.Ado.ExecuteCommandAsync("ALTER TABLE game_time_job_entity DROP COLUMN submitted_by, DROP COLUMN instruction_version, DROP COLUMN update_time");
                            var count = db.Ado.GetLong("SELECT count(*) FROM game_time_job_entity");
                            const string snapshot = "SELECT jsonb_agg(to_jsonb(t) ORDER BY id)::text FROM game_time_job_entity t";
                            var before = db.Ado.GetString(snapshot);
                            var requests = handler.Requests.Count;
                            for (var attempt = 0; attempt < 2; attempt++)
                            {
                                var diff = Assert.Single(upgrade.Prepare(db).Differences);
                                Assert.True(diff.Blocking);
                                Assert.Equal("game_time_job_entity", diff.Table);
                                Assert.Equal("update_time", diff.Key);
                                Assert.Equal("SCHEDULE_EVIDENCE_COLUMNS_MISSING", diff.Code);
                                Assert.Contains($"影响任务行数={count}。", diff.Detail);
                                Assert.Equal(before, db.Ado.GetString(snapshot));
                            }
                            now = now.AddSeconds(2);
                            await ScanAsync();
                            Assert.Equal(before, db.Ado.GetString(snapshot));
                            Assert.Equal(requests, handler.Requests.Count);
                            foreach (var id in new long[] { 611, 612, 613 }) { await AssertMailAsync(id, appA, 0, 91, GameMailStatus.Draft); }
                        }

                        async Task ScanAsync()
                        {
                            await dispatcher.ExecuteAsync(new JobExecutingContext(), CancellationToken.None);
                            Assert.Null(ApplicationExecutionContext.Current);
                        }
                    }
                    finally
                    {
                        GameTimeJobDispatchJob.ResetRuntimeHooksForTests();
                        GameTimeJobDispatchJob.ResetTrackingForTests();
                    }


                    async Task AssertMailAsync(long mailId, long applicationId, long userId, long areaId, GameMailStatus status)
                    {
                        var mail = await db.Queryable<GameMailEntity>().SingleAsync(row => row.Id == mailId);
                        Assert.Equal(applicationId, mail.ApplicationId);
                        Assert.Equal(userId, mail.CreatedId);
                        Assert.Equal(areaId, mail.AreaId);
                        Assert.Equal(status, mail.Status);
                        Assert.Equal("mail-" + mailId, mail.Title);
                    }

                    void AssertDelivery(long mailId, long applicationId, long userId, long recipient, string host)
                    {
                        var request = Assert.Single(handler.Requests, item => item.Execution.MailId == mailId);
                        Assert.Equal(new ApplicationExecutionContext(applicationId, userId, mailId) { JobId = mailId + 1000, InstructionVersion = 1 }, request.Execution);
                        Assert.Equal(host, request.Uri.Host);
                        Assert.Equal("/game/api/post_mail", request.Uri.AbsolutePath);
                        var payload = JsonHelper.Deserialize<PostMailRequest>(request.Body);
                        Assert.Equal(new[] { recipient }, payload.Roles);
                        Assert.Equal("mail-" + mailId, payload.Title);
                        Assert.Equal("body-" + mailId, payload.Content);
                    }
                }
            }
        }
    }

    /// <summary>只在内存返回成功信封；前两次请求相互等待，禁止串行执行也通过并发断言。</summary>
    private sealed class OverlappingMailHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource<bool> _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        internal ConcurrentQueue<CapturedMail> Requests { get; } = new();
        internal bool FirstPairOverlapped => _firstPair.Task.IsCompletedSuccessfully;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var execution = ApplicationExecutionContext.Current;
            Assert.NotNull(execution);
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Enqueue(new CapturedMail(request.RequestUri!, body, execution!));
            var arrival = Interlocked.Increment(ref _arrivals);
            if (arrival == 2) { _firstPair.TrySetResult(true); }
            if (arrival <= 2) { await _firstPair.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken); }
            Assert.Equal(execution, ApplicationExecutionContext.Current);
            var envelope = HttpJsonResultData<string>.Success(JsonHelper.Serialize(new PostMailResponse()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonHelper.Serialize(envelope), Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed record CapturedMail(Uri Uri, string Body, ApplicationExecutionContext Execution);
}
