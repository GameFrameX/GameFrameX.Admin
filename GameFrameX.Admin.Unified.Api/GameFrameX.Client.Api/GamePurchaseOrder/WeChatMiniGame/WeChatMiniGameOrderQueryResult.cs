namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 虚拟支付订单查询（pay_v2.queryOrder）的结果。
/// </summary>
public sealed class WeChatMiniGameOrderQueryResult
{
    /// <summary>
    /// 是否成功取得订单事实。
    /// </summary>
    public bool Success { get; init; }

    /// <summary>
    /// 微信错误码。
    /// </summary>
    public int ErrorCode { get; init; }

    /// <summary>
    /// 微信错误文案。
    /// </summary>
    public string ErrorMessage { get; init; } = string.Empty;

    /// <summary>
    /// 支付状态：1 未支付，2 已支付。
    /// </summary>
    public int PayState { get; init; }

    /// <summary>查询返回的商品编号。</summary>
    public string ProductId { get; init; } = string.Empty;

    /// <summary>
    /// 发货状态：1 未发货，2 已发货。
    /// </summary>
    public int DeliverState { get; init; }

    /// <summary>
    /// 微信支付交易单号。
    /// </summary>
    public string TransactionId { get; init; } = string.Empty;

    /// <summary>
    /// 微信支付商户单号。
    /// </summary>
    public string MchOrderNo { get; init; } = string.Empty;

    /// <summary>
    /// 支付完成时间（UTC Unix 秒）。
    /// </summary>
    public long PayFinishTime { get; init; }
}
