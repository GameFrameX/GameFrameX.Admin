using GameFrameX.Core.Logging;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Idempotency;

namespace GameFrameX.Client.Api.Integrations.Advertisement;

/// <summary>
/// 广告奖励发放账本服务。
/// <para>统一执行 TopOn / GoogleAdMob / UnityAds 服务端回调的「读 ConfigJson → 反序列化强类型 Option → 按 Option <c>*Param</c> 取参 → 按平台算法验签 → 幂等判定 → 调游戏服发奖 → 回写账本状态」链路。</para>
/// <para> provider 模式：平台特定（验签 + 角色解析）下沉到 <see cref="IAdvertisementCallbackHandler"/> 各实现，本类只保留通用流程 + <see cref="IAdvertisementCallbackFactory"/> 路由。加平台 = 加 Handler + 一行 DI 注册，本类不动。</para>
/// <para>fail closed：验签失败 / 配置缺失 / 角色缺失一律不写账本（验签失败）或不发奖。</para>
/// <para>幂等判定统一走 Foundation 协调器 + 账本表即 Store（<see cref="AdvertisementRewardLedgerIdempotencyStore"/>）：
/// 新账本按分包、Provider 和交易号隔离；历史键仅在同分包、同角色、同用户、同区服校验通过后复用，
/// 同交易号按行状态回放（Success 已发放 / Pending 处理中），Failed 可重试复用同一行；站点规则见 Store 类备注。</para>
/// </summary>
public sealed class GameAdvertisementRewardService
{
    /// <summary>
    /// 验签失败的统一 Code（与既有 TopOn 回调一致）。
    /// </summary>
    private const int CodeSignatureFailed = 601;

    /// <summary>
    /// 其他失败 / 成功共用 Code（用 <see cref="AdvertisementRewardReceiveResult.IsValid"/> 区分）。
    /// </summary>
    private const int CodeGeneral = 0;

    private readonly IClientApiOptionsProvider _optionsProvider;
    private readonly SqlSugarRepository<GameAdvertisementRewardEntity> _rewardRepository;
    private readonly SqlSugarRepository<GameAreaEntity> _areaRepository;
    private readonly HttpClient _httpClient;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAdvertisementCallbackFactory _advertisementCallbackFactory;

    /// <summary>
    /// </summary>
    public GameAdvertisementRewardService(IClientApiOptionsProvider optionsProvider,
        SqlSugarRepository<GameAdvertisementRewardEntity> rewardRepository,
        SqlSugarRepository<GameAreaEntity> areaRepository,
        HttpClient httpClient,
        IHttpContextAccessor httpContextAccessor,
        IAdvertisementCallbackFactory advertisementCallbackFactory)
    {
        _optionsProvider = optionsProvider;
        _rewardRepository = rewardRepository;
        _areaRepository = areaRepository;
        _httpClient = httpClient;
        _httpContextAccessor = httpContextAccessor;
        _advertisementCallbackFactory = advertisementCallbackFactory;
    }

    /// <summary>
    /// 接收并处理 TopOn 服务端奖励回调。
    /// </summary>
    public Task<AdvertisementRewardReceiveResult> ReceiveTopOnAsync()
    {
        return ReceiveAsync("TopOn");
    }

    /// <summary>
    /// 接收并处理 Google AdMob 服务端奖励回调。
    /// </summary>
    public Task<AdvertisementRewardReceiveResult> ReceiveAdMobAsync()
    {
        return ReceiveAsync("GoogleAdMob");
    }

    /// <summary>
    /// 接收并处理 Unity Ads 服务端奖励回调。
    /// </summary>
    public Task<AdvertisementRewardReceiveResult> ReceiveUnityAdsAsync()
    {
        return ReceiveAsync("UnityAds");
    }

    /// <summary>
    /// 按平台路由到对应 <see cref="IAdvertisementCallbackHandler"/>，执行通用流程。
    /// </summary>
    private Task<AdvertisementRewardReceiveResult> ReceiveAsync(string providerCanonical)
    {
        var handler = _advertisementCallbackFactory.GetHandler(providerCanonical);
        if (handler == null)
        {
            return Task.FromResult(Fail(CodeGeneral, $"不支持的平台: {providerCanonical}", null));
        }

        return ReceiveAsyncCore(providerCanonical, handler.Verify, handler.ResolvePlayerAsync);
    }

