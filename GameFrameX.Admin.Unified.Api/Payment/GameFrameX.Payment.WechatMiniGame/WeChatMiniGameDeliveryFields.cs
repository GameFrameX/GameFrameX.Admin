namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>固定报文字段，保留原始大小写，独立于内部成员命名。</summary>
public static class WeChatMiniGameDeliveryFields
{
    /// <summary>报文字段 <c>Encrypt</c>。</summary>
    public const string Encrypt = "Encrypt";

    /// <summary>报文字段 <c>Event</c>。</summary>
    public const string Event = "Event";

    /// <summary>报文字段 <c>MiniGame</c>。</summary>
    public const string MiniGame = "MiniGame";

    /// <summary>报文字段 <c>Payload</c>。</summary>
    public const string Payload = "Payload";

    /// <summary>报文字段 <c>PayEventSig</c>。</summary>
    public const string PaymentEventSignature = "PayEventSig";

    /// <summary>报文字段 <c>OutTradeNo</c>。</summary>
    public const string ExternalTradeNumber = "OutTradeNo";

    /// <summary>报文字段 <c>GoodsInfo</c>。</summary>
    public const string GoodsInfo = "GoodsInfo";

    /// <summary>报文字段 <c>ActualPrice</c>。</summary>
    public const string ActualPrice = "ActualPrice";

    /// <summary>报文字段 <c>ProductId</c>。</summary>
    public const string ProductIdentifier = "ProductId";

    /// <summary>报文字段 <c>WeChatPayInfo</c>。</summary>
    public const string WeChatPayInfo = "WeChatPayInfo";

    /// <summary>报文字段 <c>TransactionId</c>。</summary>
    public const string TransactionIdentifier = "TransactionId";

    /// <summary>报文字段 <c>OpenId</c>。</summary>
    public const string OpenIdentifier = "OpenId";

    /// <summary>报文字段 <c>Quantity</c>。</summary>
    public const string Quantity = "Quantity";

    /// <summary>报文字段 <c>ZoneId</c>。</summary>
    public const string ZoneIdentifier = "ZoneId";

    /// <summary>报文字段 <c>Env</c>。</summary>
    public const string Environment = "Env";
}