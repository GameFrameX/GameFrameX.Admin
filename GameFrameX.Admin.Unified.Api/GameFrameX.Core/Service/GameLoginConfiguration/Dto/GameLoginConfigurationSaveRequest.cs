namespace GameFrameX.Core.Service.GameLoginConfiguration.Dto;

public sealed class GameLoginConfigurationSaveRequest
{
    public long ApplicationId { get; set; }
    public long PackageId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Revision { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public long? SourcePackageId { get; set; }
    public Dictionary<string, string> Fields { get; set; } = new();
}
