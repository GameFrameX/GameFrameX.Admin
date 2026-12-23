using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>显式指定的存量单游戏目标应用，不允许从账号或首条业务数据推断。</summary>
public sealed record OwnershipMigrationContext(long ApplicationId);
