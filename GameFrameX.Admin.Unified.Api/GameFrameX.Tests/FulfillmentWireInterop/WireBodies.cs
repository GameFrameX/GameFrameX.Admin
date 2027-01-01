using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;

namespace FulfillmentWireInterop;

/// <summary>场景使用的三个线协议请求的构造与分类；联调与自检共用。</summary>
internal sealed class WireBodies
{
    public const string Channel = "wechatminigame";
    public const string Platform = "android";
    public const string AccountId = "1001";
    public const long PlayerId = 2001;
    public const string GemCurrencyGrantSpec = "{\"currencyAmount\":160,\"currencyId\":\"Gem\",\"grantKind\":\"typed\",\"rewardType\":\"offerCurrency\"}";
    public const string BattlePassGrantSpec = "{\"battlepassTypeId\":\"normal\",\"extraLevels\":0,\"grantKind\":\"typed\",\"rewardId\":\"offer_AdvancedBattlePass\",\"rewardType\":\"offerPremiumBattlepass\",\"tier\":\"advanced\"}";
    public const long PaidAt = 1766966400;

    private readonly WireTarget _target;

    public WireBodies(WireTarget target)
    {
        _target = target;
    }

    /// <summary>空道具明细的意图摘要：sha256("[]")，小写十六进制。</summary>
    public static string EmptyItemsDigest => GamePlayerOrderCanonicalJson.Sha256Hex("[]");

    public static string WrongDigest => GamePlayerOrderCanonicalJson.Sha256Hex("[1]");

    public static string PurchaseKey(string orderId)
    {
        return $"purchase:12001:{orderId}";
    }

    public static string RefundKey(string orderId)
    {
        return $"refund:12001:{orderId}";
    }

    public GamePlayerOrderSendItemRequest Grant(string orderId, long productId, long amountMinor, string grantSpec, string transactionReference, string? digest = null)
    {
        return new GamePlayerOrderSendItemRequest
        {
            IdempotencyKey = PurchaseKey(orderId),
            ApplicationId = _target.ApplicationId,
            AreaId = _target.AreaId,
            AccountId = AccountId,
            PlayerId = PlayerId,
            IsRecharge = true,
            OrderId = orderId,
            ProductId = productId,
            Items = new List<PropertyItemResponse>(),
            GrantDigest = digest ?? EmptyItemsDigest,
            Amount = (uint)amountMinor,
            Channel = Channel,
            PayChannel = Channel,
            Platform = Platform,
            IsSandbox = _target.IsSandbox,
            GrantSpec = grantSpec,
            PaidAt = PaidAt,
            TransactionReference = transactionReference
        };
    }

    public GamePlayerOrderQueryDeliveryRequest Query(string orderId, string? digest = null)
    {
        return new GamePlayerOrderQueryDeliveryRequest
        {
            IdempotencyKey = PurchaseKey(orderId),
            OrderId = orderId,
            PlayerId = PlayerId,
            GrantDigest = digest ?? EmptyItemsDigest
        };
    }

    public GamePlayerOrderRefundRequest Refund(string orderId, long productId, long amountMinor, string grantSpec)
    {
        return new GamePlayerOrderRefundRequest
        {
            IdempotencyKey = RefundKey(orderId),
            ApplicationId = _target.ApplicationId,
            AreaId = _target.AreaId,
            AccountId = AccountId,
            PlayerId = PlayerId,
            IsRecharge = true,
            ProductId = productId,
            OrderId = orderId,
            Items = new List<PropertyItemResponse>(),
            GrantDigest = EmptyItemsDigest,
            Amount = (uint)amountMinor,
            Channel = Channel,
            PayChannel = Channel,
            Platform = Platform,
            IsSandbox = _target.IsSandbox,
            Reason = "interop"
        };
    }

    public static FulfillmentVerdict Classify(FulfillmentResponse response, string idempotencyKey, string orderId, FulfillmentOperation operation, string expectedDigest)
    {
        return FulfillmentVerdictRules.Classify(response,
            new GamePlayerOrderFulfillmentEntity { IdempotencyKey = idempotencyKey },
            new GamePlayerOrderEntity { OrderId = orderId }, operation, expectedDigest);
    }
}