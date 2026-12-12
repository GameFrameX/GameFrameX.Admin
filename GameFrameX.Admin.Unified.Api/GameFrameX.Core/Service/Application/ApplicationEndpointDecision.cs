namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 应用内动作授权判定结果。
/// </summary>
/// <remarks>
/// Decision of an in-application authorization check.
/// </remarks>
public enum ApplicationEndpointDecision
{
    /// <summary>
    /// 尚未创建任何应用，系统仍按单应用运行，调用方回落到平台角色校验。
    /// </summary>
    /// <remarks>
    /// No application exists yet and the system still runs as a single application; the caller falls back to the platform role check.
    /// </remarks>
    Legacy = 0,

    /// <summary>
    /// 已具备目标应用的成员授权与动作权限。
    /// </summary>
    /// <remarks>
    /// The caller holds the membership and the action permission of the target application.
    /// </remarks>
    Allowed = 1,

    /// <summary>
    /// 未提供目标应用、应用不存在或账号不是该应用成员。响应必须与目标不存在一致。
    /// </summary>
    /// <remarks>
    /// No target application was supplied, the application does not exist, or the account is not a member. The response must be identical to a missing target.
    /// </remarks>
    ApplicationNotFound = 2,

    /// <summary>
    /// 已是目标应用成员，但缺少对应动作权限。
    /// </summary>
    /// <remarks>
    /// The caller is a member of the target application but lacks the action permission.
    /// </remarks>
    ActionForbidden = 3,
}
