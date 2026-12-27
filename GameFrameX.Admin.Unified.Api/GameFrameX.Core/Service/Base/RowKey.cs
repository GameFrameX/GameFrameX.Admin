namespace GameFrameX.Core.Service.Base;

/// <summary>主行标识：实体运行时类型与主键，用于事务内已确认记录的去重；记录类型保证按值相等。</summary>
public sealed record RowKey(Type EntityType, long Id);
