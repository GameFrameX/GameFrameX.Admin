namespace GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;

/// <summary>
/// 游戏应用分包选择输出
/// </summary>
public class GameAppPackageListResponse
{
    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }


    /// <summary>
    /// 分包名称
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 包名
    /// </summary>
    public string PackageName { get; set; } = null!;

    /// <summary>
    /// 分包版本号
    /// </summary>
    public string PackageVersion { get; set; } = null!;

    /// <summary>
    /// 是否默认分包
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>母包编号。</summary>
    public long? ParentPackageId { get; set; }

    /// <summary>当前分包配置模式。</summary>
    public GameFrameX.Entity.Enum.InheritanceModeEnum PlatformInheritanceMode { get; set; }
}