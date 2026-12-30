namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 代码生成数据库表错误码（段 312，见 <see cref="ErrorSegmentRegistry"/>；C265 自旧 D 码体系平移）。
/// </summary>
[ErrorSegment(312, "Database", "Admin 代码生成数据库表")]
public enum DatabaseErrorCode
{
    /// <summary>
    /// 请添加数据列
    /// </summary>
    [ErrorText("请添加数据列", "Please add data columns")]
    ColumnsRequired = 31200001,

    /// <summary>
    /// 不允许添加相同字段名
    /// </summary>
    [ErrorText("不允许添加相同字段名", "Duplicate field names are not allowed")]
    DuplicateFieldNameForbidden = 31200002,

    /// <summary>数据库连接配置不存在</summary>
    [ErrorText("数据库连接配置不存在", "Database connection configuration not found")]
    ConnectionMissing = 31200003,

    /// <summary>表名不符合主库物理前缀边界，仅可操作 system_/global_ 前缀表</summary>
    [ErrorText("表名不符合主库物理前缀边界，仅可操作 system_/global_ 前缀表", "Table outside the permitted database scope")]
    TableScopeDenied = 31200004,
}
