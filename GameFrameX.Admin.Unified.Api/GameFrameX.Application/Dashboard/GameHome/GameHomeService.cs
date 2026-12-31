using System.ComponentModel;
using GameFrameX.Application.Dashboard.GameHome.Dto;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;

using GameFrameX.Core.Service.Application;
using GameFrameX.Application.GmCenter;
namespace GameFrameX.Application.Dashboard.GameHome;

/// <summary>
/// 游戏账号服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 111)]
public class GameHomeService : IAdminApiController
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISqlSugarClient _dbConnectionProvider;

    public GameHomeService(IHttpClientFactory httpClientFactory, ISqlSugarClient dbConnectionProvider)
    {
        _httpClientFactory = httpClientFactory;
        _dbConnectionProvider = dbConnectionProvider;
    }

    /// <summary>
    /// 获取在线玩家信息
    /// </summary>
    /// <returns></returns>
    [HttpPost("getOnline")]
    [ApiDescriptionSettings(Name = "GetOnline")]
    [DisplayName("获取在线玩家信息")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<HttpJsonResultData<GameHomeOnlineResponse>> GetOnlineAsync()
    {
        var mainDb = ResolveDb("首页在线人数");
        var applicationId = await ApplicationReadGuard.RequireAsync(mainDb, "api/gameHome/getOnline");
        var canRead = await OperationsReadAuthorization.CanReadAsync(mainDb, applicationId, "api/gameArea/page");
        var total = canRead ? await GameHomeOnlineCounter.GetTotalOnlineAsync(mainDb, _httpClientFactory, applicationId) : 0;
        return HttpJsonResultData<GameHomeOnlineResponse>.Success(new GameHomeOnlineResponse { OnlineCount = total, });
    }

    /// <summary>
    /// 首页运营驾驶舱仅读取当前应用，各订单、玩家与区服卡片分别检查来源模块读取权限。
    /// </summary>
    /// <returns>聚合计数结果</returns>
    [HttpPost("overview")]
    [ApiDescriptionSettings(Name = "Overview")]
    [DisplayName("首页运营驾驶舱聚合读数")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<HttpJsonResultData<GameHomeOverviewResponse>> OverviewAsync()
    {
        var mainDb = ResolveDb("首页运营驾驶舱聚合读数");
        var applicationId = await ApplicationReadGuard.RequireAsync(mainDb, "api/gameHome/overview");
        // 首页权不授予商业化或玩家读取权，各卡片按真实来源动作独立判断。
        var canReadOrders = await OperationsReadAuthorization.CanReadAsync(mainDb, applicationId, "api/gamePlayerOrder/page");
        var canReadPlayers = await OperationsReadAuthorization.CanReadAsync(mainDb, applicationId, "api/gameUser/page");
        var canReadAreas = await OperationsReadAuthorization.CanReadAsync(mainDb, applicationId, "api/gameArea/page");

        // 今日 0 点（服务器本地时区，运营视角）转 Unix 秒；CreatedTime 审计列为 Unix 秒，同为绝对时间可直接比较
        var todayStart = new DateTimeOffset(DateTime.Now.Date).ToUnixTimeSeconds();

        // 订单读数：今日订单数 + 待办细分（待发货/退款中为全量待办视角，不限下单日期）
        var orders = mainDb.Queryable<Entity.Business.Game.GamePlayerOrderEntity>()
            .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
            .Where(u => SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == u.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any());
        var todayOrderCount = canReadOrders ? await orders.Clone().Where(u => u.CreatedTime >= todayStart).CountAsync() : 0;
        var pendingShipmentCount = canReadOrders ? await orders.Clone().Where(u => u.Status == GamePlayerOrderStatusEnum.NotShipped).CountAsync() : 0;
        var refundingCount = canReadOrders ? await orders.Clone().Where(u => u.Status == GamePlayerOrderStatusEnum.InitiateRefund || u.Status == GamePlayerOrderStatusEnum.RefundAgreement).CountAsync() : 0;

        // 有效档案决定集合，保留的角色不能恢复停用玩家；新增时间取本应用建档时间。
        var profiles = mainDb.Queryable<Entity.Business.Game.GameAppPlayerProfileEntity>()
            .Where(u => u.ApplicationId == applicationId && u.IsDeleted == false)
            .Where(u => SqlFunc.Subqueryable<Entity.Business.Game.GameUserEntity>().Where(user => user.Id == u.UserId && user.IsDeleted == false).Any());
        var playerTotalCount = canReadPlayers ? await profiles.Clone().CountAsync() : 0;
        var playerTodayNewCount = canReadPlayers ? await profiles.Clone().Where(u => u.CreatedTime >= todayStart).CountAsync() : 0;

        var areaStatusCounts = await mainDb.Queryable<Entity.Business.Game.GameAreaEntity>()
            .Where(u => canReadAreas && u.ApplicationId == applicationId && u.IsDeleted == false)
            .GroupBy(u => u.ServerStatus)
            .Select(u => new { ServerStatus = u.ServerStatus, Count = SqlFunc.AggregateCount(u.Id), })
            .ToListAsync();
        var areaTotalCount = 0;
        var areaRunningCount = 0;
        var areaMaintenanceCount = 0;
        foreach (var row in areaStatusCounts)
        {
            areaTotalCount += row.Count;
            if (row.ServerStatus == GameServerStatus.Online)
            {
                areaRunningCount += row.Count;
            }
            else { if (row.ServerStatus == GameServerStatus.Maintenance)
            {
                areaMaintenanceCount += row.Count;
            } }
        }

        var onlineCount = canReadAreas ? await GameHomeOnlineCounter.GetTotalOnlineAsync(mainDb, _httpClientFactory, applicationId) : 0;

        return HttpJsonResultData<GameHomeOverviewResponse>.Success(new GameHomeOverviewResponse
        {
            OnlineCount = onlineCount,
            TodayOrderCount = todayOrderCount,
            PendingShipmentCount = pendingShipmentCount,
            RefundingCount = refundingCount,
            PlayerTotalCount = playerTotalCount,
            PlayerTodayNewCount = playerTodayNewCount,
            AreaTotalCount = areaTotalCount,
            AreaRunningCount = areaRunningCount,
            AreaMaintenanceCount = areaMaintenanceCount,
        });
    }

    /// <summary>
    /// 首页 24h 在线人数时序：最近 24 个整点桶回读采样表，桶内取最后一次采样，缺桶为 null
    /// </summary>
    /// <returns>趋势点列表（按桶时间升序，共 24 个点）</returns>
    [HttpPost("onlineTrend")]
    [ApiDescriptionSettings(Name = "OnlineTrend")]
    [DisplayName("首页 24h 在线人数时序")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<HttpJsonResultData<GameHomeOnlineTrendResponse>> OnlineTrendAsync()
    {
        var mainDb = ResolveDb("首页在线趋势");
        var applicationId = await ApplicationReadGuard.RequireAsync(mainDb, "api/gameHome/onlineTrend");
        var canReadAreas = await OperationsReadAuthorization.CanReadAsync(mainDb, applicationId, "api/gameArea/page");

        // 当前整点桶（Unix 秒整点值与时区无关）往前共 24 个桶，含当前进行中桶
        var currentBucket = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 3600 * 3600;
        var earliestBucket = currentBucket - 23 * 3600;

        // 一次回读窗口内全部采样，内存中按桶归并取每桶最后采样
        var samples = await mainDb.Queryable<Entity.Business.Game.GameHomeOnlineSampleEntity>()
                                    .Where(u => canReadAreas && u.ApplicationId == applicationId && u.IsDeleted == false)
                                    .Where(u => u.SampleTime >= earliestBucket && u.SampleTime < currentBucket + 3600)
                                    .OrderBy(u => u.SampleTime)
                                    .ToListAsync();
        var lastSampleByHour = new Dictionary<long, int>();
        foreach (var sample in samples)
        {
            // 15 分钟桶归并到所在整点桶：samples 已按时间升序，后写覆盖先写即「桶内取最后采样」
            var hourBucket = sample.SampleTime / 3600 * 3600;
            lastSampleByHour[hourBucket] = sample.OnlineCount;
        }

        var points = new List<GameHomeOnlineTrendPointResponse>();
        for (var bucket = earliestBucket; bucket <= currentBucket; bucket += 3600)
        {
            lastSampleByHour.TryGetValue(bucket, out var lastSample);
            points.Add(new GameHomeOnlineTrendPointResponse
            {
                BucketTime = bucket,
                OnlineCount = lastSampleByHour.ContainsKey(bucket) ? lastSample : null,
            });
        }

        return HttpJsonResultData<GameHomeOnlineTrendResponse>.Success(new GameHomeOnlineTrendResponse { Points = points, });
    }

    /// <summary>
    /// 解析主库连接。区服/订单/玩家/采样均为主库业务表，
    /// 返回明确业务错误而非让查询落到主库触发 42P01 裸 500（lesson：2026-07-11-superadminonly-coupling-d1016）。
    /// </summary>
    private ISqlSugarClient ResolveDb(string operationName)
    {
        var mainDb = _dbConnectionProvider;
        if (mainDb == null)
        {
            throw BusinessError.Oh(GameHomeErrorCode.DbUnavailable);
        }

        return mainDb;
    }
}
