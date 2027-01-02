using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>
    /// 按实际路径和完整原文验应用签名，无需玩家 Bearer。
    /// 每次建单独立处理。价格与奖励取自权威目录，应用须与签名匹配，账号须与角色和区服匹配。
    /// 渠道不可用时订单仍已持久化，错误信封携带订单快照。
    /// </summary>
    /// <remarks>
    /// Sign the actual path and full request body with the application key. No player token is required.
    /// Each call is a separate purchase. A channel failure can return a persisted order in the error envelope.
    /// </remarks>
    /// <param name="request">建单请求 / Create-order request</param>
    /// <returns>订单快照，或携带快照的业务拒绝信封 / Order snapshot, or a business rejection envelope carrying the snapshot</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<GamePlayerOrderCreateResponse>), 200)]
    public async Task<HttpJsonResultData<GamePlayerOrderCreateResponse>> Create([FromBody] GamePlayerOrderCreateRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new GamePlayerOrderCreationService(database, _clock);
        GamePlayerOrderIntent intent;
        GamePlayerOrderCaller? caller;
        try
        {
            intent = GamePlayerOrderIntentParser.Parse(request);
            caller = await GamePlayerOrderScopeResolver.RequireCreationAsync(HttpContext, database, intent, request.PackageId);
        }
        catch (GamePlayerOrderException exception)
        {
            return CreateOrderError(exception);
        }

        if (caller == null)
        {
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        return await CreateVerifiedAsync(service, caller, intent, _clock, _miniGame, _payloadProviders, _httpClientFactory);
    }

    private static HttpJsonResultData<GamePlayerOrderCreateResponse> CreateOrderError(GamePlayerOrderException exception)
    {
        ClientRequestTrace.Current?.Write($"建单拒绝 业务错误={exception.Code} 支付错误={exception.PaymentCode}");
        return exception.PaymentCode is { } paymentCode
            ? HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(paymentCode, ErrorLocalizer.Localize(paymentCode))
            : HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(exception.Code, ErrorLocalizer.Localize(exception.Code));
    }

    private static async Task<HttpJsonResultData<GamePlayerOrderCreateResponse>> CreateVerifiedAsync(
        GamePlayerOrderCreationService service, GamePlayerOrderCaller caller, GamePlayerOrderIntent intent, TimeProvider clock,
        IWeChatMiniGameOptionsProvider miniGame, IEnumerable<IPurchasePaymentPayloadProvider> providers, IHttpClientFactory clients,
        long? expectedPrice = null)
    {
        GamePlayerOrderEntity order;
        try
        {
            ClientRequestTrace.Current?.Step("创建订单");
            order = await service.CreateAsync(intent, caller, miniGame, expectedPrice);
        }
        catch (GamePlayerOrderException exception)
        {
            return CreateOrderError(exception);
        }

        ClientRequestTrace.Current?.Step("生成订单快照", $"已提交 OrderId={order.OrderId} 状态={order.Status}");
        var snapshot = ToSnapshot<GamePlayerOrderCreateResponse>(order);
        var payable = order.Status == GamePlayerOrderStatusEnum.Unpaid && clock.GetUtcNow().ToUnixTimeSeconds() < order.ExpiresAt;
        if (!payable)
        {
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Success(snapshot);
        }

        ClientRequestTrace.Current?.Step("匹配支付渠道");
        var provider = providers.SingleOrDefault(candidate =>
            string.Equals(candidate.Channel, order.PayChannel, StringComparison.OrdinalIgnoreCase));
        ClientRequestTrace.Current?.Step("生成支付载荷", $"找到渠道={provider != null}");
        var payload = provider == null
            ? null
            : await provider.CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), clients.CreateClient(nameof(GamePlayerOrderCursorCodec)), CancellationToken.None);
        ClientRequestTrace.Current?.Write($"已生成支付载荷={payload != null}");
        if (payload == null)
        {
            // 已经持久化，返回单号供调用方核对，不能假定再次提交仍是同一单。
            var unavailable = HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(GamePlayerOrderErrorCode.ChannelUnavailable, ErrorLocalizer.Localize(GamePlayerOrderErrorCode.ChannelUnavailable));
            unavailable.Data = snapshot;
            return unavailable;
        }

        snapshot.PayPayload = payload;
        snapshot.PayPayloadExpiresAt = order.ExpiresAt;
        return HttpJsonResultData<GamePlayerOrderCreateResponse>.Success(snapshot);
    }
}