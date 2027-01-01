namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>
/// 本人已授权应用列表。
/// </summary>
/// <remarks>
/// List of applications the current account is authorized for.
/// </remarks>
public class MyApplicationListResponse
{
    /// <summary>服务端提供的登录方式。</summary>
    public IReadOnlyList<string> AvailableLoginProviders => ApplicationLoginSettings.Providers;

    /// <summary>
    /// 已授权应用。零授权为空集合。
    /// </summary>
    /// <remarks>
    /// Authorized applications; empty when the account holds no grant.
    /// </remarks>
    public List<MyApplicationResponse> Items { get; set; } = new();

    /// <summary>
    /// 已授权应用总数。零授权为零。
    /// </summary>
    /// <remarks>
    /// Total number of authorized applications; zero when the account holds no grant.
    /// </remarks>
    public int Total { get; set; }
}