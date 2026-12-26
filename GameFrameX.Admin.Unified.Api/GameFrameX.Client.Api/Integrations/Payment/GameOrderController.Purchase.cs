using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GameOrder.Dto;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.GameOrder;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Result;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.Integrations.Payment;

public partial class GameOrderController
{
    /// <summary>
    /// 主地址与兼容地址均按实际路径和完整原文验应用签名，无需玩家 Bearer 或协议版本。
    /// 每次建单独立处理。价格与奖励取自权威目录，应用须与签名匹配，账号须与角色和区服匹配。
    /// 渠道不可用时订单仍已持久化，错误信封携带订单快照。
    /// </summary>
    /// <remarks>
    /// Sign the actual path and full request body with the application key on either route. No player token or protocol version is required.
    /// Each call is a separate purchase. A channel failure can return a persisted order in the error envelope.
    /// </remarks>
    /// <param name="request">建单请求 / Create-order request</param>
    /// <returns>订单快照，或携带快照的业务拒绝信封 / Order snapshot, or a business rejection envelope carrying the snapshot</returns>
    [HttpPost("~/api/GameOrder/Create")]
    [HttpPost("~/api/GamePurchaseOrder/CreateOrder")]
    [OrderCreationProtocolVersionExempt]
    [ProducesResponseType(typeof(HttpJsonResultData<CreateOrderResponse>), 200)]
    public async Task<HttpJsonResultData<CreateOrderResponse>> CreateOrder([FromBody] CreateOrderRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderIntent intent;
        PurchaseOrderCaller? caller;
        try
        {
            intent = PurchaseOrderIntentParser.Parse(request);
            caller = await PurchaseOrderPlayerScope.RequireCreationAsync(HttpContext, database, intent, request.PackageId);
        }
        catch (PurchaseOrderException exception)
        {
            return exception.PaymentCode is { } code ? GameApiResult.Error<CreateOrderResponse>(code, exception.Reason ?? ErrorLocalizer.Localize(code)) : Error<CreateOrderResponse>(exception.Code);
        }

        if (caller == null)
        {
            return PackageIdentityError<CreateOrderResponse>();
        }

        var policy = await service.FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (policy == null || !policy.IsContractEnabled)
        {
            return Error<CreateOrderResponse>(PurchaseOrderErrorCode.NotConfigured);
        }

        GameOrderEntity order;
        try
        {
            var item = await ResolveItemAsync(service, policy, intent);
            order = await service.CreateAsync(policy, intent, item, caller, _miniGame);
        }
        catch (PurchaseOrderException exception)
        {
            return exception.PaymentCode is { } code ? GameApiResult.Error<CreateOrderResponse>(code, exception.Reason ?? ErrorLocalizer.Localize(code)) : Error<CreateOrderResponse>(exception.Code);
        }

        var snapshot = ToSnapshot<CreateOrderResponse>(order);
        var payable = order.PaymentState == PurchaseOrderPaymentState.PendingPayment && _clock.GetUtcNow().ToUnixTimeSeconds() < order.ExpiresAt;
        if (!payable)
        {
            return HttpJsonResultData<CreateOrderResponse>.Success(snapshot);
        }

        // 再次核验暂停策略，禁止为暂停商品生成支付载荷。
        if (await U2PurchaseSafetyGate.IsTargetApplicationAsync(database, caller.ApplicationId) &&
            U2PurchaseSafetyGate.BlocksPendingPayload(order))
        {
            var paused = Error<CreateOrderResponse>(PurchaseOrderErrorCode.PurchasePaused);
            paused.Data = snapshot;
            return paused;
        }

        var provider = _payloadProviders.SingleOrDefault(candidate =>
            string.Equals(candidate.Channel, order.PayChannel, StringComparison.OrdinalIgnoreCase));
        JsonElement? payload = provider == null
            ? null
            : await provider.CreatePayloadAsync(PurchasePaymentOrderMapper.ToContract(order), _httpClientFactory.CreateClient(nameof(PurchaseOrderCursorCodec)), CancellationToken.None);
        if (payload == null)
        {
            // 已经持久化，返回单号供调用方核对，不能假定再次提交仍是同一单。
            var unavailable = GameApiResult.Error<CreateOrderResponse>(PurchaseOrderErrorCode.ChannelUnavailable, "支付渠道当前不可用");
            unavailable.Data = snapshot;
            return unavailable;
        }

        snapshot.PayPayload = payload;
        snapshot.PayPayloadExpiresAt = order.ExpiresAt;
        return HttpJsonResultData<CreateOrderResponse>.Success(snapshot);
    }

