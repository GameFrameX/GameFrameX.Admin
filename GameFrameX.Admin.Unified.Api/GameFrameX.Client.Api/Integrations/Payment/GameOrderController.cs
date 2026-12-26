using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Middleware;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Options;
using GameFrameX.Core.Service;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Client.Api.Services;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Client.Api.Integrations.Payment;

/// <summary>
/// 游戏订单控制器
/// </summary>
[PaymentCallbackConvention(PublicCallbackRouteContext.ApplicationRouteKey, PublicCallbackRouteContext.PackageRouteKey)]
public partial class GameOrderController : BaseController<GameOrderEntity>
{
    private readonly IReadOnlyList<IPurchasePaymentPayloadProvider> _payloadProviders;
    private readonly IWeChatMiniGameOptionsProvider _miniGame;
    private readonly PurchaseOrderContractOptions _contractOptions;
    private readonly TimeProvider _clock;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PurchaseOrderPaymentService _paymentService;
    private readonly ILogger<GameOrderController>? _logger;
    private readonly Repository<GameRoleEntity> _gameRoleService;
    private readonly HttpClient _httpClient;
    private readonly GameOrderShipService _shipService;
    private readonly IPaymentChannelFactory _paymentChannelFactory;
    private readonly IGooglePubSubPushAuthenticator _googlePubSubPushAuthenticator;
    private readonly IGooglePlayPurchaseService _googlePlayPurchaseService;

    /// <summary>订单建单、查询与各渠道回调共享同一订单仓储。</summary>
    public GameOrderController(SqlSugarRepository<GameOrderEntity> service,
        Repository<GameRoleEntity> gameRoleService,
        HttpClient httpClient,
        GameOrderShipService shipService,
        IPaymentChannelFactory paymentChannelFactory,
        IGooglePubSubPushAuthenticator googlePubSubPushAuthenticator,
        IGooglePlayPurchaseService googlePlayPurchaseService,
        IEnumerable<IPurchasePaymentPayloadProvider> payloadProviders,
        IOptions<PurchaseOrderContractOptions> contractOptions,
        TimeProvider clock,
        IHttpClientFactory httpClientFactory,
        IWeChatMiniGameOptionsProvider miniGame,
        PurchaseOrderPaymentService paymentService,
        ILogger<GameOrderController>? logger = null
    ) : base(service)
    {
        _payloadProviders = payloadProviders.ToArray();
        _contractOptions = contractOptions.Value;
        _clock = clock;
        _httpClientFactory = httpClientFactory;
        _miniGame = miniGame;
        _paymentService = paymentService;
        _logger = logger;
        _gameRoleService = gameRoleService;
        _httpClient = httpClient;
        _shipService = shipService;
        _paymentChannelFactory = paymentChannelFactory;
        _googlePubSubPushAuthenticator = googlePubSubPushAuthenticator;
        _googlePlayPurchaseService = googlePlayPurchaseService;
    }

    private static bool TryParsePaymentId(string? text, out long id) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)
        && id > 0 && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 发货
    /// </summary>
    /// <param name="gameOrderEntity">订单信息</param>
    /// <param name="isRecharge">是否是充值发货</param>
    /// <param name="isSandBox">是否是沙盒充值</param>
    /// <returns></returns>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SendOutGoods(GameOrderEntity gameOrderEntity, bool isRecharge = false, bool isSandBox = false)
    {
        return await _shipService.ShipAsync(gameOrderEntity.Id, isRecharge, isSandBox);
    }

}
