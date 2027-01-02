using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Options;
using GameFrameX.Core.Service;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Payment.Abstract;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>
/// 玩家订单控制器
/// </summary>
public partial class GamePlayerOrderController : BaseController<GamePlayerOrderEntity>
{
    private readonly IReadOnlyList<IPurchasePaymentPayloadProvider> _payloadProviders;
    private readonly IWeChatMiniGameOptionsProvider _miniGame;
    private readonly GamePlayerOrderOptions _contractOptions;
    private readonly TimeProvider _clock;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly GamePlayerOrderPaymentService _paymentService;
    private readonly ILogger<GamePlayerOrderController>? _logger;
    private readonly SqlSugarRepository<GamePlayerEntity> _gamePlayerService;
    private readonly HttpClient _httpClient;
    private readonly GamePlayerOrderFulfillmentDispatcher _fulfillmentDispatcher;
    private readonly GamePlayerOrderRefundService _refundService;
    private readonly IPaymentChannelFactory _paymentChannelFactory;
    private readonly IGooglePubSubPushAuthenticator _googlePubSubPushAuthenticator;
    private readonly IGooglePlayPurchaseService _googlePlayPurchaseService;

    /// <summary>订单建单、查询与各渠道回调共享同一订单仓储。</summary>
    public GamePlayerOrderController(SqlSugarRepository<GamePlayerOrderEntity> service,
        SqlSugarRepository<GamePlayerEntity> gamePlayerService,
        HttpClient httpClient,
        GamePlayerOrderFulfillmentDispatcher fulfillmentDispatcher,
        GamePlayerOrderRefundService refundService,
        IPaymentChannelFactory paymentChannelFactory,
        IGooglePubSubPushAuthenticator googlePubSubPushAuthenticator,
        IGooglePlayPurchaseService googlePlayPurchaseService,
        IEnumerable<IPurchasePaymentPayloadProvider> payloadProviders,
        IOptions<GamePlayerOrderOptions> contractOptions,
        TimeProvider clock,
        IHttpClientFactory httpClientFactory,
        IWeChatMiniGameOptionsProvider miniGame,
        GamePlayerOrderPaymentService paymentService,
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
        _gamePlayerService = gamePlayerService;
        _httpClient = httpClient;
        _fulfillmentDispatcher = fulfillmentDispatcher;
        _refundService = refundService;
        _paymentChannelFactory = paymentChannelFactory;
        _googlePubSubPushAuthenticator = googlePubSubPushAuthenticator;
        _googlePlayPurchaseService = googlePlayPurchaseService;
    }

    private static bool TryParsePaymentId(string? text, out long id)
    {
        return long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)
               && id > 0 && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 发货：确保采购意图并立即投递一次，结果按统一信封应答渠道；未落定的意图由后台循环接续。
    /// </summary>
    /// <param name="gamePlayerOrder">订单信息</param>
    /// <returns>投递结果 / Delivery result</returns>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SendOutGoods(GamePlayerOrderEntity gamePlayerOrder)
    {
        ClientRequestTrace.Current?.Step("投递订单发货", $"OrderId={gamePlayerOrder.OrderId}");
        return ToAck(await _fulfillmentDispatcher.DeliverAsync(gamePlayerOrder.Id));
    }

    /// <summary>渠道退款通知的本地入账：登记退款意图并按订单来源作废或扣回。</summary>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> RefundOrderAsync(long orderId, string reason)
    {
        ClientRequestTrace.Current?.Step("登记渠道退款", $"订单主键={orderId}");
        return ToAck(await _refundService.RecordChannelRefundAsync(orderId, reason));
    }

    private static HttpJsonResultData<BaseOperationAckResponse> ToAck(FulfillmentResult result)
    {
        ClientRequestTrace.Current?.Write($"履约已落定={result.IsSettled}");
        return result.IsSettled
            ? HttpJsonResultData<BaseOperationAckResponse>.Success()
            : HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.OperationFailed, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.OperationFailed));
    }
}