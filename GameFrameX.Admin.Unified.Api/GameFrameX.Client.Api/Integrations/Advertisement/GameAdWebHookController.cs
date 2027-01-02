using GameFrameX.Core.Logging;
using GameFrameX.Core.Service.Application;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Advertisement.AdMob;
using GameFrameX.Advertisement.Pangle;
using GameFrameX.Client.Api.Integrations.Advertisement.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Service;

namespace GameFrameX.Client.Api.Integrations.Advertisement;

/// <summary>
/// 广告服务器回调。
/// <para>广告网络回调不携带 <c>X-Api-Key</c>，必须先由公开回调 URL 的 packageId 路由参数建立包上下文，再通过 <see cref="IClientApiOptionsProvider"/> 读取该包的验签材料。</para>
/// <para>无法解析包或包未配置验签材料时安全拒绝，禁止全表扫描或回落到进程级 key。</para>
/// <para>TopOn / AdMob / UnityAds 的验签 + 幂等账本 + 发奖链路由 <see cref="GameAdvertisementRewardService"/> 统一处理；Pangle 验签由 <see cref="PangleAdvertisementCallbackHandler"/> 处理（仅验签，不进发奖链路）。</para>
/// </summary>
public class GameAdWebHookController : BaseController<GamePlayerAdvertisementEntity>
{
    private readonly IClientApiOptionsProvider _optionsProvider;
    private readonly SqlSugarRepository<GamePlayerEntity> _playerRepository;
    private readonly GameAdvertisementRewardService _advertisementRewardService;
    private readonly IAdvertisementCallbackFactory _advertisementCallbackFactory;

    /// <summary>
    /// </summary>
    public GameAdWebHookController(SqlSugarRepository<GamePlayerAdvertisementEntity> service,
        SqlSugarRepository<GamePlayerEntity> playerRepository,
        IClientApiOptionsProvider optionsProvider,
        GameAdvertisementRewardService advertisementRewardService,
        IAdvertisementCallbackFactory advertisementCallbackFactory) : base(service)
    {
        _optionsProvider = optionsProvider;
        _playerRepository = playerRepository;
        _advertisementRewardService = advertisementRewardService;
        _advertisementCallbackFactory = advertisementCallbackFactory;
    }

    /// <summary>
    /// TopOn通知。
    /// <para>验签 + 幂等账本 + 发奖由 <see cref="GameAdvertisementRewardService.ReceiveTopOnAsync"/> 处理；本端点仅保留 公开回调路由与 HTTP 形状。</para>
    /// </summary>
    [PublicCallbackEndpoint("topon", "ad")]
    [HttpGet("{packageId:long}")]
    public async Task<JsonResult> TopOnNotify()
    {
        var result = await _advertisementRewardService.ReceiveTopOnAsync();
        ApplyResultStatus(result);
        ClientRequestTrace.Current?.Write($"广告回调有效={result.IsValid} code={result.Code}");
        return new JsonResult(result.ToAnonymous());
    }

    /// <summary>
    /// PangleGlobal通知。
    /// <para>包身份只来自公开回调 URL 路由上下文；验签走 <see cref="PangleAdvertisementCallbackHandler"/>（仅验签，不进发奖链路），签名通过后才允许查询广告发放记录。</para>
    /// </summary>
    [PublicCallbackEndpoint("pangle", "ad")]
    [HttpGet("{packageId:long}")]
    public async Task<JsonResult> PangleGlobalNotify([FromQuery] AdvertisementPangleGlobalGameRequest input)
    {
        ClientRequestTrace.Current?.Step("查询广告配置");
        var advertisementOptions = await _optionsProvider.GetAdvertisementCallbackOptionsAsync();
        if (advertisementOptions == null || string.IsNullOrWhiteSpace(advertisementOptions.PangleSecurityKey))
        {
            LogHelper.Warning($"Pangle 回调未配置验签 key，TransId={input.TransId}，安全拒绝");
            ClientRequestTrace.Current?.Write("广告回调有效=false code=0");
            return new JsonResult(new { code = 0, isValid = false, msg = "未配置广告回调验签" });
        }

        var handler = _advertisementCallbackFactory.GetHandler("Pangle");
        ClientRequestTrace.Current?.Step("校验广告签名");
        var verification = handler == null ? null : handler.Verify(advertisementOptions, HttpContext.Request.Query);
        if (verification == null || !verification.Payload.IsValid)
        {
            ClientRequestTrace.Current?.Write("广告回调有效=false code=0");
            return new JsonResult(new { code = 0, isValid = false, msg = "签名验证失败" });
        }

        ClientRequestTrace.Current?.Step("核对广告回调分包");
        var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
        if (package == null || package.Id != advertisementOptions.PackageId)
        {
            ClientRequestTrace.Current?.Write("广告回调有效=false code=0");
            return new JsonResult(new { code = 0, isValid = false, msg = "分包不存在" });
        }

        ClientRequestTrace.Current?.Step("检查广告流水重复");
        var entity = await PRepository.GetSingleAsync(m => m.TransId == input.TransId && m.PackageId == package.Id);
        if (entity != null)
        {
            ClientRequestTrace.Current?.Write("广告回调有效=false code=0");
            return new JsonResult(new { code = 0, isValid = false, msg = "流水ID已存在" });
        }

        ClientRequestTrace.Current?.Write("广告回调有效=true code=0");
        return new JsonResult(new { code = 0, isValid = true });
    }

