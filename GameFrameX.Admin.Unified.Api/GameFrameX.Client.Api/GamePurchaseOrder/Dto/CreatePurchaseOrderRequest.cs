using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>
/// 玩家直连建单请求。金额、币种、奖励和账号均不接受客户端声明，全部取自认证上下文与权威目录。
/// </summary>
/// <remarks>
/// Player-direct create-order request. Amount, currency, rewards and account are never taken from the client;
/// they all come from the authenticated context and the authoritative catalog.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreatePurchaseOrderRequest : PurchasePlayerRequest
{
    /// <summary>
    /// 契约协议版本，当前为 <c>"1"</c>。
    /// </summary>
    /// <remarks>
    /// Contract protocol version, currently <c>"1"</c>.
    /// </remarks>
    public string ProtocolVersion { get; set; } = string.Empty;

    /// <summary>
    /// 一次购买意图的随机 UUID（标准 36 字符格式），由客户端在首次请求前持久保存；回包丢失时以同一键重放。
    /// </summary>
    /// <remarks>
    /// Random UUID (standard 36-character format) of one purchase intent, persisted by the client before the first request;
    /// replay with the same key when the response is lost.
    /// </remarks>
    public string ClientRequestId { get; set; } = string.Empty;

    /// <summary>
    /// 当前区服的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the current area.
    /// </remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>
    /// 目录商品编号。
    /// </summary>
    /// <remarks>
    /// Catalog product identifier.
    /// </remarks>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 报价键，用于在同一商品的多个报价之间消歧。
    /// </summary>
    /// <remarks>
    /// Offer key used to disambiguate between multiple offers of the same product.
    /// </remarks>
    public string OfferKey { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道标识（小写）。
    /// </summary>
    /// <remarks>
    /// Payment channel identifier (lower case).
    /// </remarks>
    public string Channel { get; set; } = string.Empty;

    /// <summary>
    /// 客户端展示的目录版本；与服务端生效版本不一致时拒绝建单。
    /// </summary>
    /// <remarks>
    /// Catalog version displayed by the client; order creation is rejected when it differs from the effective server version.
    /// </remarks>
    public string CatalogVersion { get; set; } = string.Empty;

    /// <summary>
    /// 冻结的期次；仅分期商品必填。
    /// </summary>
    /// <remarks>
    /// Frozen season identifier; required only for seasonal items.
    /// </remarks>
    public string? SeasonId { get; set; }

    /// <summary>
    /// 选择项（键为目录声明的选择键，值为字符串）；目录未声明的键会被拒绝。
    /// </summary>
    /// <remarks>
    /// Selection entries keyed by the selection keys declared in the catalog; keys not declared are rejected.
    /// </remarks>
    public IDictionary<string, string>? Selection { get; set; }

    /// <summary>
    /// 客户端展示价的整数最小货币单位，仅作一致性提示；与目录不一致时拒绝建单。
    /// </summary>
    /// <remarks>
    /// Displayed price in integer minor currency units, used only as a consistency hint; a mismatch with the catalog rejects order creation.
    /// </remarks>
    public long? DisplayAmountMinor { get; set; }
}
