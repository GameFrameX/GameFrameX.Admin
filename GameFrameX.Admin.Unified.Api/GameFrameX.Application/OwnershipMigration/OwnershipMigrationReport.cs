using GameFrameX.Core.SqlSugar.OwnershipMigration;

namespace GameFrameX.Application.OwnershipMigration;

/// <summary>维护结果只输出标识、计数和归属差异，不携带业务载荷或连接信息。</summary>
public sealed class OwnershipMigrationReport
{
    public string Mode { get; init; } = "";
    public long ApplicationId { get; init; }
    public string Classification { get; set; } = "unknown";
    public bool CanSwitch { get; set; }
    public bool Committed { get; set; }
    public OwnershipMigrationResult Result { get; } = new();
}
