using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>按配置递增的不可变支付凭据。切换商户只替换当前指针，旧订单继续引用本行。</summary>
[SugarTable(null, "支付配置版本")]
[BusinessTable]
[SugarIndex("ux_payment_version_number", nameof(ConfigId), OrderByType.Asc, nameof(VersionNumber), OrderByType.Asc, true)]
public sealed class GamePaymentConfigVersionEntity : EntityBasic
{
    /// <summary>版本所属业务应用标识。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }
    /// <summary>提供这组支付凭据的生效分包标识。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long PackageId { get; set; }
    /// <summary>所属支付配置的主键。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long ConfigId { get; set; }
    /// <summary>支付渠道的注册名称。</summary>
    public string PayChannel { get; set; } = string.Empty;
    /// <summary>是否为沙盒环境，正式环境为 false。</summary>
    [SugarColumn(DefaultValue = "false")]
    public bool IsSandbox { get; set; }
    /// <summary>同一配置的业务版本号，独立于并发控制用的 RowVersion。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long VersionNumber { get; set; }
    /// <summary>该版本的支付配置，敏感字段按渠道规则加密。</summary>
    [SugarColumn(ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string ConfigJson { get; set; } = string.Empty;
    /// <summary>应用级端点登记时授权的继承子包主键数组。未登记时只允许登记包自身。</summary>
    [SugarColumn(ColumnDataType = StaticConfig.CodeFirst_BigString, IsNullable = true)]
    public string? AuthorizedChildPackageIdsJson { get; set; }

    /// <summary>渠道商户身份字段的摘要，用于分组验签，不含密钥，不能替代订单版本主键。</summary>
    public string MerchantFingerprint { get; set; } = string.Empty;
    /// <summary>新版本切换成功的秒时间戳。旧版本仍服务于绑定它的原单。</summary>
    public long? SupersededTime { get; set; }
    /// <summary>维护作废的秒时间戳。作废立即阻止原单与新单继续使用该凭据。</summary>
    public long? RevokedTime { get; set; }
}
