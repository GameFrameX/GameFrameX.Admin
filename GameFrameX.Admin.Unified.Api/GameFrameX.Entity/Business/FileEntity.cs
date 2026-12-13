using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business;

/// <summary>
/// 系统文件表
/// </summary>
[SugarTable(null, "文件表")]
[SugarIndex("idx_file_scope_md5", nameof(StorageConfigId), OrderByType.Asc, nameof(FileScope), OrderByType.Asc, nameof(ApplicationId), OrderByType.Asc, nameof(FileMd5), OrderByType.Asc, nameof(SizeKb), OrderByType.Asc)]
[BusinessTable]
[IncrementTable]
public class FileEntity : EntityBasic
{
    /// <summary>应用文件所属应用；平台或个人文件不借此授予应用访问权。</summary>
    [SugarColumn(ColumnDescription = "应用Id", IsNullable = true)]
    public long? ApplicationId { get; set; }

    /// <summary>文件范围：Unknown、Platform、Self 或 Application，历史未知文件保留隔离。</summary>
    [SugarColumn(ColumnDescription = "文件范围", Length = OwnershipStringLength.Scope, IsNullable = true)]
    public string? FileScope { get; set; } = "Unknown";

    /// <summary>文件来源模块，下载和导出须核对来源权限。</summary>
    [SugarColumn(ColumnDescription = "来源模块", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? SourceModule { get; set; }

    /// <summary>个人文件所属后台账号。</summary>
    [SugarColumn(ColumnDescription = "所属账号", IsNullable = true)]
    public long? OwnerUserId { get; set; }

    /// <summary>审计簿生成时是否具备超级管理员行可见性，空值表示缺少证明。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "审计导出操作者级别")]
    public bool? AuditSuperAdmin { get; set; }

    /// <summary>实际进入工作簿的来源模块，以逗号分隔。空串表示已核实空簿，空值表示历史范围未知。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = StaticConfig.CodeFirst_BigString, ColumnDescription = "审计导出来源模块")]
    public string? AuditSources { get; set; }

    /// <summary>
    /// 提供者
    /// </summary>
    [SugarColumn(ColumnDescription = "提供者", Length = EntityStringLength.Length256)]
    public string? Provider { get; set; }

    /// <summary>
    /// 关联的对象存储配置 ID（ObjectStorageConfigEntity.Id）。
    /// 新上传文件必填，用于按精确配置解析下载/删除路径；历史记录为 null 时按本地 legacy 行为兜底。
    /// </summary>
    [SugarColumn(ColumnDescription = "对象存储配置ID", IsNullable = true)]
    public long? StorageConfigId { get; set; }

    /// <summary>
    /// 仓储名称
    /// </summary>
    [SugarColumn(ColumnDescription = "仓储名称", Length = EntityStringLength.Length256)]
    public string? BucketName { get; set; }

    /// <summary>
    /// 文件名称（源文件名）
    /// </summary>
    [SugarColumn(ColumnDescription = "文件名称", Length = EntityStringLength.Length256)]
    public string? FileName { get; set; }

    /// <summary>
    /// 文件后缀
    /// </summary>
    [SugarColumn(ColumnDescription = "文件后缀", Length = EntityStringLength.Length256)]
    public string? Suffix { get; set; }

    /// <summary>
    /// 存储路径
    /// </summary>
    [SugarColumn(ColumnDescription = "存储路径", Length = EntityStringLength.Length256)]
    public string? FilePath { get; set; }

    /// <summary>
    /// 文件大小KB
    /// </summary>
    [SugarColumn(ColumnDescription = "文件大小KB", Length = EntityStringLength.Length256)]
    public string? SizeKb { get; set; }

    /// <summary>
    /// 文件大小信息-计算后的
    /// </summary>
    [SugarColumn(ColumnDescription = "文件大小信息", Length = EntityStringLength.Length256)]
    public string? SizeInfo { get; set; }

    /// <summary>
    /// 外链地址-OSS上传后生成外链地址方便前端预览
    /// </summary>
    [SugarColumn(ColumnDescription = "外链地址", Length = EntityStringLength.Length1024)]
    public string? Url { get; set; }

    /// <summary>
    /// 文件MD5
    /// </summary>
    [SugarColumn(ColumnDescription = "文件MD5", Length = EntityStringLength.Length256)]
    public string? FileMd5 { get; set; }
}