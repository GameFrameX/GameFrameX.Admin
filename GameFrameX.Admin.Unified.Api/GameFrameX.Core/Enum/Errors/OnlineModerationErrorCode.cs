namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Online 社交治理 Admin 侧错误码（段 317，见 <see cref="ErrorSegmentRegistry"/>；来源 change C350 / vault:C7）。
/// <para>
/// 与 <see cref="OnlineErrorCode"/>（32x 镜像段，专用于 Online 协议码的段级映射）不同：
/// 本枚举承载 Admin 侧自身的业务校验（处罚事实源状态、联动目标可达性），
/// 不映射 Online 协议码，不可与镜像段混用。
/// </para>
/// </summary>
[ErrorSegment(317, "OnlineModeration", "Admin Online 社交治理（消息审计/举报处置/处罚联动，C350）")]
public enum OnlineModerationErrorCode
{
    /// <summary>
    /// 处罚联动要求处罚处于生效中（Active）
    /// </summary>
    [ErrorText("处罚不是生效状态，无法联动 Online 运行时", "Penalty is not active; cannot link to Online runtime")]
    PenaltyNotActive = 31700001,

    /// <summary>
    /// 处罚动作无对应 Online 联动命令（RestrictTrade / RestrictMatch 仅落账）
    /// </summary>
    [ErrorText("该处罚动作无对应 Online 联动命令", "Penalty action has no corresponding Online link command")]
    PenaltyActionNotLinkable = 31700002,

    /// <summary>
    /// 应用下无区服可联动（联动命令需按区服解析 Online 管理 URL）
    /// </summary>
    [ErrorText("应用下没有可联动的区服", "No linkable game area under the application")]
    PenaltyLinkTargetMissing = 31700003,

    /// <summary>举报不是已坐实状态，无法关联处罚</summary>
    [ErrorText("举报不是已坐实状态，无法关联处罚", "Only confirmed reports can be linked to penalties")]
    ReportUnconfirmed = 31700004,

    /// <summary>关联处罚不是生效状态，无法申诉</summary>
    [ErrorText("关联处罚不是生效状态，无法申诉", "Only active penalties may be appealed")]
    AppealRequiresActivePenalty = 31700005,

    /// <summary>处罚原因不能为空</summary>
    [ErrorText("处罚原因不能为空", "Penalty reason required")]
    PenaltyReasonRequired = 31700006,

    /// <summary>对象标识不能为空</summary>
    [ErrorText("对象标识不能为空", "Target identifier required")]
    TargetRequired = 31700007,

    /// <summary>申诉已审核，不可重复审核</summary>
    [ErrorText("申诉已审核，不可重复审核", "Appeal already reviewed")]
    AppealReviewed = 31700008,

    /// <summary>申诉理由不能为空</summary>
    [ErrorText("申诉理由不能为空", "Appeal reason required")]
    AppealReasonRequired = 31700009,

    /// <summary>目标复核状态非法，仅允许 Approved/Rejected/Escalated</summary>
    [ErrorText("目标复核状态非法，仅允许 Approved/Rejected/Escalated", "Review status must be Approved, Rejected or Escalated")]
    ReviewStatusInvalid = 31700010,

    /// <summary>被举报对象标识不能为空</summary>
    [ErrorText("被举报对象标识不能为空", "Report target identifier required")]
    ReportTargetRequired = 31700011,

    /// <summary>证据JSON不能为空</summary>
    [ErrorText("证据JSON不能为空", "Evidence JSON required")]
    EvidenceRequired = 31700012,

    /// <summary>该事件已复核，禁止重复复核</summary>
    [ErrorText("该事件已复核，禁止重复复核", "Event already reviewed")]
    EventReviewed = 31700013,

    /// <summary>该处罚已存在待审核申诉，请勿重复提交</summary>
    [ErrorText("该处罚已存在待审核申诉，请勿重复提交", "This penalty already has a pending appeal")]
    AppealPending = 31700014,

    [ErrorText("关联处罚不存在", "Linked penalty not found")]
    PenaltyNotFound = 31700015,

    [ErrorText("处罚不是生效状态，无法撤销", "Only active penalties may be revoked")]
    RevocationRequiresActivePenalty = 31700016,
}
