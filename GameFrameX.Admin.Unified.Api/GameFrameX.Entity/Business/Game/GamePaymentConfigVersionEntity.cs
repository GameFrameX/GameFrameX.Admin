using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>按配置递增的不可变支付凭据。切换商户只替换当前指针，旧订单继续引用本行。</summary>
[SugarTable(null, "支付配置版本")]
[BusinessTable]
[SugarIndex("ux_payment_version_number", nameof(ConfigId), OrderByType.Asc, nameof(VersionNumber), OrderByType.Asc, true)]
public sealed class GamePaymentConfigVersionEntity : EntityBasic
{
    public long ApplicationId { get; set; }
    public long PackageId { get; set; }
    public long ConfigId { get; set; }
    public string PayChannel { get; set; } = string.Empty;
    public bool IsSandbox { get; set; }
    /// <summary>同一配置的业务版本号，独立于并发控制用的 RowVersion。</summary>
    public long VersionNumber { get; set; }
    [SugarColumn(ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string ConfigJson { get; set; } = string.Empty;
    public string MerchantFingerprint { get; set; } = string.Empty;
    public long? SupersededTime { get; set; }
    public long? RevokedTime { get; set; }
}
