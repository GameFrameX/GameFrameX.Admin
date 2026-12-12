using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Device;

/// <summary>
/// 客户机器码（应用级设备资源）。
/// <para>命名遵循 C210 应用中心实体家族 <c>GameApp*Entity</c>；物理表名由类名下划线生成（<c>game_app_device_entity</c>），与 <c>GameAppPackageEntity</c> 等同模式（<c>SugarTable(null)</c>）。</para>
/// </summary>
[SugarTable(null, "客户机器码")]
[SugarIndex("idx_device_unique_identifier", nameof(ApplicationId), OrderByType.Asc, nameof(DeviceUniqueIdentifier), OrderByType.Asc, true)]
[BusinessTable]
[IncrementTable]
public class GameAppDeviceEntity : EntityBasicSelect
{
    /// <summary>业务所属应用，必须由可信应用上下文写入。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    /// 机器码
    /// </summary>
    [SugarColumn(ColumnDescription = "机器码")]
    [MaxLength(EntityStringLength.Length1024)]
    public string? DeviceUniqueIdentifier { get; set; }
}