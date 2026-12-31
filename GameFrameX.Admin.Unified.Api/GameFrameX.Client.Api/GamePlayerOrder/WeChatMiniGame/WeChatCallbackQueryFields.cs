namespace GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;

/// <summary>固定字段契约，保留原始大小写与拼写。</summary>
internal static class WeChatCallbackQueryFields
{
    /// <summary>固定键 <c>timestamp</c>。</summary>
    internal const string Timestamp = "timestamp";

    /// <summary>固定键 <c>nonce</c>。</summary>
    internal const string Nonce = "nonce";

    /// <summary>固定键 <c>signature</c>。</summary>
    internal const string Signature = "signature";

    /// <summary>固定键 <c>msg_signature</c>。</summary>
    internal const string MessageSignature = "msg_signature";

    /// <summary>固定键 <c>echostr</c>。</summary>
    internal const string EchoString = "echostr";
}