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

    /// <summary>最后实际提交执行指令的后台主体。明确由系统生成的任务可以为空。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "最后指令提交者")]
    public long? SubmittedBy { get; set; }

    /// <summary>零表示历史编辑归因不明，须重新提交。首次人工提交为一，后续每次修改递增；后台执行及一次性删除均核对该版本。</summary>
    [SugarColumn(IsNullable = true, ColumnDescription = "指令版本")]
    public long? InstructionVersion { get; set; }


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