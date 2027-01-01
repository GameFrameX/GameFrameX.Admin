namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 本人已授权的应用。
/// </summary>
/// <remarks>
/// An application the current account is authorized for.
/// </remarks>
public class MyApplicationResponse
{
    /// <summary>本应用授权共享的微信凭据来源分包。</summary>
    public string[] WeChatLoginSources { get; set; } = Array.Empty<string>();

    /// <summary>应用允许的登录方式。</summary>
    public string[] LoginProviders { get; set; } = Array.Empty<string>();

    /// <summary>
    /// 应用Id。
    /// </summary>
    /// <remarks>
    /// Application id.
    /// </remarks>
    public long Id { get; set; }

    /// <summary>
    /// 应用名称。
    /// </summary>
    /// <remarks>
    /// Application name.
    /// </remarks>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 应用编码。
    /// </summary>
    /// <remarks>
    /// Application code.
    /// </remarks>
    public string Code { get; set; } = null!;

    /// <summary>
    /// 是否为默认应用：本人已授权应用中创建最早的一个。
    /// </summary>
    /// <remarks>
    /// Whether this is the default application: the earliest created one among the authorized applications.
    /// </remarks>
    public bool IsDefault { get; set; }
}