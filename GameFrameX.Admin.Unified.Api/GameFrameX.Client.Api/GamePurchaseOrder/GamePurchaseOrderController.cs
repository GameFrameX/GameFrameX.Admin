using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Result;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder;

/// <summary>
/// 玩家直连订单契约入口（POST /api/GamePurchaseOrder/{action}）：建单、精确查单与在途分页恢复。
/// <para>沿用宿主的协议头、传输签名与玩家短期令牌；只对已发布协议开关的应用开放。建单不访问游戏服，渠道载荷在订单持久化之后生成。</para>
/// </summary>
/// <remarks>
/// Player-direct purchase order contract entry (POST /api/GamePurchaseOrder/{action}): create, exact query and in-flight paging recovery.
/// It relies on the host protocol header, transport signature and the player's short-lived token, opens only for applications with a published
/// policy, never calls the game server during creation and generates the channel payload only after the order is persisted.
/// </remarks>
public sealed class GamePurchaseOrderController : BaseController
{
    private readonly SqlSugarRepository<GamePurchaseOrderEntity> _repository;
    private readonly IReadOnlyList<IPurchasePaymentPayloadProvider> _payloadProviders;
    private readonly PurchaseOrderContractOptions _contractOptions;
    private readonly TimeProvider _clock;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// 创建控制器。
    /// </summary>
    /// <remarks>
    /// Creates the controller.
    /// </remarks>
    /// <param name="repository">直连订单仓储 / Direct order repository</param>
    /// <param name="payloadProviders">按渠道注册的支付载荷提供者 / Registered payment payload providers per channel</param>
    /// <param name="contractOptions">契约配置 / Contract options</param>
    /// <param name="clock">时钟 / Clock</param>
    /// <param name="httpClientFactory">HTTP 客户端工厂，仅供载荷提供者调用渠道 / HTTP client factory used only by payload providers to call channels</param>
    public GamePurchaseOrderController(
        SqlSugarRepository<GamePurchaseOrderEntity> repository,
        IEnumerable<IPurchasePaymentPayloadProvider> payloadProviders,
        IOptions<PurchaseOrderContractOptions> contractOptions,
        TimeProvider clock,
        IHttpClientFactory httpClientFactory)
    {
        _repository = repository;
        _payloadProviders = payloadProviders.ToArray();
        _contractOptions = contractOptions.Value;
        _clock = clock;
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// 幂等建单：金额与奖励取自权威目录，账号与应用取自认证上下文；同一请求键同意图返回原订单，意图不同返回 IntentConflict。
    /// 订单与载荷过期后回放不再返回支付载荷；渠道不可用时订单仍已持久化并随错误信封返回快照。
    /// </summary>
    /// <remarks>
    /// Idempotent order creation: amount and rewards come from the authoritative catalog, account and application from the authenticated context.
    /// The same request key with the same intent returns the original order and a different intent returns IntentConflict.
    /// Replays after the order or payload expired return no payment payload; when the channel is unavailable the order is still persisted
    /// and its snapshot is returned with the error envelope.
    /// </remarks>
    /// <param name="request">建单请求 / Create-order request</param>
    /// <returns>订单快照，或携带快照的业务拒绝信封 / Order snapshot, or a business rejection envelope carrying the snapshot</returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<PurchaseOrderSnapshotResponse>), 200)]
    public async Task<HttpJsonResultData<PurchaseOrderSnapshotResponse>> CreateOrder([FromBody] CreatePurchaseOrderRequest request)
    {
        var database = _repository.AsSugarClient();
        var service = new PurchaseOrderService(database, _contractOptions, _clock);
        PurchaseOrderIntent intent;
        PurchaseOrderCaller? caller;
        try
        {
            intent = PurchaseOrderIntentParser.Parse(request);
            caller = await PurchaseOrderPlayerScope.RequireAsync(this, database, intent.PlayerId, intent.AreaId, request.PackageId);
        }
        catch (PurchaseOrderException exception)
        {
            return Error(exception.Code);
        }

        if (caller == null)
        {
            return PackageIdentityError();
        }

        var policy = await service.FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (_contractOptions.WeChatMiniGames.Any(option => option.ApplicationId == caller.ApplicationId && option.RequirePurchaseEnvelope &&
            (option.PackageId == null || option.PackageId == request.PackageId)) ||
            policy == null || !policy.IsContractEnabled || !PurchaseOrderEnvironment.IsDefined(policy.Environment) ||
            (caller.PurchaseEnvironment != null && policy.Environment != caller.PurchaseEnvironment))
        {
            return Error(PurchaseOrderErrorCode.NotConfigured);
        }

        var scope = caller.WithEnvironment(policy.Environment);
        var existing = await service.FindByRequestKeyAsync(scope, intent.ClientRequestId);
        GamePurchaseOrderEntity order;
        if (existing != null)
        {
            if (existing.IntentDigest != intent.Digest)
            {
                return Error(PurchaseOrderErrorCode.IntentConflict);
            }

            order = existing;
        }
        else
        {
            PurchaseOrderCatalogItem item;
            try
            {
                item = await ResolveItemAsync(service, policy, intent);
            }
            catch (PurchaseOrderException exception)
            {
                return Error(exception.Code);
            }

            if (await U2PurchaseSafetyGate.IsTargetApplicationAsync(database, caller.ApplicationId) &&
                U2PurchaseSafetyGate.BlocksNewPurchase(item, policy.Environment))
                return Error(PurchaseOrderErrorCode.PurchasePaused);

            try
            {
                order = await service.CreateAsync(scope, policy, intent, item, caller);
            }
            catch (PurchaseOrderException exception)
            {
                return Error(exception.Code);
            }

            if (order.IntentDigest != intent.Digest)
            {
                return Error(PurchaseOrderErrorCode.IntentConflict);
            }
        }

        var snapshot = ToSnapshot(order, intent.ClientRequestId);
        var payable = order.PaymentState == PurchaseOrderPaymentState.PendingPayment && _clock.GetUtcNow().ToUnixTimeSeconds() < order.ExpiresAt;
        if (!payable)
        {
            return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Success(snapshot);
        }

        // Replaying an old pending order must not mint a fresh payload after this local candidate was paused.
        if (await U2PurchaseSafetyGate.IsTargetApplicationAsync(database, caller.ApplicationId) &&
            U2PurchaseSafetyGate.BlocksHistoricalPendingPayload(order))
        {
            var paused = Error(PurchaseOrderErrorCode.PurchasePaused);
            paused.Data = snapshot;
            return paused;
        }

        var provider = _payloadProviders.SingleOrDefault(candidate =>
            string.Equals(candidate.Channel, order.Channel, StringComparison.OrdinalIgnoreCase));
        JsonElement? payload = provider == null
            ? null
            : await provider.CreatePayloadAsync(PurchasePaymentOrderMapper.ToContract(order), _httpClientFactory.CreateClient(nameof(PurchaseOrderCursorCodec)), CancellationToken.None);
        if (payload == null)
        {
            // 意图已持久化：渠道恢复后客户端以原键重放即可取得载荷，不得换键再下单。
            var unavailable = GameApiResult.Error<PurchaseOrderSnapshotResponse>(PurchaseOrderErrorCode.ChannelUnavailable, "支付渠道当前不可用");
            unavailable.Data = snapshot;
            return unavailable;
        }

        snapshot.PayPayload = payload;
        snapshot.PayPayloadExpiresAt = order.ExpiresAt;
        return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Success(snapshot);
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
    public async Task<HttpJsonResultData<PurchaseOrderSnapshotResponse>> QueryOrder([FromBody] QueryPurchaseOrderRequest request)
    {
        var database = _repository.AsSugarClient();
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

        var policy = await service.FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (_contractOptions.WeChatMiniGames.Any(option => option.ApplicationId == caller.ApplicationId && option.RequirePurchaseEnvelope &&
            (option.PackageId == null || option.PackageId == request.PackageId)) ||
            policy == null || !PurchaseOrderEnvironment.IsDefined(policy.Environment) ||
            (caller.PurchaseEnvironment != null && policy.Environment != caller.PurchaseEnvironment))
        {
            return Error(PurchaseOrderErrorCode.OrderNotFound);
        }

        var order = await service.FindVisibleAsync(caller.WithEnvironment(policy.Environment), request.OrderId);
        if (order == null)
        {
            return Error(PurchaseOrderErrorCode.OrderNotFound);
        }

        return HttpJsonResultData<PurchaseOrderSnapshotResponse>.Success(ToSnapshot(order, null));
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
    public async Task<HttpJsonResultData<PurchaseOrderPageResponse>> ListPendingOrders([FromBody] ListPendingPurchaseOrdersRequest request)
    {
        var database = _repository.AsSugarClient();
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

        var policy = await service.FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (_contractOptions.WeChatMiniGames.Any(option => option.ApplicationId == caller.ApplicationId && option.RequirePurchaseEnvelope &&
            (option.PackageId == null || option.PackageId == request.PackageId)) ||
            policy == null || !PurchaseOrderEnvironment.IsDefined(policy.Environment) ||
            (caller.PurchaseEnvironment != null && policy.Environment != caller.PurchaseEnvironment))
        {
            return Error<PurchaseOrderPageResponse>(PurchaseOrderErrorCode.NotConfigured);
        }

        try
        {
            var page = await service.ListPendingAsync(caller.WithEnvironment(policy.Environment), request.Cursor, limit);
            return HttpJsonResultData<PurchaseOrderPageResponse>.Success(new PurchaseOrderPageResponse
            {
                AsOf = page.AsOf,
                Items = page.Orders.Select(order => ToSnapshot(order, null)).ToList(),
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
        if (!string.Equals(intent.CatalogVersion, policy.CatalogVersion, StringComparison.Ordinal))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.PriceChanged);
        }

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
        var candidates = document.ItemsForProduct(intent.ProductId);
        var item = candidates.Count == 1 && intent.OfferKey.Length == 0
            ? candidates[0]
            : candidates.SingleOrDefault(candidate => string.Equals(candidate.OfferKey, intent.OfferKey, StringComparison.Ordinal));
        if (item == null || item.Status != "onSale" || item.ProductType == "subscription"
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

        // 客户端展示价只作一致性提示：与服务端价格不一致时拒绝建单，但绝不以客户端值定价。
        if (intent.DisplayAmountMinor is { } displayed && displayed != item.AmountMinor)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.PriceChanged);
        }

        if (item.SeasonRequired != (intent.SeasonId != null))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var selectionKeys = intent.SelectionJson == null
            ? new List<string>()
            : JsonHelper.Deserialize<SortedDictionary<string, string>>(intent.SelectionJson, JsonSerializerOptions.Default)!.Keys.ToList();
        if (!item.SelectionKeys.OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(selectionKeys.OrderBy(key => key, StringComparer.Ordinal)))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        if (intent.OfferKey.Length == 0 && candidates.Count > 1)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
        }

        return item;
    }

    private PurchaseOrderSnapshotResponse ToSnapshot(GamePurchaseOrderEntity order, string? clientRequestId)
    {
        return new PurchaseOrderSnapshotResponse
        {
            OrderId = order.PublicOrderId,
            ClientRequestId = clientRequestId,
            PlayerId = order.PlayerId,
            AreaId = order.AreaId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ProductId = order.ProductId,
            OfferKey = order.OfferKey,
            Channel = order.Channel,
            Env = order.Environment,
            AmountMinor = order.AmountMinor,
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