    /// <summary>
    /// 三类 Provider 共用验签、应用归属核验和幂等发奖流程，拒绝路径不占位。
    /// </summary>
    private async Task<AdvertisementRewardReceiveResult> ReceiveAsyncCore(string providerCanonical,
        Func<AdvertisementCallbackOptions, IQueryCollection, OptionVerification> verify,
        Func<object, IQueryCollection, Task<PlayerResolution?>> resolvePlayer)
    {
        // 1. 取配置
        ClientRequestTrace.Current?.Step("查询广告奖励配置");
        var advertisementOptions = await _optionsProvider.GetAdvertisementCallbackOptionsAsync();
        if (advertisementOptions == null || string.IsNullOrWhiteSpace(advertisementOptions.ConfigJson))
        {
            return Fail(CodeGeneral, "未配置广告回调验签", null);
        }

        var query = _httpContextAccessor.HttpContext?.Request?.Query;
        if (query == null)
        {
            return Fail(CodeGeneral, "缺少请求上下文", null);
        }

        // 2 + 3. 解析 Option + schema 取参 + 验签
        OptionVerification verification;
        try
        {
            ClientRequestTrace.Current?.Step("校验广告奖励签名");
            verification = verify(advertisementOptions, query);
        }
        catch (Exception ex)
        {
            ClientRequestTrace.Current?.Failure(ex);
            LogHelper.Error($"广告回调验签异常 provider={providerCanonical} 异常类型={ex.GetType().Name}");
            return Fail(CodeSignatureFailed, "签名验证失败", null);
        }

        var payload = verification.Payload;
        if (!payload.IsValid)
            // 验签失败 fail closed：不查角色、不写账本、不发奖
        {
            return Fail(CodeSignatureFailed, "签名验证失败", null);
        }

        if (string.IsNullOrWhiteSpace(payload.TransactionId))
        {
            return Fail(CodeSignatureFailed, "签名验证失败", null);
        }

        // 先验证角色与分包归属，再占位或回放，避免跨应用回调污染账本。
        PlayerResolution? resolution;
        try
        {
            ClientRequestTrace.Current?.Step("解析广告奖励角色");
            resolution = await resolvePlayer(verification.Option, query);
        }
        catch
        {
            return Fail(CodeGeneral, "角色或区服不存在", null);
        }

        var database = _rewardRepository.AsSugarClient();
        var context = _httpContextAccessor.HttpContext!;
        ClientRequestTrace.Current?.Step("解析广告奖励分包");
        var package = await CommerceOwnership.CallbackPackageAsync(database, context);
        if (package == null || package.Id != advertisementOptions.PackageId || resolution?.Player == null
            || resolution.Player.UserId != resolution.UserId)
        {
            return Fail(CodeGeneral, "角色或区服不存在", null);
        }

        ClientRequestTrace.Current?.Step("查询奖励区服");
        var area = await _areaRepository.AsQueryable().Filter(null, true).FirstAsync(x => x.Id == resolution.Player.AreaId && x.IsDeleted == false && x.ApplicationId == package.ApplicationId);
        if (area == null)
        {
            return Fail(CodeGeneral, "角色或区服不存在", null);
        }

        var normalizedProvider = ClientApiOptionsProvider.NormalizeAdvertisementProvider(providerCanonical);
        var idempotencyKey = $"adreward:{package.Id}:{normalizedProvider}:{payload.TransactionId}";
        ClientRequestTrace.Current?.Step("查询历史奖励");
        var previous = await _rewardRepository.GetFirstAsync(x => x.PackageId == package.Id && x.IdempotencyKey == idempotencyKey);
        if (previous != null && (previous.PackageId != package.Id || previous.AreaId != area.Id || previous.PlayerId != resolution.Player.Id.ToString() || previous.UserId != resolution.UserId))
        {
            return Fail(CodeGeneral, "回调归属不一致", null);
        }

        var ledgerTemplate = BuildLedger(providerCanonical, package.Id, idempotencyKey, payload, resolution, TimerHelper.UnixTimeSeconds());
        var store = new AdvertisementRewardLedgerIdempotencyStore(_rewardRepository, ledgerTemplate);
        var coordinator = new IdempotencyCoordinator(store, SystemClock.Instance, AdvertisementRewardLedgerIdempotencyStore.CreateCoordinatorOptions());
        var identifier = new IdempotencyRecordIdentifier(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, idempotencyKey);
        ClientRequestTrace.Current?.Step("领取广告奖励流水");
        var decision = await coordinator.BeginAsync(new IdempotencyBeginRequest(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, idempotencyKey, AdvertisementRewardLedgerIdempotencyStore.RequestDigest));
        ClientRequestTrace.Current?.Write($"奖励幂等判定={decision.DecisionKind}");
        if (decision.DecisionKind == IdempotencyDecisionKind.Replay)
            // 已核验本次归属与首次账本一致，只回放结果，不重复发奖。
        {
            return new AdvertisementRewardReceiveResult(true, CodeGeneral, "奖励已发放", idempotencyKey, AdvertisementRewardStatusEnum.Success);
        }

        if (decision.DecisionKind == IdempotencyDecisionKind.Busy)
            // 并发占位未落定（Pending 等待超时）：稍后重试
        {
            return new AdvertisementRewardReceiveResult(false, CodeGeneral, "奖励发放处理中", idempotencyKey, AdvertisementRewardStatusEnum.Pending);
        }


        // 7. 发放
        string? failureReason = null;
        var dispatchSuccess = false;
        try
        {
            if (area == null || string.IsNullOrWhiteSpace(area.HttpManageUrl))
            {
                failureReason = "区服不存在或管理地址缺失";
            }
            else
            {
                var request = new GameAdWebHookController.PlayerSendAdvertisementItemRequest
                {
                    PlayerId = resolution.Player.Id,
                    IsTest = payload.IsSandbox
                };
                if (payload.AdvertisementPackageId.HasValue)
                {
                    request.AdPackageId = payload.AdvertisementPackageId.Value;
                }

                ClientRequestTrace.Current?.Step("请求游戏服发放广告奖励");
                var httpResponse = await _httpClient.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, "req_player_send_advertisement_item"), request);
                var resultData = httpResponse.ToHttpJsonResult<GameAdWebHookController.PlayerSendAdvertisementItemResponse>();
                if (resultData.IsSuccess)
                {
                    dispatchSuccess = true;
                }
                else
                {
                    failureReason = resultData.Message;
                }
            }
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            ClientRequestTrace.Current?.Failure(ex);
            LogHelper.Error($"广告奖励发放异常 key={idempotencyKey} 异常类型={ex.GetType().Name}");
        }

        // 8. 幂等落定 + 9. 返回（状态列由 Store 收口；失败原因业务事实先行写入）
        if (dispatchSuccess)
        {
            ClientRequestTrace.Current?.Step("确认广告奖励发放");
            await coordinator.CompleteAsync(new IdempotencyCompletionRequest(identifier, ReadOnlyMemory<byte>.Empty, 0));
            return new AdvertisementRewardReceiveResult(true, CodeGeneral, "发放成功", idempotencyKey, AdvertisementRewardStatusEnum.Success);
        }

        var resolvedFailureReason = Truncate(failureReason ?? "发放失败", 1024);
        ClientRequestTrace.Current?.Step("记录广告奖励失败");
        await WriteFailureReasonAsync(package.Id, idempotencyKey, resolvedFailureReason);
        await coordinator.FailAsync(new IdempotencyFailureRequest(identifier, 0));
        return new AdvertisementRewardReceiveResult(false, CodeGeneral, resolvedFailureReason, idempotencyKey, AdvertisementRewardStatusEnum.Failed);
    }

    /// <summary>
    /// 按已验证分包与幂等键写入失败原因，保持业务事实更新与账本状态更新的归属边界一致。
    /// </summary>
    private async Task WriteFailureReasonAsync(long packageId, string idempotencyKey, string failureReason)
    {
        await _rewardRepository.AsUpdateable()
            .SetColumns(u => u.FailureReason == failureReason)
            .Where(u => u.PackageId == packageId && u.IdempotencyKey == idempotencyKey)
            .ExecuteCommandAsync();
    }

    private static GameAdvertisementRewardEntity BuildLedger(string providerCanonical,
        long packageId,
        string idempotencyKey,
        VerifiedPayload payload,
        PlayerResolution? resolution,
        long createdTime)
    {
        return new GameAdvertisementRewardEntity
        {
            PackageId = packageId,
            Provider = providerCanonical,
            TransactionId = payload.TransactionId,
            AdvertisementUnit = payload.AdvertisementUnit,
            PlayerId = resolution?.Player.Id.ToString() ?? string.Empty,
            UserId = resolution?.UserId ?? 0,
            AreaId = resolution?.Player.AreaId ?? 0,
            RewardItem = payload.RewardItem,
            RewardAmount = payload.RewardAmount,
            Status = AdvertisementRewardStatusEnum.Pending,
            IdempotencyKey = idempotencyKey,
#pragma warning disable CS8625 // 实体 FailureReason 声明非空但 DB 列允许 NULL；新建账本时 FailureReason 默认 NULL
            FailureReason = null,
#pragma warning restore CS8625
            IsSandbox = payload.IsSandbox,
            CreatedTime = createdTime
        };
    }

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value.Substring(0, maxLength);
    }

    private static AdvertisementRewardReceiveResult Fail(int code, string message, string? idempotencyKey)
    {
        return new AdvertisementRewardReceiveResult(false, code, message, idempotencyKey, null);
    }
}