    /// <summary>
    /// 精确查单：只读，不补建订单、不回放支付载荷；不存在与不可见对外等价。
    /// </summary>
    /// <remarks>
    /// Exact order query: read-only, never creates missing orders and never replays payment payloads; absent and invisible are externally equivalent.
    /// </remarks>
    /// <param name="request">查单请求 / Query request</param>
    /// <returns>订单快照或统一的不存在反馈 / Order snapshot or the uniform not-found response</returns>
    [HttpPost("~/api/GamePurchaseOrder/QueryOrder")]
    [ProducesResponseType(typeof(HttpJsonResultData<PurchaseOrderSnapshotResponse>), 200)]
    public async Task<HttpJsonResultData<PurchaseOrderSnapshotResponse>> QueryOrder([FromBody] QueryPurchaseOrderRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderCaller? caller;
        try
        {
            if (!string.Equals(request.ProtocolVersion, PurchaseOrderProtocolVersion.Current, StringComparison.Ordinal))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.ProtocolMismatch);
            }

            caller = await PurchaseOrderPlayerScope.RequireAsync(this, database,
                PurchaseOrderPlayerScope.ReadCanonicalId(request.PlayerId), PurchaseOrderPlayerScope.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (PurchaseOrderException exception)
        {
            if (exception.Code == PurchaseOrderErrorCode.ProtocolMismatch)
            {
                return Error(exception.Code);
            }

            // 令牌、角色或区服不可判定与查无订单对外完全一致，避免泄露他人订单是否存在。
            return Error(PurchaseOrderErrorCode.OrderNotFound);
        }

        if (caller == null)
        {
            return PackageIdentityError();
        }


        var order = await service.FindVisibleAsync(caller.WithEnvironment(string.Empty), request.OrderId);
        if (order == null)
        {
            return Error(PurchaseOrderErrorCode.OrderNotFound);
        }

        return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Success(ToSnapshot<PurchaseOrderSnapshotResponse>(order));
    }

    /// <summary>
    /// 分页恢复本人在途订单：首页建立服务端快照，后续页按不透明游标切片；游标过期、被篡改或跨作用域返回 InvalidCursor。
    /// </summary>
    /// <remarks>
    /// Pages the caller's in-flight orders for recovery: the first page builds a server snapshot and later pages slice it by an opaque cursor;
    /// an expired, tampered or cross-scope cursor returns InvalidCursor.
    /// </remarks>
    /// <param name="request">分页请求 / Paging request</param>
    /// <returns>一页在途订单 / One page of in-flight orders</returns>
    [HttpPost("~/api/GamePurchaseOrder/ListPendingOrders")]
    [ProducesResponseType(typeof(HttpJsonResultData<PurchaseOrderPageResponse>), 200)]
    public async Task<HttpJsonResultData<PurchaseOrderPageResponse>> ListPendingOrders([FromBody] ListPendingPurchaseOrdersRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderCaller? caller;
        var limit = request.Limit ?? _contractOptions.DefaultPageLimit;
        try
        {
            if (!string.Equals(request.ProtocolVersion, PurchaseOrderProtocolVersion.Current, StringComparison.Ordinal))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.ProtocolMismatch);
            }

