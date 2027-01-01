using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game.App;

/// <summary>
/// 游戏应用分包
/// </summary>
[SugarTable(null, "游戏应用分包")]
[IncrementTable]
public class GameAppPackageEntity : EntityBasicSelect
{
    /// <summary>微信登录凭据来源分包，零表示按本包原有凭据规则读取。</summary>
    [SugarColumn(ColumnDescription = "微信登录来源", IsNullable = true)]
    public long? WeChatLoginSourceId { get; set; }

    /// <summary>各渠道登录方式的开关和加密参数，仅由登录配置服务更新。</summary>
    [SugarColumn(ColumnDescription = "登录配置", IsNullable = true, ColumnDataType = "text")]
    public string? LoginConfiguration { get; set; }

    /// <summary>登录授权白名单，未配置时拒绝登录。</summary>
    [SugarColumn(ColumnDescription = "登录授权", IsNullable = true, Length = 2048)]
    public string? LoginGrants { get; set; }

    /// <summary>玩家会话和订单使用的固定区服。</summary>
    [SugarColumn(ColumnDescription = "登录区服", IsNullable = true)]
    public long? LoginAreaId { get; set; }
    /// <summary>分包所属应用，父包和业务渠道须属于同一应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    public GameAppPackageEntity()
    {
        IsEnabled = true;
        PackageKind = PackageKindEnum.Normal;
        PlatformInheritanceMode = InheritanceModeEnum.Override;
    }

    /// <summary>
    /// 包名
    /// </summary>
    [SugarColumn(ColumnDescription = "包名", Length = EntityStringLength.Length512)]
    public string PackageName { get; set; } = null!;

    /// <summary>
    /// 平台编码快照
    /// </summary>
    [SugarColumn(ColumnDescription = "平台编码快照")]
    public string PlatformCode { get; set; } = null!;

    /// <summary>
    /// 平台名称快照
    /// </summary>
    [SugarColumn(ColumnDescription = "平台名称快照")]
    public string PlatformName { get; set; } = null!;

    /// <summary>
    /// 渠道Id
    /// </summary>
    [SugarColumn(ColumnDescription = "渠道Id", DefaultValue = "0")]
    public long ChannelId { get; set; }

    /// <summary>
    /// 渠道编码快照
    /// </summary>
    [SugarColumn(ColumnDescription = "渠道编码快照")]
    public string ChannelCode { get; set; } = null!;

    /// <summary>
    /// 渠道名称快照
    /// </summary>
    [SugarColumn(ColumnDescription = "渠道名称快照")]
    public string ChannelName { get; set; } = null!;

    /// <summary>
    /// 母包Id
    /// </summary>
    [SugarColumn(ColumnDescription = "母包Id", IsNullable = true)]
    public long? ParentPackageId { get; set; }

    /// <summary>
    /// 分包类型
    /// </summary>
    [SugarColumn(ColumnDescription = "分包类型", DefaultValue = "1")]
    public PackageKindEnum PackageKind { get; set; } = PackageKindEnum.Normal;

    /// <summary>
    /// 平台继承模式
    /// </summary>
    [SugarColumn(ColumnDescription = "平台继承模式", DefaultValue = "2")]
    public InheritanceModeEnum PlatformInheritanceMode { get; set; } = InheritanceModeEnum.Override;

    /// <summary>
    /// 资源版本号
    /// </summary>
    [SugarColumn(ColumnDescription = "资源版本号", IsNullable = true)]
    public string PackageVersion { get; set; } = null!;

    /// <summary>
    /// 是否默认分包
    /// </summary>
    [SugarColumn(ColumnDescription = "是否默认分包", DefaultValue = "false")]
    public bool IsDefault { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnDescription = "备注", Length = EntityStringLength.Length1024, IsNullable = true)]
    public string Remark { get; set; } = null!;
}