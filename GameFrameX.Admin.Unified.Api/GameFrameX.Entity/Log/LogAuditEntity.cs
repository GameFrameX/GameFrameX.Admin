namespace GameFrameX.Entity.Log;

/// <summary>
/// 管理员审计日志表（主库 log_* 归属）
/// </summary>
[SugarTable(null, "管理员审计日志表")]
[IncrementTable]
public class LogAuditEntity : LogAuditFields
{
}