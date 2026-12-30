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
using SqlSugar;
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
            var errorCode = exception.PaymentCode is { } paymentCode ? (int)paymentCode : (int)exception.Code;
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(errorCode, ErrorLocalizer.Localize(errorCode));
        }

        if (caller == null)
        {
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        return await CreateVerifiedAsync(database, service, caller, intent, _clock, _miniGame, _payloadProviders, _httpClientFactory);
    }

    private static async Task<HttpJsonResultData<GamePlayerOrderCreateResponse>> CreateVerifiedAsync(ISqlSugarClient database,
        PurchaseOrderService service, PurchaseOrderCaller caller, PurchaseOrderIntent intent, TimeProvider clock,
        IWeChatMiniGameOptionsProvider miniGame, IEnumerable<IPurchasePaymentPayloadProvider> providers, IHttpClientFactory clients,
        long? expectedPrice = null)
    {
        var policy = await service.FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (policy == null || !policy.IsContractEnabled)
        {
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error((int)PurchaseOrderErrorCode.NotConfigured, ErrorLocalizer.Localize(PurchaseOrderErrorCode.NotConfigured));
        }

        GameOrderEntity order;
        try
        {
            var item = await ResolveItemAsync(service, policy, intent);
            if (caller.WeChatPayerDigest != null && expectedPrice != item.AmountMinor)
            {
                return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error((int)PurchaseOrderErrorCode.InvalidRequest, ErrorLocalizer.Localize(PurchaseOrderErrorCode.InvalidRequest));
            }
            order = await service.CreateAsync(policy, intent, item, caller, miniGame);
        }
        catch (PurchaseOrderException exception)
        {
            var errorCode = exception.PaymentCode is { } paymentCode ? (int)paymentCode : (int)exception.Code;
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Error(errorCode, ErrorLocalizer.Localize(errorCode));
        }

        var snapshot = ToSnapshot<GamePlayerOrderCreateResponse>(order);
        var payable = order.Status == OrderStatusEnum.Unpaid && clock.GetUtcNow().ToUnixTimeSeconds() < order.ExpiresAt;
        if (!payable)
        {
            return HttpJsonResultData<GamePlayerOrderCreateResponse>.Success(snapshot);
        }

        var provider = providers.SingleOrDefault(candidate =>
            string.Equals(candidate.Channel, order.PayChannel, StringComparison.OrdinalIgnoreCase));
        JsonElement? payload = provider == null
            ? null
            : await provider.CreatePayloadAsync(PurchasePaymentOrderMapper.ToContract(order), clients.CreateClient(nameof(PurchaseOrderCursorCodec)), CancellationToken.None);
        if (payload == null)
        {
            // 已经持久化，返回单号供调用方核对，不能假定再次提交仍是同一单。
            var unavailable = HttpJsonResultData<GamePlayerOrderCreateResponse>.Error((int)PurchaseOrderErrorCode.ChannelUnavailable, ErrorLocalizer.Localize(PurchaseOrderErrorCode.ChannelUnavailable));
            unavailable.Data = snapshot;
            return unavailable;
        }

        snapshot.PayPayload = payload;
        snapshot.PayPayloadExpiresAt = order.ExpiresAt;
        return HttpJsonResultData<GamePlayerOrderCreateResponse>.Success(snapshot);
    }

    /// <summary>
    /// 精确查单：只读，不补建订单、不回放支付载荷；不存在与不可见对外等价。
    /// </summary>
    /// <remarks>
    /// Exact order query: read-only, never creates missing orders and never replays payment payloads; absent and invisible are externally equivalent.
    /// </remarks>
    /// <param name="request">查单请求 / Query request</param>
    /// <returns>订单快照或统一的不存在反馈 / Order snapshot or the uniform not-found response</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<PurchaseOrderSnapshotResponse>), 200)]
    public async Task<HttpJsonResultData<PurchaseOrderSnapshotResponse>> QueryOrder([FromBody] GamePlayerOrderQueryRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderCaller? caller;
        try
        {
            caller = await PurchaseOrderPlayerScope.RequireAsync(this, database,
                PurchaseOrderPlayerScope.ReadCanonicalId(request.PlayerId), PurchaseOrderPlayerScope.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (PurchaseOrderException)
        {
            // 令牌、角色或区服不可判定与查无订单对外完全一致，避免泄露他人订单是否存在。
            return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Error((int)PurchaseOrderErrorCode.OrderNotFound, ErrorLocalizer.Localize(PurchaseOrderErrorCode.OrderNotFound));
        }

        if (caller == null)
        {
            return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }


        var order = await service.FindVisibleAsync(caller.WithEnvironment(string.Empty), request.OrderId);
        if (order == null)
        {
            return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Error((int)PurchaseOrderErrorCode.OrderNotFound, ErrorLocalizer.Localize(PurchaseOrderErrorCode.OrderNotFound));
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
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<PurchaseOrderPageResponse>), 200)]
    public async Task<HttpJsonResultData<PurchaseOrderPageResponse>> ListPendingOrders([FromBody] GamePlayerOrderListPendingRequest request)
    {
        var database = PRepository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderCaller? caller;
        var limit = request.Limit ?? _contractOptions.DefaultPageLimit;
        try
        {
            if (limit <= 0 || limit > _contractOptions.MaxPageLimit)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
            }

            caller = await PurchaseOrderPlayerScope.RequireAsync(this, database,
                PurchaseOrderPlayerScope.ReadCanonicalId(request.PlayerId), PurchaseOrderPlayerScope.ReadCanonicalId(request.AreaId), request.PackageId);
        }
        catch (PurchaseOrderException exception)
        {
            return HttpJsonResultData<PurchaseOrderPageResponse>.Error((int)exception.Code, ErrorLocalizer.Localize(exception.Code));
        }

        if (caller == null)
        {
            return HttpJsonResultData<PurchaseOrderPageResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }


        try
        {
            var page = await service.ListPendingAsync(caller.WithEnvironment(string.Empty), request.Cursor, limit);
            return HttpJsonResultData<PurchaseOrderPageResponse>.Success(ToPageResponse(page));
        }
        catch (PurchaseOrderException exception)
        {
            return HttpJsonResultData<PurchaseOrderPageResponse>.Error((int)exception.Code, ErrorLocalizer.Localize(exception.Code));
        }
    }

    private static async Task<PurchaseOrderCatalogItem> ResolveItemAsync(PurchaseOrderService service, GamePurchaseOrderPolicyEntity policy, PurchaseOrderIntent intent)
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

    private static PurchaseOrderPageResponse ToPageResponse(PurchaseOrderPage page)
    {
        return new PurchaseOrderPageResponse
        {
            AsOf = page.AsOf,
            Items = page.Orders.Select(ToSnapshot<PurchaseOrderSnapshotResponse>).ToList(),
            NextCursor = page.NextCursor,
        };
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
            Status = order.Status,
        };
    }
}
