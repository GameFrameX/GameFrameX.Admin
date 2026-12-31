namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 权威目录中的一个可售条目：由商品编号与报价键唯一确定，保存权威价格、渠道、可售条件与不可变发放规格。
/// </summary>
/// <remarks>
/// One sellable entry of the authoritative catalog: uniquely identified by product identifier and offer key, holding the authoritative price,
/// channels, sale conditions and the immutable grant specification.
/// </remarks>
public sealed class GamePlayerOrderCatalogItem
{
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
    /// 商品类型，决定游戏服的发放解释器。
    /// </summary>
    /// <remarks>
    /// Product type deciding the game-server grant interpreter.
    /// </remarks>
    public string ProductType { get; init; } = string.Empty;

    /// <summary>永久权益必须明确声明一次性购买。</summary>
    public string? PurchaseKind { get; init; }

    /// <summary>
    /// 价档标识，仅作追溯。
    /// </summary>
    /// <remarks>
    /// Price tier identifier for traceability only.
    /// </remarks>
    public string PriceTierId { get; init; } = string.Empty;

    /// <summary>
    /// 权威金额（整数最小货币单位）。
    /// </summary>
    /// <remarks>
    /// Authoritative amount in integer minor currency units.
    /// </remarks>
    public long AmountMinor { get; init; }

    /// <summary>
    /// ISO 4217 币种。
    /// </summary>
    /// <remarks>
    /// ISO 4217 currency code.
    /// </remarks>
    public string Currency { get; init; } = string.Empty;

    /// <summary>
    /// 允许的支付渠道。
    /// </summary>
    /// <remarks>
    /// Allowed payment channels.
    /// </remarks>
    public IReadOnlyList<string> Channels { get; init; } = Array.Empty<string>();

    /// <summary>
    /// 是否允许同一角色重复购买。
    /// </summary>
    /// <remarks>
    /// Whether the same player may purchase repeatedly.
    /// </remarks>
    public bool Repeatable { get; init; }

    /// <summary>
    /// 是否为按角色加期次的一次性权益。
    /// </summary>
    /// <remarks>
    /// Whether the item is a one-time entitlement per player and season.
    /// </remarks>
    public bool OncePerSeason { get; init; }

    /// <summary>
    /// 建单是否必须提供期次。
    /// </summary>
    /// <remarks>
    /// Whether a season identifier is required to create an order.
    /// </remarks>
    public bool SeasonRequired { get; init; }

    /// <summary>
    /// 建单必须提供的选择键。
    /// </summary>
    /// <remarks>
    /// Selection keys that must be supplied when creating an order.
    /// </remarks>
    public IReadOnlyList<string> SelectionKeys { get; init; } = Array.Empty<string>();

    /// <summary>
    /// 在途占位的互斥组；为空不占位。
    /// </summary>
    /// <remarks>
    /// Exclusivity group for the in-flight placeholder; null disables the placeholder.
    /// </remarks>
    public string? ExclusivityGroup { get; init; }

    /// <summary>
    /// 上架状态：onSale、offSale 或 historical。
    /// </summary>
    /// <remarks>
    /// Sale status: onSale, offSale or historical.
    /// </remarks>
    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// 规范化后的不可变发放规格 JSON。
    /// </summary>
    /// <remarks>
    /// Canonical immutable grant specification JSON.
    /// </remarks>
    public string GrantSpecJson { get; init; } = string.Empty;

    /// <summary>
    /// 发放规格的 SHA-256 十六进制摘要。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the grant specification.
    /// </remarks>
    public string GrantDigest { get; init; } = string.Empty;

    /// <summary>
    /// 渠道标识是否在该条目允许范围内（忽略大小写）。
    /// </summary>
    /// <remarks>
    /// Determines whether a channel is allowed by this entry, ignoring case.
    /// </remarks>
    /// <param name="channel">渠道标识 / Channel identifier</param>
    /// <returns>允许返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when allowed; otherwise <c>false</c></returns>
    public bool AllowsChannel(string channel)
    {
        return Channels.Contains(channel, StringComparer.OrdinalIgnoreCase);
    }
}
