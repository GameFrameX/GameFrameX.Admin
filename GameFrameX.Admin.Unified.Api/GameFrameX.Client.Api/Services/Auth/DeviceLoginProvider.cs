namespace GameFrameX.Client.Api.Services.Auth;

public sealed class DeviceLoginProvider : GameLoginProvider<DeviceLoginProvider.Parameters>
{
    public const string ProviderName = "device";
    public override string Name
    {
        get
        {
            return ProviderName;
        }
    }

    public sealed class Parameters
    {
        public string DeviceSecret { get; init; } = string.Empty;
    }

    protected override bool Validate(Parameters parameters)
    {
        return ValidText(parameters.DeviceSecret);
    }

    protected override Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId, Parameters parameters, CancellationToken cancellation)
    {
        var credential = parameters.DeviceSecret;
        // D0 依赖冻结清单找回旧角色，D1 为随机安装密钥。设备编号不是凭证。
        if (credential.Length is not (48 or 64) || !credential.All(char.IsAsciiHexDigit))
        {
            return Task.FromResult<GameLoginProof?>(null);
        }
        return Task.FromResult<GameLoginProof?>(new GameLoginProof
        {
            Subject = credential, DeviceMarker = credential.Length == 48 ? "D0" : "D1"
        });
    }
}
