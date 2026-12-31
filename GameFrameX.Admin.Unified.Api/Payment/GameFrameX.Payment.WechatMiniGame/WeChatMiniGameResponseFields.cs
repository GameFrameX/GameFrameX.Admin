namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>固定报文字段，保留原始大小写，独立于内部成员命名。</summary>
internal static class WeChatMiniGameResponseFields
{
    /// <summary>报文字段 <c>errcode</c>。</summary>
    internal const string ErrorCode = "errcode";

    /// <summary>报文字段 <c>errmsg</c>。</summary>
    internal const string ErrorMessage = "errmsg";

    /// <summary>报文字段 <c>openid</c>。</summary>
    internal const string OpenIdentifier = "openid";

    /// <summary>报文字段 <c>session_key</c>。</summary>
    internal const string SessionKey = "session_key";

    /// <summary>报文字段 <c>unionid</c>。</summary>
    internal const string UnionIdentifier = "unionid";

    /// <summary>报文字段 <c>out_trade_no</c>。</summary>
    internal const string ExternalTradeNumber = "out_trade_no";

    /// <summary>报文字段 <c>product_id</c>。</summary>
    internal const string ProductIdentifier = "product_id";

    /// <summary>报文字段 <c>pay_state</c>。</summary>
    internal const string PayState = "pay_state";

    /// <summary>报文字段 <c>deliver_state</c>。</summary>
    internal const string DeliverState = "deliver_state";

    /// <summary>报文字段 <c>transaction_id</c>。</summary>
    internal const string TransactionIdentifier = "transaction_id";

    /// <summary>报文字段 <c>mch_order_no</c>。</summary>
    internal const string MerchantOrderNumber = "mch_order_no";

    /// <summary>报文字段 <c>pay_finish_time</c>。</summary>
    internal const string PayFinishTime = "pay_finish_time";

    /// <summary>报文字段 <c>access_token</c>。</summary>
    internal const string AccessToken = "access_token";
}