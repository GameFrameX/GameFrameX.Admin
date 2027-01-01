namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationProviderResponse
{
    public string Name { get; set; } = string.Empty;
    public List<GameLoginConfigurationFieldResponse> Fields { get; set; } = new();
    public bool SupportsSharedCredentials { get; set; }
}
