using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 定时任务
/// </summary>
[SugarTable(null, "定时任务")]
[BusinessTable]
[IncrementTable]
public class GameTimeJobEntity : EntityBasicSelect
{
    /// <summary>待调度业务所属应用，执行前仍须核对目标与授权。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }


    /// <summary>
    ///是否一次性任务
    ///</summary>
    [SugarColumn(ColumnDescription = "是否一次性任务", DefaultValue = "false")]
    public bool IsOnce { get; set; }

    /// <summary>
    ///执行时间
    ///</summary>
    [SugarColumn(ColumnDescription = "执行时间")]
    public string Cron { get; set; } = null!;

    /// <summary>
    ///任务来源
    ///</summary>
    [SugarColumn(ColumnDescription = "任务来源")]
    public string Source { get; set; } = null!;

    /// <summary>
    ///邮件id
    ///</summary>
    [SugarColumn(ColumnDescription = "邮件id", DefaultValue = "0")]
    public long MailId { get; set; }
}