            if (limit <= 0 || limit > _contractOptions.MaxPageLimit)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
            }

            caller = await PurchaseOrderPlayerScope.RequireAsync(this, database,
                PurchaseOrderPlayerScope.ReadCanonicalId(request.PlayerId), PurchaseOrderPlayerScope.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (PurchaseOrderException exception)
        {
            return Error<PurchaseOrderPageResponse>(exception.Code);
        }

        if (caller == null)
        {
            return PackageIdentityError<PurchaseOrderPageResponse>();
        }


        try
        {
            var page = await service.ListPendingAsync(caller.WithEnvironment(string.Empty), request.Cursor, limit);
            return HttpJsonResultData<PurchaseOrderPageResponse>.Success(new PurchaseOrderPageResponse
            {
                AsOf = page.AsOf,
                Items = page.Orders.Select(ToSnapshot<PurchaseOrderSnapshotResponse>).ToList(),
                NextCursor = page.NextCursor,
            });
        }
        catch (PurchaseOrderException exception)
        {
            return Error<PurchaseOrderPageResponse>(exception.Code);
        }
    }

    private async Task<PurchaseOrderCatalogItem> ResolveItemAsync(PurchaseOrderService service, GamePurchaseOrderPolicyEntity policy, PurchaseOrderIntent intent)
    {
        var catalog = await service.FindCatalogAsync(policy.ApplicationId, policy.CatalogVersion);
        if (catalog == null)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.NotConfigured);
        }

        if (catalog.Status != PurchaseOrderCatalogStatus.Enabled)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
        }

        var document = PurchaseOrderCatalogDocument.Parse(catalog.Content);
        if (!string.Equals(document.CatalogVersion, policy.CatalogVersion, StringComparison.Ordinal))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.NotConfigured);
        }

        var candidates = document.ItemsForProduct(intent.ProductId);
        if (candidates.Count != 1)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
        }

        var item = candidates[0];
        if (item.OncePerSeason && !item.SeasonRequired || item.Status != "onSale" || item.ProductType == "subscription"
            || item.PurchaseKind is not (null or "oneTime")
            || item.ProductType == "permanent" && (item.PurchaseKind != "oneTime" || item.Repeatable))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
        }

        var allowedByPolicy = policy.AllowedChannels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(channel => string.Equals(channel, intent.Channel, StringComparison.OrdinalIgnoreCase));
        if (!allowedByPolicy || !item.AllowsChannel(intent.Channel))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ChannelUnavailable);
        }

        var selectionKeys = intent.SelectionJson == null
            ? new List<string>()
            : JsonHelper.Deserialize<SortedDictionary<string, string>>(intent.SelectionJson, JsonSerializerOptions.Default)!.Keys.ToList();
        if (!item.SelectionKeys.OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(selectionKeys.OrderBy(key => key, StringComparer.Ordinal)))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        return item;
    }

    private static T ToSnapshot<T>(GameOrderEntity order) where T : PurchaseOrderSnapshotResponse, new()
    {
        return new T
        {
            OrderId = order.OrderId,
            PlayerId = order.PlayerId,
            AreaId = order.AreaId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ProductId = order.ProductId,
            OfferKey = order.OfferKey,
            Channel = order.PayChannel,
            Env = order.Environment,
            AmountMinor = order.Amount,
            Currency = order.Currency,
            CatalogVersion = order.CatalogVersion,
            ExpiresAt = order.ExpiresAt,
            UpdatedAt = order.UpdateTime ?? order.CreatedTime,
            PaymentState = order.PaymentState,
            DeliveryState = order.DeliveryState,
            RefundState = order.RefundState,
            ReceiptId = order.ReceiptId,
            EntitlementRevision = order.EntitlementRevision,
        };
    }

    private static HttpJsonResultData<T> Error<T>(PurchaseOrderErrorCode code)
    {
        // 文案取自错误码上的双语声明，避免枚举与信封两处漂移。
        return GameApiResult.Error<T>(code, ErrorLocalizer.Localize(code));
    }

    private HttpJsonResultData<PurchaseOrderSnapshotResponse> Error(PurchaseOrderErrorCode code)
    {
        return Error<PurchaseOrderSnapshotResponse>(code);
    }

    /// <summary>包身份不成立时的统一拒绝信封（请求体分包缺失、不可信或与会话绑定不一致）。</summary>
    private static HttpJsonResultData<T> PackageIdentityError<T>()
    {
        return GameApiResult.Error<T>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
    }

    private HttpJsonResultData<PurchaseOrderSnapshotResponse> PackageIdentityError()
    {
        return PackageIdentityError<PurchaseOrderSnapshotResponse>();
    }
}
