namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 权威商品目录的发布状态。
/// </summary>
/// <remarks>
/// Publish status of the authoritative catalog.
/// </remarks>
public static class GamePlayerOrderCatalogStatus
{
    /// <summary>
    /// 可售：新订单可以引用该版本。
    /// </summary>
    /// <remarks>
    /// Enabled: new orders may reference this version.
    /// </remarks>
    public const string Enabled = "enabled";

    /// <summary>
    /// 停售：拒绝新订单引用，既有订单仍按快照处理。
    /// </summary>
    /// <remarks>
    /// Disabled: new orders referencing it are rejected while existing orders keep being processed by their snapshots.
    /// </remarks>
    public const string Disabled = "disabled";
}
