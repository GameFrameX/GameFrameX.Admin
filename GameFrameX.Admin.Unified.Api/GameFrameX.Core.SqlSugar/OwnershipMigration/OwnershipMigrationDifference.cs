using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>不含业务载荷的逐表可复核差异；阻断项禁止提交和切换。</summary>
public sealed record OwnershipMigrationDifference(string Table, string Key, string Code, string Detail, bool Blocking = true);
