using GameFrameX.Application.Dashboard.GameHome;
using GameFrameX.Core.Job;
using Microsoft.Extensions.Logging;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;

namespace GameFrameX.Application.Platform.Job;

/// <summary>
/// 首页在线人数时序采样作业
/// <para>每 15 分钟逐个启用应用聚合其区服在线数，按应用和桶起点保存；未知历史样本不参与新数据覆盖。</para>
/// </summary>
[JobDetail("job_homeOnlineSample", Description = "首页在线人数时序采样", GroupName = "default", Concurrent = false)]
[PeriodSeconds(900, TriggerId = "trigger_homeOnlineSample", Description = "首页在线人数时序采样", RunOnStart = true)]
public class GameHomeOnlineSampleJob : IJob
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<GameHomeOnlineSampleJob> _logger;

    public GameHomeOnlineSampleJob(IServiceScopeFactory scopeFactory, ILogger<GameHomeOnlineSampleJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task ExecuteAsync(JobExecutingContext context, CancellationToken stoppingToken)
    {
        using (var serviceScope = _scopeFactory.CreateScope())
        {
            var database = serviceScope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var httpClientFactory = serviceScope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
            var bucketTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 900 * 900;
            var applicationIds = await database.Queryable<GameFrameX.Entity.Business.ApplicationEntity>()
                .Where(application => application.IsEnabled == true && application.IsDeleted == false)
                .Select(application => application.Id).ToListAsync(stoppingToken);
            foreach (var applicationId in applicationIds)
            {
                stoppingToken.ThrowIfCancellationRequested();
                var onlineCount = await GameHomeOnlineCounter.GetTotalOnlineAsync(database, httpClientFactory, applicationId);
                await UpsertSampleAsync(database, applicationId, bucketTime, onlineCount, stoppingToken);
            }
        }
    }

    /// <summary>
    /// 采样落表，以应用和桶起点共同定位，避免多个应用覆盖同一时刻的样本。
    /// 用普通 Insertable/Updateable 而非 DiffLog 变体（lesson：2026-07-13-sqlsugar-insertwithdifflog-prefix-loss）。
    /// </summary>
    private static async Task UpsertSampleAsync(ISqlSugarClient mainDb, long applicationId, long bucketTime, int onlineCount, CancellationToken stoppingToken)
    {
        var existing = await mainDb.Queryable<Entity.Business.Game.GameHomeOnlineSampleEntity>()
                                     .Where(u => u.ApplicationId == applicationId && u.SampleTime == bucketTime)
                                     .FirstAsync(stoppingToken);
        if (existing != null)
        {
            existing.OnlineCount = onlineCount;
            await mainDb.Updateable(existing).ExecuteCommandAsync(stoppingToken);
            return;
        }

        await mainDb.Insertable(new Entity.Business.Game.GameHomeOnlineSampleEntity
        {
            ApplicationId = applicationId,
            SampleTime = bucketTime,
            OnlineCount = onlineCount,
        }).ExecuteCommandAsync(stoppingToken);
    }
}
