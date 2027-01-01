using System.Net;
using System.Collections.Concurrent;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using System.Text;
using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Platform.Job;

/// <summary>
/// 草稿邮件经 Fulfillment 投递后变 Sent；任务上下文绑定应用、账号与邮件，非草稿不复投。
/// </summary>
[Collection(nameof(GameTimeJobDispatchJobTests))]
public sealed class GameMailDeliveryJobTests : IDisposable
{
    private readonly ClientApiTestDb _database = new();
    private readonly TestRecordingCache _cache = new();
    private readonly ServiceProvider _provider;
    private readonly CapturingHttpMessageHandler _httpHandler = new();

    public GameMailDeliveryJobTests()
    {
        _database.InitBusinessTables(typeof(GameMailEntity), typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GameTimeJobEntity));
        ApplicationJobTestIdentity.Seed(_database);
        SeedArea(91);
        _database.SeedPlayer(701, 801, 91);
        SeedArea(92);
        _database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.ApplicationId == 102).Where(row => row.Id == 92).ExecuteCommand();
        _database.SeedPlayer(702, 801, 92);
        GameTimeJobDispatchJob.ResetTrackingForTests();

        var services = new ServiceCollection();
        ApplicationJobTestIdentity.RegisterDatabase(services, _database);
        services.AddSingleton<GameFrameX.Core.Extension.Cache.ICache>(_cache);
        services.AddSingleton<IOptions<CacheOptions>>(Options.Create(new CacheOptions()));
        services.AddSingleton<SystemCacheService>();
        services.AddSingleton(new HttpClient(_httpHandler, false));
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<GameMailDeliveryJob>>(NullLogger<GameMailDeliveryJob>.Instance);
        services.AddTransient<GameMailDeliveryJob>();
        _provider = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        GameTimeJobDispatchJob.ResetRuntimeHooksForTests();
        GameTimeJobDispatchJob.ResetTrackingForTests();
        _provider.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task DraftMail_SendsViaFulfillment_AndBecomesSent()
    {
        InsertMail(601, GameMailStatus.Draft, false, "[\"701\"]");
        using (var scope = _provider.CreateScope())
        {
            var task = BuildTask(scope.ServiceProvider);
            using (var execution = new ApplicationExecutionContext(101, 201, 601).Enter())
            {
                var innerTask = await task.ExecuteAsync(CancellationToken.None);
                await innerTask!;

                var mail = _database.MainDb.Queryable<GameMailEntity>().Single(u => u.Id == 601);
                Assert.Equal(101, mail.ApplicationId);
                Assert.Equal(201, mail.CreatedId);
                Assert.Equal(601, ApplicationExecutionContext.Current!.MailId);
                Assert.Equal(GameMailStatus.Sent, mail.Status);
                // Fulfillment 请求真实发出，载荷为 post_mail 的 PostMailRequest。
                var request = Assert.Single(_httpHandler.Requests);
                Assert.Equal("http://127.0.0.1:21991/game/api/post_mail", request.RequestUri!.ToString());
                Assert.Contains("\"Title\":\"GameMailDeliveryJob 正向测试\"", request.Body!, StringComparison.Ordinal);
                var payload = JsonHelper.Deserialize<PostMailRequest>(request.Body!);
                Assert.Equal(new[] { 701L }, payload.Players);
                Assert.Equal("body", payload.Content);
                Assert.False(payload.PostType);
                var replay = await task.ExecuteAsync(CancellationToken.None);
                if (replay != null)
                {
                    await replay;
                }

                Assert.Single(_httpHandler.Requests);
            }
        }
    }

    [Fact]
    public async Task AllPost_ContainsOnlyPlayersInTheSelectedApplicationArea()
    {
        InsertMail(606, GameMailStatus.Draft, true, "[]");
        using (var scope = _provider.CreateScope())
        {
            using (var execution = new ApplicationExecutionContext(101, 201, 606).Enter())
            {
                var inner = await BuildTask(scope.ServiceProvider).ExecuteAsync(CancellationToken.None);
                if (inner != null)
                {
                    await inner;
                }

                var payload = JsonHelper.Deserialize<PostMailRequest>(Assert.Single(_httpHandler.Requests).Body!);
                Assert.True(payload.PostType);
                Assert.Equal(new[] { 701L }, payload.Players);
                Assert.Equal(GameMailStatus.Sent, _database.MainDb.Queryable<GameMailEntity>().Single(row => row.Id == 606).Status);
            }
        }
    }

    [Fact]
    public async Task Dispatcher_DeliversBothApplicationsAndDeletesSuccessfulOneShots()
    {
        InsertMail(607, GameMailStatus.Draft, false, "[\"701\"]");
        InsertMail(608, GameMailStatus.Draft, false, "[\"702\"]");
        _database.MainDb.Updateable<GameMailEntity>().SetColumns(row => new GameMailEntity { ApplicationId = 102, CreatedId = 202, AreaId = 92, Title = "scheduled-b" }).Where(row => row.Id == 608).ExecuteCommand();
        foreach (var mailId in new[] { 607L, 608L })
        {
            _database.MainDb.Insertable(new GameTimeJobEntity
            {
                Id = mailId + 1000, InstructionVersion = 1, SubmittedBy = mailId == 607 ? 201 : 202, ApplicationId = mailId == 607 ? 101 : 102, CreatedId = mailId == 607 ? 201 : 202,
                Name = "mail", Description = "scheduled-mail", Cron = "* * * * * *", IsOnce = true,
                MailId = mailId, Source = "Manual", IsEnabled = true, IsDeleted = false
            }).ExecuteCommand();
        }

        var now = new DateTime(2026, 12, 12, 12, 0, 0);
        GameTimeJobDispatchJob.Clock = () => now;
        GameTimeJobDispatchJob.BusinessJobTypeResolver = name => name == "mail" ? typeof(GameMailDeliveryJob) : null;
        var provider = _provider;
        var logger = new ApplicationJobTestLogger<GameTimeJobDispatchJob>();
        var dispatcher = new GameTimeJobDispatchJob(provider.GetRequiredService<IServiceScopeFactory>(), logger);
        await dispatcher.ExecuteAsync(new GameFrameX.Core.Job.JobExecutingContext(), CancellationToken.None);
        Assert.Empty(_httpHandler.Requests);
        now = now.AddSeconds(2);
        await dispatcher.ExecuteAsync(new GameFrameX.Core.Job.JobExecutingContext(), CancellationToken.None);
        Assert.True(logger.Errors.IsEmpty, string.Join(Environment.NewLine, logger.Errors));
        Assert.Equal(2, _httpHandler.Requests.Count);
        Assert.Empty(_database.MainDb.Queryable<GameTimeJobEntity>().ToList());
        Assert.All(_database.MainDb.Queryable<GameMailEntity>().ToList(), row => Assert.Equal(GameMailStatus.Sent, row.Status));
        Assert.Contains(_httpHandler.Requests, request => JsonHelper.Deserialize<PostMailRequest>(request.Body!).Players.SequenceEqual(new[] { 701L }));
        Assert.Contains(_httpHandler.Requests, request => JsonHelper.Deserialize<PostMailRequest>(request.Body!).Players.SequenceEqual(new[] { 702L }));
        now = now.AddSeconds(5);
        await dispatcher.ExecuteAsync(new GameFrameX.Core.Job.JobExecutingContext(), CancellationToken.None);
        Assert.Equal(2, _httpHandler.Requests.Count);
        Assert.Null(ApplicationExecutionContext.Current);
    }

    [Fact]
    public async Task SentMail_ReturnsWithoutSending()
    {
        InsertMail(602, GameMailStatus.Sent, false, "[]");
        using (var scope = _provider.CreateScope())
        {
            var task = BuildTask(scope.ServiceProvider);
            using (var execution = new ApplicationExecutionContext(101, 201, 602).Enter())
            {
                var innerTask = await task.ExecuteAsync(CancellationToken.None);
                if (innerTask != null)
                {
                    await innerTask;
                }

                Assert.Empty(_httpHandler.Requests);
                Assert.Equal(GameMailStatus.Sent, _database.MainDb.Queryable<GameMailEntity>().Single(u => u.Id == 602).Status);
                Assert.Equal(602, ApplicationExecutionContext.Current!.MailId);
            }
        }
    }

    [Fact]
    public async Task ZeroMailId_ReturnsImmediately()
    {
        using (var scope = _provider.CreateScope())
        {
            var task = BuildTask(scope.ServiceProvider);
            using (var execution = new ApplicationExecutionContext(101, 201, 0).Enter())
            {
                var innerTask = await task.ExecuteAsync(CancellationToken.None);

                await innerTask!;
                Assert.Empty(_httpHandler.Requests);
            }
        }
    }

    [Fact]
    public async Task MissingExecutionContext_RejectsWithoutHttp()
    {
        using (var scope = _provider.CreateScope())
        {
            var error = await Assert.ThrowsAsync<BusinessException>(() => BuildTask(scope.ServiceProvider).ExecuteAsync(CancellationToken.None));
            Assert.Equal(403, error.HttpStatusCode);
            Assert.Empty(_httpHandler.Requests);
        }
    }

    [Theory]
    [InlineData("membership", 404)]
    [InlineData("action", 403)]
    [InlineData("disabled", 403)]
    [InlineData("deleted", 403)]
    [InlineData("missing-account", 403)]
    [InlineData("mail", 404)]
    [InlineData("area", 404)]
    [InlineData("recipient", 404)]
    public async Task InvalidExecution_LeavesDraftAndMakesNoHttpRequest(string invalid, int status)
    {
        using (var scope = _provider.CreateScope())
        {
            InsertMail(603, GameMailStatus.Draft, false, invalid == "recipient" ? "[\"701\",\"702\"]" : "[]");
            if (invalid == "membership")
            {
                _database.MainDb.Deleteable<ApplicationMemberEntity>().Where(row => row.UserId == 201).ExecuteCommand();
            }

            if (invalid == "action")
            {
                _database.MainDb.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == 301 && row.MenuId == 401).ExecuteCommand();
            }

            if (invalid == "disabled")
            {
                _database.MainDb.Updateable<UserEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 201).ExecuteCommand();
            }

            if (invalid == "deleted")
            {
                _database.MainDb.Updateable<UserEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == 201).ExecuteCommand();
            }

            if (invalid == "missing-account")
            {
                _database.MainDb.Deleteable<UserEntity>().Where(row => row.Id == 201).ExecuteCommand();
            }

            if (invalid == "mail")
            {
                _database.MainDb.Updateable<GameMailEntity>().SetColumns(row => row.ApplicationId == 102).Where(row => row.Id == 603).ExecuteCommand();
            }

            if (invalid == "area")
            {
                _database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.ApplicationId == 102).Where(row => row.Id == 91).ExecuteCommand();
            }

            using (var execution = new ApplicationExecutionContext(101, 201, 603).Enter())
            {
                var error = await Assert.ThrowsAsync<BusinessException>(() => BuildTask(scope.ServiceProvider).ExecuteAsync(CancellationToken.None));
                Assert.Equal(status, error.HttpStatusCode);
                Assert.Empty(_httpHandler.Requests);
                Assert.Equal(GameMailStatus.Draft, _database.MainDb.Queryable<GameMailEntity>().Single(row => row.Id == 603).Status);
            }
        }
    }

    [Fact]
    public async Task ConcurrentApplications_KeepMailAndExecutionIndependent()
    {
        InsertMail(604, GameMailStatus.Draft, false, "[\"701\"]");
        InsertMail(605, GameMailStatus.Draft, false, "[\"702\"]");
        _database.MainDb.Updateable<GameMailEntity>().SetColumns(row => new GameMailEntity { ApplicationId = 102, CreatedId = 202, AreaId = 92, Title = "application-b" }).Where(row => row.Id == 605).ExecuteCommand();
        await Task.WhenAll(Send(101, 201, 604), Send(102, 202, 605));
        Assert.Null(ApplicationExecutionContext.Current);
        Assert.Equal(2, _httpHandler.Requests.Count);
        Assert.Single(_httpHandler.Requests, row => row.Body!.Contains("application-b", StringComparison.Ordinal));
        Assert.Single(_httpHandler.Requests, row => row.Body!.Contains("GameMailDeliveryJob 正向测试", StringComparison.Ordinal));
        Assert.All(_database.MainDb.Queryable<GameMailEntity>().ToList(), row => Assert.Equal(GameMailStatus.Sent, row.Status));

        async Task Send(long applicationId, long userId, long mailId)
        {
            using (var scope = _provider.CreateScope())
            {
                using (var execution = new ApplicationExecutionContext(applicationId, userId, mailId).Enter())
                {
                    var inner = await BuildTask(scope.ServiceProvider).ExecuteAsync(CancellationToken.None);
                    if (inner != null)
                    {
                        await inner;
                    }

                    Assert.Equal(new ApplicationExecutionContext(applicationId, userId, mailId), ApplicationExecutionContext.Current);
                }
            }
        }
    }

    private static GameMailDeliveryJob BuildTask(IServiceProvider services)
    {
        return services.GetRequiredService<GameMailDeliveryJob>();
    }

    private void SeedArea(long areaId)
    {
        _database.MainDb.Insertable(new GameAreaEntity
        {
            Id = areaId,
            ApplicationId = 101,
            Name = $"GameMailDeliveryJobArea-{areaId}",
            ClassifyId = 1,
            IsEnabled = true,
            IsDeleted = false,
            ServerStatus = GameServerStatus.Online,
            HttpManageUrl = "http://127.0.0.1:21991",
            TcpSocketUrl = "tcp://127.0.0.1:21991:7000",
            WebSocketUrl = "ws://127.0.0.1:21991/ws",
            Capacity = 100,
            CurrentLoad = 1,
            CreationTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            LastMaintenanceTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ServerVersion = "1.0.0",
            ServerType = "Normal",
            LocalizationKey = "area_test",
            Language = GameLanguage.ChineseSimplified,
            AllowedPlayerProfile = "all",
            ServerEvents = "none",
            AccessControls = "public",
            ServerContainerId = "container",
            ServerParams = "{}",
            AppVersion = "1.0.0"
        }).ExecuteCommand();
    }

    private void InsertMail(long mailId, GameMailStatus status, bool isAllPost, string playerIdListJson)
    {
        _database.MainDb.Insertable(new GameMailEntity
        {
            Id = mailId,
            ApplicationId = 101,
            CreatedId = 201,
            AreaId = 91,
            PlayerIdListJson = playerIdListJson,
            IsAllPost = isAllPost,
            Title = "GameMailDeliveryJob 正向测试",
            SubTitle = "sub",
            Body = "body",
            AttachmentsJson = "[]",
            Status = status,
            ExpirationTime = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds(),
            MailType = GameMailType.SystemMail,
            IsEnabled = true,
            IsDeleted = false
        }).ExecuteCommand();
    }

    /// <summary>
    /// 捕获请求并返回 Foundation 成功信封（HttpJsonResultData，code=0）。
    /// </summary>
    private sealed class CapturingHttpMessageHandler : HttpMessageHandler
    {
        public ConcurrentQueue<CapturedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            await Task.Yield();
            Requests.Enqueue(new CapturedRequest(request.RequestUri, body));
            var envelope = HttpJsonResultData<string>.Success(JsonHelper.Serialize(new PostMailResponse()));
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonHelper.Serialize(envelope), Encoding.UTF8, "application/json")
            };
            return response;
        }
    }

    /// <summary>
    /// 捕获的 HTTP 请求（测试断言用；C# 元组语法在后端禁用）。
    /// </summary>
    private sealed record CapturedRequest(Uri? RequestUri, string? Body);
}