namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 规范化后的购买意图。相同业务输入必然得到相同摘要，摘要相等才允许复用同一客户端请求键。
/// </summary>
/// <remarks>
/// Normalized purchase intent. Identical business input always yields the same digest, and only equal digests allow reusing a client request key.
/// </remarks>
public sealed record PurchaseOrderIntent
{
    /// <summary>
    /// 契约协议版本数值。
    /// </summary>
    /// <remarks>
    /// Numeric contract protocol version.
    /// </remarks>
    public int ProtocolVersion { get; init; }

    /// <summary>
    /// 规范化为小写标准格式的客户端请求键。
    /// </summary>
    /// <remarks>
    /// Client request key normalized to the lower-case standard format.
    /// </remarks>
    public string ClientRequestId { get; init; } = string.Empty;

    /// <summary>
    /// 角色内部主键。
    /// </summary>
    /// <remarks>
    /// Role internal primary key.
    /// </remarks>
    public long PlayerId { get; init; }

    /// <summary>
    /// 区服主键。
    /// </summary>
    /// <remarks>
    /// Area primary key.
    /// </remarks>
    public long AreaId { get; init; }

    /// <summary>
    /// 商品编号。
    /// </summary>
    /// <remarks>
    /// Product identifier.
    /// </remarks>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// 报价键。
    /// </summary>
    /// <remarks>
    /// Offer key.
    /// </remarks>
    public string OfferKey { get; init; } = string.Empty;

    /// <summary>
    /// 支付渠道（小写）。
    /// </summary>
    /// <remarks>
    /// Payment channel (lower case).
    /// </remarks>
    public string Channel { get; init; } = string.Empty;

    /// <summary>
    /// 目录版本。
    /// </summary>
    /// <remarks>
    /// Catalog version.
    /// </remarks>
    public string CatalogVersion { get; init; } = string.Empty;

    /// <summary>
    /// 期次；不分期商品为空。
    /// </summary>
    /// <remarks>
    /// Season identifier; null for non-seasonal items.
    /// </remarks>
    public string? SeasonId { get; init; }

    /// <summary>
    /// 规范化选择项 JSON；没有选择项为空。
    /// </summary>
    /// <remarks>
    /// Canonical selection JSON; null without a selection.
    /// </remarks>
    public string? SelectionJson { get; init; }

    /// <summary>
    /// 客户端展示价提示；不参与意图摘要，只用于与服务端权威价格做一致性核对。
    /// </summary>
    /// <remarks>
    /// Displayed price hint. Excluded from the intent digest and only compared against the authoritative server price.
    /// </remarks>
    public long? DisplayAmountMinor { get; init; }

    /// <summary>
    /// 归一化业务输入的 SHA-256 十六进制摘要。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the normalized business input.
    /// </remarks>
    public string Digest { get; init; } = string.Empty;
}
