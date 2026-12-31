namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 规范化后的购买意图。
/// </summary>
/// <remarks>
/// Normalized purchase intent.
/// </remarks>
public sealed record GamePlayerOrderIntent
{
    /// <summary>待与验签上下文核对的应用。</summary>
    public long ApplicationId { get; init; }

    /// <summary>待与角色归属核对的账号。</summary>
    public long AccountId { get; init; }

    /// <summary>
    /// 角色内部主键。
    /// </summary>
    /// <remarks>
    /// Player internal primary key.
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
    /// 支付渠道（小写）。
    /// </summary>
    /// <remarks>
    /// Payment channel (lower case).
    /// </remarks>
    public string Channel { get; init; } = string.Empty;

    /// <summary>
    /// 规范化选择项 JSON；没有选择项为空。
    /// </summary>
    /// <remarks>
    /// Canonical selection JSON; null without a selection.
    /// </remarks>
    public string? SelectionJson { get; init; }
}
