namespace GameFrameX.Client.Api.Services.Auth;

public sealed class SessionLoginProvider : GameLoginProvider<SessionLoginProvider.Parameters>
{
    private readonly ClientApiTokenIssuer tokens;

    public SessionLoginProvider(ClientApiTokenIssuer tokens)
    {
        this.tokens = tokens;
    }

    public const string ProviderName = "session";
    public override string Name
    {
        get
        {
            return ProviderName;
        }
    }

    public sealed class Parameters
    {
        public string AccessToken { get; init; } = string.Empty;
    }

    protected override bool Validate(Parameters parameters)
    {
        return ValidText(parameters.AccessToken);
    }

    protected override async Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId, Parameters parameters, CancellationToken cancellation)
    {
        var credential = parameters.AccessToken;
        var principal = await tokens.InspectSessionAsync(credential);
        if ((!principal.IsValid && !principal.IsExpired) || principal.ApplicationId != applicationId || principal.PurchasePackageId != packageId ||
            principal.Provider?.StartsWith(GameSessionLogin.ProviderPrefix, StringComparison.Ordinal) != true ||
            string.IsNullOrEmpty(principal.SessionKeyId))
        {
            return null;
        }
        return new GameLoginProof { Session = principal };
    }
}
