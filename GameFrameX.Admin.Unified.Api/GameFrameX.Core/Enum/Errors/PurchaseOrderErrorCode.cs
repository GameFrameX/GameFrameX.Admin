namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// 游戏交易域玩家直连订单契约错误码（段 702，见 <see cref="ErrorSegmentRegistry"/>）。
/// </summary>
/// <remarks>
/// Error codes of the player-direct purchase order contract in the game trade domain (segment 702, see <see cref="ErrorSegmentRegistry"/>).
/// </remarks>
public enum PurchaseOrderErrorCode
{
    /// <summary>
    /// 请求参数或协议版本无效。
    /// </summary>
    /// <remarks>
    /// Invalid request parameters or protocol version.
    /// </remarks>
    [ErrorText("请求参数或协议版本无效", "Invalid purchase order request")]
    InvalidRequest = 70200001,

    /// <summary>
    /// 玩家会话缺失或已过期，刷新本人凭据后以原请求键重试。
    /// </summary>
    /// <remarks>
    /// Player session is missing or expired; refresh the player credentials and retry with the original request key.
    /// </remarks>
    [ErrorText("玩家会话已过期，请刷新后重试", "Player session expired")]
    AuthExpired = 70200002,

    /// <summary>
    /// 角色、区服或应用与当前登录身份不一致。
    /// </summary>
    /// <remarks>
    /// Role, area or application does not match the current login identity.
    /// </remarks>
    [ErrorText("角色、区服或应用与当前登录身份不一致", "Role, area or application does not match the current identity")]
    ScopeMismatch = 70200003,

    /// <summary>
    /// 订单不存在或对当前身份不可见；两种情况对外等价。
    /// </summary>
    /// <remarks>
    /// Order does not exist or is not visible to the current identity; both cases are externally equivalent.
    /// </remarks>
    [ErrorText("订单不存在或不可见", "Order not found")]
    OrderNotFound = 70200004,

    /// <summary>
    /// 同一客户端请求键已绑定不同的购买意图，调用方应终止此键。
    /// </summary>
    /// <remarks>
    /// The client request key is already bound to a different purchase intent; the caller must abandon this key.
    /// </remarks>
    [ErrorText("同一请求键已绑定不同的购买意图", "The request key is already bound to a different purchase intent")]
    IntentConflict = 70200005,

    /// <summary>
    /// 商品价格或目录版本已变化，调用方应刷新商品后重新确认。
    /// </summary>
    /// <remarks>
    /// Price or catalog version changed; the caller should refresh the catalog and confirm again.
    /// </remarks>
    [ErrorText("商品价格或目录已变化，请刷新后重试", "Price or catalog changed, refresh and retry")]
    PriceChanged = 70200006,

    /// <summary>
    /// 商品当前不可购买（未映射、停售、缺少消歧或不满足可售条件）。
    /// </summary>
    /// <remarks>
    /// Offer is unavailable (unmapped, off sale, ambiguous or failing sale conditions).
    /// </remarks>
    [ErrorText("商品当前不可购买", "Offer is unavailable")]
    OfferUnavailable = 70200007,

    /// <summary>
    /// 支付渠道当前不可用，建单阶段禁止拉起支付。
    /// </summary>
    /// <remarks>
    /// Payment channel is unavailable; launching payment is forbidden at order creation.
    /// </remarks>
    [ErrorText("支付渠道当前不可用", "Payment channel is unavailable")]
    ChannelUnavailable = 70200008,

    /// <summary>
    /// 分页游标无效、被篡改或已过期，调用方应保留已知单号并从首页重取。
    /// </summary>
    /// <remarks>
    /// Page cursor is invalid, tampered or expired; keep known order identifiers and restart from the first page.
    /// </remarks>
    [ErrorText("分页游标无效或已过期", "Page cursor is invalid or expired")]
    InvalidCursor = 70200009,

    /// <summary>
    /// 请求过于频繁，按退避时间重试。
    /// </summary>
    /// <remarks>
    /// Too many requests; retry after the back-off time.
    /// </remarks>
    [ErrorText("请求过于频繁，请稍后重试", "Too many requests")]
    RateLimited = 70200010,

    /// <summary>
    /// 服务暂时不可用，可有界重试。
    /// </summary>
    /// <remarks>
    /// Service temporarily unavailable; bounded retry is allowed.
    /// </remarks>
    [ErrorText("服务暂时不可用，请稍后重试", "Service temporarily unavailable")]
    TemporarilyUnavailable = 70200011,

    /// <summary>
    /// 协议版本不兼容，调用方不得继续付款或结案。
    /// </summary>
    /// <remarks>
    /// Protocol version mismatch; the caller must neither pay nor close the order.
    /// </remarks>
    [ErrorText("协议版本不兼容", "Protocol version mismatch")]
    ProtocolMismatch = 70200012,

    /// <summary>
    /// 订单契约尚未对当前应用或区服开放。
    /// </summary>
    /// <remarks>
    /// The purchase order contract is not configured for the current application or area.
    /// </remarks>
    [ErrorText("订单服务尚未对当前应用开放", "Purchase order service is not configured for this application")]
    NotConfigured = 70200013,

    /// <summary>U2 候选商品暂缓新购；既有订单与权益仍可恢复。</summary>
    [ErrorText("该商品暂缓新购；已付订单、余额和已购权益仍可查询与恢复", "New purchases are paused; existing paid orders and entitlements remain recoverable")]
    PurchasePaused = 70200014,
}
