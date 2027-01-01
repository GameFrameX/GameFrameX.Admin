namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationFieldResponse
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool Sensitive { get; set; }
}
