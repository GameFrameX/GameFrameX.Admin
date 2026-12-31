namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>固定字段契约，保留原始大小写与拼写。</summary>
internal static class AliPayNotificationFields
{
    /// <summary>固定键 <c>trade_status</c>。</summary>
    internal const string TradeStatus = "trade_status";

    /// <summary>固定键 <c>out_trade_no</c>。</summary>
    internal const string MerchantOrderNumber = "out_trade_no";

    /// <summary>固定键 <c>passback_params</c>。</summary>
    internal const string PassbackParameters = "passback_params";

    /// <summary>固定键 <c>trade_no</c>。</summary>
    internal const string TransactionNumber = "trade_no";

    /// <summary>固定键 <c>total_amount</c>。</summary>
    internal const string TotalAmount = "total_amount";

    /// <summary>固定键 <c>sign</c>。</summary>
    internal const string Signature = "sign";

    /// <summary>固定键 <c>sign_type</c>。</summary>
    internal const string SignatureType = "sign_type";
}