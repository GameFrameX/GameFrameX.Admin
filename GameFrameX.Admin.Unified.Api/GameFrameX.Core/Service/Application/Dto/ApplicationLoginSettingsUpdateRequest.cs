namespace GameFrameX.Core.Service.Application.Dto;

/// <summary>更新当前应用共享的登录授权。</summary>
public sealed class ApplicationLoginSettingsUpdateRequest
{
    [Required]
    public string[] WeChatLoginSources { get; set; } = null!;

    [Required]
    public string[] PreviousWeChatLoginSources { get; set; } = null!;

    [Required]
    public long ApplicationId { get; set; }

    [Required]
    public string[] LoginProviders { get; set; } = null!;

    [Required]
    public string[] PreviousLoginProviders { get; set; } = null!;
}
