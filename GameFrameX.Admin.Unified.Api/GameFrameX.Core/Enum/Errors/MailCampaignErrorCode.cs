namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 运营邮件 Campaign错误码（段 314，见 <see cref="ErrorSegmentRegistry"/>；C265 自旧 D 码体系平移）。
/// </summary>
[ErrorSegment(314, "MailCampaign", "Admin 运营邮件 Campaign")]
public enum MailCampaignErrorCode
{
    /// <summary>
    /// 邮件已发布，主体字段不可修改
    /// </summary>
    [ErrorText("邮件已发布，主体字段不可修改", "The mail campaign is published or revoked; content fields cannot be modified")]
    AlreadyPublishedOrRevoked = 31400001,

    /// <summary>
    /// 邮件已撤回，不可重复撤回
    /// </summary>
    [ErrorText("邮件已撤回，不可重复撤回", "The mail campaign is already revoked")]
    AlreadyRevoked = 31400002,

    /// <summary>
    /// 邮件记录不存在
    /// </summary>
    [ErrorText("邮件记录不存在", "Mail campaign does not exist")]
    CampaignNotFound = 31400003,

    /// <summary>
    /// 邮件参数校验失败
    /// </summary>
    [ErrorText("邮件参数校验失败", "Mail campaign parameter validation failed")]
    ParameterInvalid = 31400004,

    /// <summary>
    /// 邮件当前状态不允许该操作
    /// </summary>
    [ErrorText("邮件当前状态不允许该操作", "The current mail campaign state does not allow this operation")]
    StateOperationForbidden = 31400005,

    /// <summary>
    /// 邮件发布调用服务端失败
    /// </summary>
    [ErrorText("邮件发布调用服务端失败", "Failed to call the server for the mail campaign")]
    ServerCallFailed = 31400006,

    /// <summary>多语言标题至少需要1项</summary>
    [ErrorText("多语言标题至少需要1项", "Provide at least one title")]
    TitleRequired = 31400007,

    /// <summary>奖励数量必须大于0</summary>
    [ErrorText("奖励数量必须大于0", "Reward quantity must be positive")]
    RewardQuantityInvalid = 31400008,

    /// <summary>奖励明细不能为空</summary>
    [ErrorText("奖励明细不能为空", "Reward details required")]
    RewardsRequired = 31400009,

    /// <summary>奖励明细格式错误</summary>
    [ErrorText("奖励明细格式错误", "Invalid reward details")]
    RewardsInvalid = 31400010,

    /// <summary>奖励模板分组不存在或已禁用</summary>
    [ErrorText("奖励模板分组不存在或已禁用", "Reward group missing or disabled")]
    TemplateGroupUnavailable = 31400011,

    /// <summary>奖励模板分组不能为空</summary>
    [ErrorText("奖励模板分组不能为空", "Reward group required")]
    TemplateGroupRequired = 31400012,

    /// <summary>奖励模板已禁用，不能复制快照</summary>
    [ErrorText("奖励模板已禁用，不能复制快照", "Cannot copy a disabled template")]
    TemplateDisabled = 31400013,

    /// <summary>奖励道具Id不能为空</summary>
    [ErrorText("奖励道具Id不能为空", "Reward item ID required")]
    RewardItemRequired = 31400014,

    /// <summary>附件数量必须大于0</summary>
    [ErrorText("附件数量必须大于0", "Attachment quantity must be positive")]
    AttachmentQuantityInvalid = 31400015,
}
