namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationListResponse
{
    public string[] LoginProviders { get; set; } = Array.Empty<string>();
    public string[] WeChatLoginSources { get; set; } = Array.Empty<string>();
    public List<GameLoginConfigurationProviderResponse> Providers { get; set; } = new();
    public List<GameLoginConfigurationPackageResponse> Packages { get; set; } = new();
    public List<GameLoginConfigurationItemResponse> Items { get; set; } = new();
}
