using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 履约通知请求体：一笔已确认支付对应的唯一待发意图及其不可变快照。
/// </summary>
/// <remarks>
/// Fulfillment notification body: the unique delivery intent of one confirmed payment and its immutable snapshot.
/// </remarks>
public sealed class PurchaseOrderFulfillNotification
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>稳定事件号，同一意图的每次重投相同。</summary>
    /// <remarks>Stable event identifier, identical on every redelivery of the same intent.</remarks>
    public string EventId { get; set; } = string.Empty;

    /// <summary>操作类型，固定为 purchase。</summary>
    /// <remarks>Operation type, always purchase.</remarks>
    public string Operation { get; set; } = "purchase";

    /// <summary>应用主键（十进制字符串）。</summary>
    /// <remarks>Application primary key as a decimal string.</remarks>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>区服主键（十进制字符串）。</summary>
    /// <remarks>Area primary key as a decimal string.</remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>交易环境。</summary>
    /// <remarks>Trade environment.</remarks>
    public string Env { get; set; } = string.Empty;

    /// <summary>账号（十进制字符串）。</summary>
    /// <remarks>Account as a decimal string.</remarks>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>角色（十进制字符串）。</summary>
    /// <remarks>Role as a decimal string.</remarks>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>公开单号。</summary>
    /// <remarks>Public order identifier.</remarks>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>待发意图键。</summary>
    /// <remarks>Delivery intent key.</remarks>
    public string FulfillmentKey { get; set; } = string.Empty;

    /// <summary>渠道交易号引用。</summary>
    /// <remarks>Channel transaction reference.</remarks>
    public string? ProviderTransactionRef { get; set; }

    /// <summary>支付渠道。</summary>
    /// <remarks>Payment channel.</remarks>
    public string Channel { get; set; } = string.Empty;

    /// <summary>商品编号。</summary>
    /// <remarks>Product identifier.</remarks>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>报价键。</summary>
    /// <remarks>Offer key.</remarks>
    public string OfferKey { get; set; } = string.Empty;

    /// <summary>商品类型，决定游戏服的发放解释器。</summary>
    /// <remarks>Product type deciding the game-server grant interpreter.</remarks>
    public string ProductType { get; set; } = string.Empty;

    /// <summary>权威金额（整数最小货币单位）。</summary>
    /// <remarks>Authoritative amount in integer minor currency units.</remarks>
    public long AmountMinor { get; set; }

    /// <summary>ISO 4217 币种。</summary>
    /// <remarks>ISO 4217 currency.</remarks>
    public string Currency { get; set; } = string.Empty;

    /// <summary>建单时的目录版本。</summary>
    /// <remarks>Catalog version at creation time.</remarks>
    public string CatalogVersion { get; set; } = string.Empty;

    /// <summary>目录商品清单摘要。</summary>
    /// <remarks>Catalog item list digest.</remarks>
    public string CatalogDigest { get; set; } = string.Empty;

    /// <summary>冻结期次；不分期为空。</summary>
    /// <remarks>Frozen season; null for non-seasonal items.</remarks>
    public string? SeasonId { get; set; }
    public long SeasonStartAt { get; set; }
    public long SeasonEndAt { get; set; }
    public long PaymentObservedAt { get; set; }


    /// <summary>规范化选择项；没有为空。</summary>
    /// <remarks>Canonical selection; null when absent.</remarks>
    public JsonElement? Selection { get; set; }

    /// <summary>不可变发放规格。</summary>
    /// <remarks>Immutable grant specification.</remarks>
    public JsonElement GrantSpec { get; set; }

    /// <summary>发放规格摘要。</summary>
    /// <remarks>Grant specification digest.</remarks>
    public string GrantDigest { get; set; } = string.Empty;

    /// <summary>支付确认时间（UTC Unix 秒）。</summary>
    /// <remarks>Payment confirmation time (UTC Unix seconds).</remarks>
    public long PaidAt { get; set; }
}
