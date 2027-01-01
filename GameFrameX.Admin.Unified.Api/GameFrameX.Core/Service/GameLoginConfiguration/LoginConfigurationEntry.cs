namespace GameFrameX.Core.Service.GameLoginConfiguration;

public sealed class LoginConfigurationEntry
{
    public bool Enabled { get; set; }
    public long? SourcePackageId { get; set; }
    public Dictionary<string, string> Fields { get; set; } = new();
}
