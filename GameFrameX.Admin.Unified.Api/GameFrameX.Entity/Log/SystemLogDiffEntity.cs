namespace GameFrameX.Entity.Log;

/// <summary>
/// 平台差异日志表（主库 system_log_* 归属）
/// </summary>
[SugarTable(null, "平台差异日志表")]
[IncrementTable]
public class SystemLogDiffEntity : LogDiffFields
{
}