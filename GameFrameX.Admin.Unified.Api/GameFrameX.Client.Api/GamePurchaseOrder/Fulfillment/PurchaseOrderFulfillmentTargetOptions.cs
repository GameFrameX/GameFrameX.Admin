namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 一个履约签名目标：某应用、环境与区服范围使用的密钥标识与私钥。私钥只存在于服务端配置，不进数据库、不下发客户端。
/// </summary>
/// <remarks>
/// One fulfillment signing target: the key identifier and private key used for an application, environment and area scope.
/// The private key lives only in server configuration and never enters the database or reaches clients.
/// </remarks>
public sealed class PurchaseOrderFulfillmentTargetOptions
{
    /// <summary>
    /// 应用主键。
    /// </summary>
    /// <remarks>
    /// Application primary key.
    /// </remarks>
    public long ApplicationId { get; set; }

    /// <summary>
    /// 区服主键；0 表示该应用与环境下的全部区服。
    /// </summary>
    /// <remarks>
    /// Area primary key; 0 denotes all areas of the application and environment.
    /// </remarks>
    public long AreaId { get; set; }

    /// <summary>
    /// 交易环境。
    /// </summary>
    /// <remarks>
    /// Trade environment.
    /// </remarks>
    public string Environment { get; set; } = string.Empty;

    /// <summary>
    /// 密钥标识，随通知发送供接收方选择公钥。
    /// </summary>
    /// <remarks>
    /// Key identifier sent with the notification so the receiver picks the public key.
    /// </remarks>
    public string Kid { get; set; } = string.Empty;

    /// <summary>
    /// PKCS#8 私钥 PEM。
    /// </summary>
    /// <remarks>
    /// PKCS#8 private PEM.
    /// </remarks>
    public string PrivateKeyPem { get; set; } = string.Empty;
}
