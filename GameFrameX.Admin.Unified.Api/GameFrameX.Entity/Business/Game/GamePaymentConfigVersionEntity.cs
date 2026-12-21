using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>按配置递增的不可变支付凭据。切换商户只替换当前指针，旧订单继续引用本行。</summary>
[SugarTable(null, "支付配置版本")]
[BusinessTable]
[SugarIndex("ux_payment_version_number", nameof(ConfigId), OrderByType.Asc, nameof(VersionNumber), OrderByType.Asc, true)]
public sealed class GamePaymentConfigVersionEntity : EntityBasic
{
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }
    [SugarColumn(DefaultValue = "0")]
    public long PackageId { get; set; }
    [SugarColumn(DefaultValue = "0")]
    public long ConfigId { get; set; }
    public string PayChannel { get; set; } = string.Empty;
    [SugarColumn(DefaultValue = "false")]
    public bool IsSandbox { get; set; }
    /// <summary>同一配置的业务版本号，独立于并发控制用的 RowVersion。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long VersionNumber { get; set; }
    [SugarColumn(ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string ConfigJson { get; set; } = string.Empty;
    /// <summary>渠道商户身份字段的摘要，用于分组验签，不含密钥，不能替代订单版本主键。</summary>
    public string MerchantFingerprint { get; set; } = string.Empty;
    /// <summary>新版本切换成功的秒时间戳。旧版本仍服务于绑定它的原单。</summary>
    public long? SupersededTime { get; set; }
    /// <summary>维护作废的秒时间戳。作废立即阻止原单与新单继续使用该凭据。</summary>
    public long? RevokedTime { get; set; }
}
