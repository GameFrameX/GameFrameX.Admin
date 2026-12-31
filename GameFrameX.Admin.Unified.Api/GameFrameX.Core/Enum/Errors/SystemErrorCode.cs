namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// 系统域错误码（段 100，见 <see cref="ErrorSegmentRegistry"/>）。
/// </summary>
[ErrorSegment(100, "System", "系统域：内部错误")]
public enum SystemErrorCode
{
    /// <summary>
    /// 内部错误
    /// </summary>
    [ErrorText("内部错误", "Internal error")] InnerError = 10000001,

    /// <summary>
    /// 平台系统邮件测试发送失败（详情见日志 reason）
    /// </summary>
    [ErrorText("平台系统邮件测试发送失败", "Platform system email test send failed")]
    SystemEmailTestSendFailed = 10000002,

    /// <summary>动态 C# 编译失败</summary>
    [ErrorText("动态 C# 编译失败", "Dynamic C# compilation failed")]
    CompilationFailed = 10000003
}