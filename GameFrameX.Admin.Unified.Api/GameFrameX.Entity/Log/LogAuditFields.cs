using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Log;

/// <summary>
/// 审计日志公共字段基类。不映射物理表，供 <see cref="SystemLogAuditEntity"/> 与 <see cref="LogAuditEntity"/> 复用字段。
/// </summary>
public class LogAuditFields : EntityBasic, IApplicationScopedLog
{
    /// <summary>已确认的事件所属应用；未知历史行保留空值并隔离。</summary>
    [SugarColumn(ColumnDescription = "应用Id", IsNullable = true)]
    public long? ApplicationId { get; set; }

    /// <summary>事件来源业务模块，应用审计的敏感载荷按此模块二次授权。</summary>
    [SugarColumn(ColumnDescription = "来源模块", Length = EntityStringLength.Length256, IsNullable = true)]
    public string? SourceModule { get; set; }

    /// <summary>事件归属：Unknown、Global 或 Application；未知历史绝不能自动进入全局审计。</summary>
    [SugarColumn(ColumnDescription = "事件范围", Length = OwnershipStringLength.Scope, IsNullable = true)]
    public string? EventScope { get; set; } = "Unknown";

    /// <summary>
    /// 表名
    /// </summary>
    [SugarColumn(ColumnDescription = "表名", Length = EntityStringLength.Length256)]
    public virtual string TableName { get; set; } = string.Empty;

    /// <summary>
    /// 列名
    /// </summary>
    [SugarColumn(ColumnDescription = "列名", Length = EntityStringLength.Length256)]
    public virtual string ColumnName { get; set; } = string.Empty;

    /// <summary>
    /// 新值
    /// </summary>
    [SugarColumn(ColumnDescription = "新值", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string? NewValue { get; set; }

    /// <summary>
    /// 旧值
    /// </summary>
    [SugarColumn(ColumnDescription = "旧值", ColumnDataType = StaticConfig.CodeFirst_BigString)]
    public string? OldValue { get; set; }

    /// <summary>
    /// 操作方式（新增、更新、删除）
    /// </summary>
    [SugarColumn(ColumnDescription = "操作方式", DefaultValue = "0")]
    public DataOpTypeEnum Operate { get; set; }

    /// <summary>
    /// 审计时间
    /// </summary>
    [SugarColumn(ColumnDescription = "审计时间")]
    public long? AuditTime { get; set; }
}