namespace GameFrameX.Client.Api.Services.PublicCallback;

/// <summary>固定报文字段，保留原始大小写，独立于内部成员命名。</summary>
internal static class XsollaNotificationFields
{
    /// <summary>报文字段 <c>order</c>。</summary>
    internal const string Order = "order";

    /// <summary>报文字段 <c>id</c>。</summary>
    internal const string Identifier = "id";

    /// <summary>报文字段 <c>transaction</c>。</summary>
    internal const string Transaction = "transaction";

    /// <summary>报文字段 <c>external_id</c>。</summary>
    internal const string ExternalIdentifier = "external_id";
}