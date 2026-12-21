namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 虚拟支付订单查询（pay_v2.queryOrder）的结果。
/// </summary>
/// <remarks>
/// The result of a virtual payment order query (pay_v2.queryOrder).
/// </remarks>
public sealed class WeChatMiniGameOrderQueryResult
{
    /// <summary>
    /// 是否成功取得订单事实。微信返回错误码或返回的外部订单号与查询的不一致时为 false。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether the order facts were obtained. It is false when WeChat returns an error code or an external order number different from the queried one.
    /// </remarks>
    /// <value>是否成功 / Whether the query succeeded</value>
    public bool Success { get; init; }

    /// <summary>
    /// 微信错误码；响应里没有可解析的错误码时为 -1。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat error code; -1 when the response carries no parsable error code.
    /// </remarks>
    /// <value>微信错误码 / WeChat error code</value>
    public int ErrorCode { get; init; }

    /// <summary>
    /// 微信错误文案；响应里没有时为空字符串。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat error message; an empty string when the response carries none.
    /// </remarks>
    /// <value>微信错误文案 / WeChat error message</value>
    public string ErrorMessage { get; init; } = string.Empty;

    /// <summary>
    /// 支付状态：1 未支付，2 已支付；响应里没有可解析的值时为 0。
    /// </summary>
    /// <remarks>
    /// Gets the payment state: 1 unpaid, 2 paid; 0 when the response carries no parsable value.
    /// </remarks>
    /// <value>支付状态 / Payment state</value>
    public int PayState { get; init; }

    /// <summary>查询返回的商品编号。</summary>
    /// <remarks>Product identifier returned by the query.</remarks>
    /// <value>商品编号 / Product identifier</value>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// 发货状态：1 未发货，2 已发货；响应里没有可解析的值时为 0。
    /// </summary>
    /// <remarks>
    /// Gets the delivery state: 1 not delivered, 2 delivered; 0 when the response carries no parsable value.
    /// </remarks>
    /// <value>发货状态 / Delivery state</value>
    public int DeliverState { get; init; }

    /// <summary>
    /// 微信支付交易单号。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat Pay transaction identifier.
    /// </remarks>
    /// <value>微信支付交易单号 / WeChat Pay transaction identifier</value>
    public string TransactionId { get; init; } = string.Empty;

    /// <summary>
    /// 微信支付商户单号。
    /// </summary>
    /// <remarks>
    /// Gets the WeChat Pay merchant order number.
    /// </remarks>
    /// <value>微信支付商户单号 / WeChat Pay merchant order number</value>
    public string MchOrderNo { get; init; } = string.Empty;

    /// <summary>
    /// 支付完成时间（UTC Unix 秒）；响应里没有可解析的值时为 0。
    /// </summary>
    /// <remarks>
    /// Gets the payment completion time (UTC Unix seconds); 0 when the response carries no parsable value.
    /// </remarks>
    /// <value>支付完成时间（UTC Unix 秒） / Payment completion time (UTC Unix seconds)</value>
    public long PayFinishTime { get; init; }
}
