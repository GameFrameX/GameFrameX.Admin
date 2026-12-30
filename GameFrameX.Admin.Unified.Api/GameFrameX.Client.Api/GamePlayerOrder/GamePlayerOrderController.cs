using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Options;
using GameFrameX.Core.Service;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>
/// 游戏玩家订单控制器
/// </summary>
[PaymentCallbackConvention]
public partial class GamePlayerOrderController : BaseController<GameOrderEntity>
{
    private readonly IReadOnlyList<IPurchasePaymentPayloadProvider> _payloadProviders;
    private readonly IWeChatMiniGameOptionsProvider _miniGame;
    private readonly PurchaseOrderContractOptions _contractOptions;
    private readonly TimeProvider _clock;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PurchaseOrderPaymentService _paymentService;
    private readonly ILogger<GamePlayerOrderController>? _logger;
    private readonly SqlSugarRepository<GameRoleEntity> _gameRoleService;
    private readonly HttpClient _httpClient;
    private readonly FulfillmentDispatcher _fulfillmentDispatcher;
    private readonly FulfillmentRefundService _refundService;
    private readonly IPaymentChannelFactory _paymentChannelFactory;
    private readonly IGooglePubSubPushAuthenticator _googlePubSubPushAuthenticator;
    private readonly IGooglePlayPurchaseService _googlePlayPurchaseService;

    /// <summary>订单建单、查询与各渠道回调共享同一订单仓储。</summary>
    public GamePlayerOrderController(SqlSugarRepository<GameOrderEntity> service,
        SqlSugarRepository<GameRoleEntity> gameRoleService,
        HttpClient httpClient,
        FulfillmentDispatcher fulfillmentDispatcher,
        FulfillmentRefundService refundService,
        IPaymentChannelFactory paymentChannelFactory,
        IGooglePubSubPushAuthenticator googlePubSubPushAuthenticator,
        IGooglePlayPurchaseService googlePlayPurchaseService,
        IEnumerable<IPurchasePaymentPayloadProvider> payloadProviders,
        IOptions<PurchaseOrderContractOptions> contractOptions,
        TimeProvider clock,
        IHttpClientFactory httpClientFactory,
        IWeChatMiniGameOptionsProvider miniGame,
        PurchaseOrderPaymentService paymentService,
        ILogger<GamePlayerOrderController>? logger = null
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
        _fulfillmentDispatcher = fulfillmentDispatcher;
        _refundService = refundService;
        _paymentChannelFactory = paymentChannelFactory;
        _googlePubSubPushAuthenticator = googlePubSubPushAuthenticator;
        _googlePlayPurchaseService = googlePlayPurchaseService;
    }

    private static bool TryParsePaymentId(string? text, out long id) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)
        && id > 0 && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 发货：确保采购意图并立即投递一次，结果按统一信封应答渠道；未落定的意图由后台循环接续。
    /// </summary>
    /// <param name="gameOrderEntity">订单信息</param>
    /// <returns>投递结果 / Delivery result</returns>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SendOutGoods(GameOrderEntity gameOrderEntity)
    {
        return ToAck(await _fulfillmentDispatcher.DeliverAsync(gameOrderEntity.Id));
    }

    /// <summary>渠道退款通知的本地入账：登记退款意图并按订单来源作废或扣回。</summary>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> RefundOrderAsync(long orderId, string reason)
    {
        return ToAck(await _refundService.RecordChannelRefundAsync(orderId, reason));
    }

    private static HttpJsonResultData<BaseOperationAckResponse> ToAck(FulfillmentResult result)
    {
        return result.IsSettled
            ? HttpJsonResultData<BaseOperationAckResponse>.Success()
            : HttpJsonResultData<BaseOperationAckResponse>.Error((int)OrderErrorCode.OperationFailed, ErrorLocalizer.Localize(OrderErrorCode.OperationFailed));
    }

}
