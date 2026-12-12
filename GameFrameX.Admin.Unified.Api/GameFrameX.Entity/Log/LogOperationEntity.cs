namespace GameFrameX.Entity.Log;

/// <summary>
/// 管理员操作日志表（主库 log_* 归属）
/// </summary>
[SugarTable(null, "管理员操作日志表")]
[IncrementTable]
[BusinessTable]
public class LogOperationEntity : LogOperationFields
{
    /// <summary>
    /// 事件所属应用Id。应用审计只收录该应用的授权变更等应用事件；为空表示尚未确认归属的历史行。
    /// </summary>
    /// <remarks>
    /// Application identifier of the event. The application audit only covers events of that application, such as membership changes; a null value marks a historical row whose ownership is not yet confirmed.
    /// <para>列当前可空以兼容存量行；收紧为非空及补充来源模块由应用可见性接入（C412）与存量迁移（C410）负责。</para>
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", IsNullable = true)]
    public long? ApplicationId { get; set; }
}