namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationDeleteRequest
{
    public long ApplicationId { get; set; }
    public long PackageId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Revision { get; set; } = string.Empty;
}
