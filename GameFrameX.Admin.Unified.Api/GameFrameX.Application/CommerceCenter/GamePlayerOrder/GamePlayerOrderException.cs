using GameFrameX.Core.Enum.Errors;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 玩家直连订单契约的业务拒绝，携带稳定业务错误码供控制器映射为失败信封。
/// </summary>
/// <remarks>
/// Business rejection of the player-direct purchase order contract carrying a stable business error code for the controller envelope.
/// </remarks>
public sealed class GamePlayerOrderException : Exception
{
    /// <summary>
    /// 以业务错误码创建拒绝。
    /// </summary>
    /// <remarks>
    /// Creates the rejection with a business error code.
    /// </remarks>
    /// <param name="code">业务错误码 / Business error code</param>
    public GamePlayerOrderException(GamePlayerOrderErrorCode code, string? reason = null) : base(reason ?? code.ToString())
    {
        Code = code;
        Reason = reason;
    }

    /// <summary>
    /// 业务错误码。
    /// </summary>
    /// <remarks>
    /// Business error code.
    /// </remarks>
    public GamePlayerOrderErrorCode Code { get; }

    /// <summary>支付边界可区分包归属冲突与角色授权失败。</summary>
    public PaymentErrorCode? PaymentCode { get; }

    public string? Reason { get; }

    public GamePlayerOrderException(PaymentErrorCode code, string? reason = null) : this(GamePlayerOrderErrorCode.ScopeMismatch)
    {
        PaymentCode = code;
        Reason = reason;
    }
}