    /// <summary>
    /// Google AdMob奖励视频广告回调通知。
    /// <para>验签 + 幂等账本 + 发奖由 <see cref="GameAdvertisementRewardService.ReceiveAdMobAsync"/> 处理。</para>
    /// <para>发放成功后保留对 <see cref="GamePlayerAdvertisementEntity"/> 的写入（应用作用域事实，范围外不动）。</para>
    /// </summary>
    [PublicCallbackEndpoint("admob", "ad")]
    [HttpGet("{packageId:long}")]
    public async Task<JsonResult> AdMobNotify([FromQuery] AdMobCallbackRequest input)
    {
        var result = await _advertisementRewardService.ReceiveAdMobAsync();
        if (!result.IsValid)
        {
            ApplyResultStatus(result);
            ClientRequestTrace.Current?.Write($"广告回调有效={result.IsValid} code={result.Code}");
            return new JsonResult(result.ToAnonymous());
        }

        // 发放成功后，依据已验签并完成奖励发放的角色补写广告事实。
        await WriteAdMobPlayerAdvertisementFactAsync(input);

        ClientRequestTrace.Current?.Write($"广告回调有效={result.IsValid} code={result.Code}");
        return new JsonResult(result.ToAnonymous());
    }

    /// <summary>
    /// Unity Ads 奖励回调通知。
    /// <para>验签 + 幂等账本 + 发奖由 <see cref="GameAdvertisementRewardService.ReceiveUnityAdsAsync"/> 处理（新增端点）。</para>
    /// </summary>
    [PublicCallbackEndpoint("unityads", "ad")]
    [HttpGet("{packageId:long}")]
    public async Task<JsonResult> UnityAdsNotify([FromQuery] AdvertisementUnityAdsCallbackRequest input)
    {
        var result = await _advertisementRewardService.ReceiveUnityAdsAsync();
        ApplyResultStatus(result);
        ClientRequestTrace.Current?.Write($"广告回调有效={result.IsValid} code={result.Code}");
        return new JsonResult(result.ToAnonymous());
    }

    /// <summary>
    /// 发放成功后写入 <see cref="GamePlayerAdvertisementEntity"/> 角色广告事实（应用作用域，保留不改）。
    /// </summary>
    private async Task WriteAdMobPlayerAdvertisementFactAsync(AdMobCallbackRequest input)
    {
        try
        {
            var customData = JsonHelper.Deserialize<AdMobCallbackCustomDataRequest>(input.CustomData);
            if (customData == null
                || !long.TryParse(customData.PlayerId, out var playerId)
                || !long.TryParse(customData.UserId, out var userId))
            {
                return;
            }

            var gamePlayerEntity = await _playerRepository.GetByIdAsync(playerId);
            ClientRequestTrace.Current?.Step("核对广告回调分包");
            var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
            if (gamePlayerEntity == null || package == null || gamePlayerEntity.UserId != userId
                || !await ApplicationResourceQuery.ContainsAreaAsync(PRepository.AsSugarClient(), package.ApplicationId, gamePlayerEntity.AreaId))
            {
                return;
            }

            // 幂等：同 TransId 已写过事实则跳过（与 service 账本幂等协同，避免双写）
            ClientRequestTrace.Current?.Step("检查广告事实记录");
            var existingRecord = await PRepository.GetSingleAsync(m => m.TransId == input.TransactionId && m.PackageId == package.Id);
            if (existingRecord != null)
            {
                return;
            }

            // 角色广告事实的 PackageId 与验签所选配置一致：取公开回调路由上下文的 packageId；
            // 必填路由下正常必有值，缺失即异常请求，fail-closed 不写 0 哨兵
            var packageId = PaymentOptionSettingProvider.GetCurrentPackageId(HttpContext);
            if (!packageId.HasValue)
            {
                LogHelper.Error($"AdMob GamePlayerAdvertisementEntity 写入跳过：回调路由缺少 packageId，TransId={input.TransactionId}");
                return;
            }

            var gamePlayerAdvertisementEntity = new GamePlayerAdvertisementEntity
            {
                TransId = input.TransactionId,
                PackageId = packageId.Value,
                UserId = userId,
                PlayerId = playerId.ToString(),
                AreaId = gamePlayerEntity.AreaId,
                IsSendSuccess = true,
                CreatedTime = TimerHelper.UnixTimeSeconds()
            };
            ClientRequestTrace.Current?.Step("写入广告事实");
            await PRepository.InsertAsync(gamePlayerAdvertisementEntity);
        }
        catch (Exception ex)
        {
            ClientRequestTrace.Current?.Failure(ex);
            LogHelper.Error($"AdMob GamePlayerAdvertisementEntity 写入异常 异常类型={ex.GetType().Name}");
        }
    }

    /// <summary>
    /// 按结果 Code 设置响应状态码（验签失败 601）。
    /// </summary>
    private void ApplyResultStatus(AdvertisementRewardReceiveResult result)
    {
        if (result.Code == 601)
        {
            Response.StatusCode = 601;
        }
    }

    /// <summary>
    /// </summary>
    public sealed class PlayerSendAdvertisementItemRequest
    {
        /// <summary>
        /// 角色ID
        /// </summary>
        public long PlayerId { get; set; }

        /// <summary>
        /// 是否测试
        /// </summary>
        public bool IsTest { get; set; }

        /// <summary>
        /// 广告ID
        /// </summary>
        public long AdPackageId { get; set; }
    }

    /// <summary>
    ///
    /// </summary>
    public sealed class PlayerSendAdvertisementItemResponse
    {
    }
}