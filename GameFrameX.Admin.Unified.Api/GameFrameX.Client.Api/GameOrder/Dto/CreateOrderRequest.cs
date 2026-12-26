using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GameOrder.Dto;

/// <summary>
/// 玩家直连建单请求。应用签名覆盖请求正文。账号仅定位订单归属，金额、币种和奖励均来自权威目录。
/// </summary>
/// <remarks>
/// Player-direct create-order request. The application signs the body. Account ownership is verified against the role and area. Pricing and grants come from the catalog.
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateOrderRequest : PurchasePlayerRequest
{
    /// <summary>应用主键，必须与签名密钥所属应用相同。</summary>
    [JsonConverter(typeof(PurchaseApplicationIdentifierConverter))]
    public long AppId { get; set; }

    /// <summary>角色所属账号的规范十进制字符串，不作为身份凭证。</summary>
    public string AccountId { get; set; } = string.Empty;

    // 旧客户端仍会签入此键。验签后只忽略这个历史键，其他未知字段仍由 Disallow 拒绝。
    [JsonInclude, JsonIgnore, JsonPropertyName("ProtocolVersion")]
    internal object? RetiredVersion { set { } }

    /// <summary>
    /// 当前区服的十进制字符串。
    /// </summary>
    /// <remarks>
    /// Decimal string of the current area.
    /// </remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>
    /// 目录商品编号。
    /// </summary>
    /// <remarks>
    /// Catalog product identifier.
    /// </remarks>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>价格单位为分，1 元为 100 分。实际计费只读取服务端目录。</summary>
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public long? Price { get; set; }

    /// <summary>
    /// 支付渠道标识（小写）。
    /// </summary>
    /// <remarks>
    /// Payment channel identifier (lower case).
    /// </remarks>
    public string Channel { get; set; } = string.Empty;

    /// <summary>
    /// 选择项（键为目录声明的选择键，值为字符串）；目录未声明的键会被拒绝。
    /// </summary>
    /// <remarks>
    /// Selection entries keyed by the selection keys declared in the catalog; keys not declared are rejected.
    /// </remarks>
    public IDictionary<string, string>? Selection { get; set; }
}
