namespace GameFrameX.Client.Api.GameWebShop;

/// <summary>固定字段契约，保留原始大小写与拼写。</summary>
internal static class WebShopPaymentFields
{
    // 商城支付协议要求保留此键，清理历史迁移时不得随同删除。
    /// <summary>固定键 <c>RoleId</c>。</summary>
    internal const string PlayerIdentifier = "RoleId";

    /// <summary>固定键 <c>AreaId</c>。</summary>
    internal const string AreaIdentifier = "AreaId";

    /// <summary>固定键 <c>ShopId</c>。</summary>
    internal const string ShopIdentifier = "ShopId";

    /// <summary>固定键 <c>pid</c>。</summary>
    internal const string ProviderIdentifier = "pid";

    /// <summary>固定键 <c>type</c>。</summary>
    internal const string Type = "type";

    /// <summary>固定键 <c>out_trade_no</c>。</summary>
    internal const string MerchantOrderNumber = "out_trade_no";

    /// <summary>固定键 <c>notify_url</c>。</summary>
    internal const string NotifyUrl = "notify_url";

    /// <summary>固定键 <c>return_url</c>。</summary>
    internal const string ReturnUrl = "return_url";

    /// <summary>固定键 <c>param</c>。</summary>
    internal const string Parameter = "param";

    /// <summary>固定键 <c>name</c>。</summary>
    internal const string Name = "name";

    /// <summary>固定键 <c>money</c>。</summary>
    internal const string Money = "money";

    /// <summary>固定键 <c>sign_type</c>。</summary>
    internal const string SignatureType = "sign_type";

    /// <summary>固定键 <c>sign</c>。</summary>
    internal const string Signature = "sign";

    /// <summary>固定键 <c>trade_no</c>。</summary>
    internal const string TransactionNumber = "trade_no";

    /// <summary>固定键 <c>trade_status</c>。</summary>
    internal const string TradeStatus = "trade_status";
}