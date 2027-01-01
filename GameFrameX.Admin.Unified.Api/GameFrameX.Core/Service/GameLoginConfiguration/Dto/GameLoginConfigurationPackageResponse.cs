namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationPackageResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Revision { get; set; } = string.Empty;
    public bool HasPaymentCredentials { get; set; }
}
