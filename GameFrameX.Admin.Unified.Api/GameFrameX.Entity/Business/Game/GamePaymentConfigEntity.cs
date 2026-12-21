using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 游戏支付配置
/// </summary>
[SugarTable(null, "游戏支付配置")]
[BusinessTable]
[IncrementTable]
[SugarIndex("ux_game_payment_config_slot", nameof(ApplicationId), OrderByType.Asc, nameof(PackageId), OrderByType.Asc, nameof(PayChannel), OrderByType.Asc, nameof(IsSandbox), OrderByType.Asc, true)]
public class GamePaymentConfigEntity : EntityBasic
{
    /// <summary>支付配置所属应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    /// <summary>不可变支付配置版本主键。</summary>
    public long? CurrentVersionId { get; set; }

    /// <summary>提供支付配置的真实分包，必须与应用匹配。</summary>
    [SugarColumn(DefaultValue = "0")]
    public long PackageId { get; set; }

    /// <summary>
    /// 支付渠道
    /// </summary>
    [SugarColumn(ColumnDescription = "支付渠道", Length = EntityStringLength.Length256)]
    public string PayChannel { get; set; } = string.Empty;

    /// <summary>
    /// 是否沙盒配置
    /// </summary>
    [SugarColumn(ColumnDescription = "是否沙盒配置", DefaultValue = "false")]
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 支付配置JSON
    /// </summary>
    [SugarColumn(ColumnDescription = "支付配置JSON", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string ConfigJson { get; set; } = string.Empty;

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnDescription = "备注", Length = EntityStringLength.Length1024, IsNullable = true)]
    public string Remark { get; set; } = null!;
}