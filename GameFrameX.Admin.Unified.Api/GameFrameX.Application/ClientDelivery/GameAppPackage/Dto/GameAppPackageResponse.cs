using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;

/// <summary>
/// 游戏应用分包输出参数
/// </summary>
public class GameAppPackageResponse : IBasePageResponse<GameAppPackageEntity>
{
    /// <summary>微信登录凭据来源分包，零表示按本包原有凭据规则读取。</summary>
    public long? WeChatLoginSourceId { get; set; }

    /// <summary>逗号分隔的渠道:登录方式授权。空字符串撤销全部授权。</summary>
    public string? LoginGrants { get; set; }

    /// <summary>固定登录区服，零表示清除。</summary>
    public long? LoginAreaId { get; set; }

    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }


    /// <summary>
    /// 分包名称
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 描述
    /// </summary>
    public string Description { get; set; } = null!;

    /// <summary>
    /// 包名
    /// </summary>
    public string PackageName { get; set; } = null!;

    /// <summary>
    /// 平台编码快照
    /// </summary>
    public string PlatformCode { get; set; } = null!;

    /// <summary>
    /// 平台名称快照
    /// </summary>
    public string PlatformName { get; set; } = null!;

    /// <summary>
    /// 渠道Id
    /// </summary>
    public long ChannelId { get; set; }

    /// <summary>
    /// 渠道编码快照
    /// </summary>
    public string ChannelCode { get; set; } = null!;

    /// <summary>
    /// 渠道名称快照
    /// </summary>
    public string ChannelName { get; set; } = null!;

    /// <summary>
    /// 母包Id
    /// </summary>
    public long? ParentPackageId { get; set; }

    /// <summary>
    /// 分包类型
    /// </summary>
    public PackageKindEnum PackageKind { get; set; }

    /// <summary>
    /// 平台继承模式
    /// </summary>
    public InheritanceModeEnum PlatformInheritanceMode { get; set; }

    /// <summary>
    /// 版本号
    /// </summary>
    public string PackageVersion { get; set; } = null!;

    /// <summary>
    /// 是否默认分包
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// 是否启用
    /// </summary>
    public bool? IsEnabled { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public long CreatedTime { get; set; }

    /// <summary>
    /// 创建人
    /// </summary>
    public string CreatedName { get; set; } = null!;

    /// <summary>
    /// 更新时间
    /// </summary>
    public long UpdateTime { get; set; }

    /// <summary>
    /// 更新人
    /// </summary>
    public string UpdatedName { get; set; } = null!;

    /// <summary>
    /// 乐观锁版本。前端按 <c>rowVersion</c> 回传，避免与业务包版本 <see cref="PackageVersion"/> 混淆。
    /// </summary>
    public long RowVersion { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    public string Remark { get; set; } = null!;
}