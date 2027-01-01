using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Service.GameLoginConfiguration;
using GameFrameX.Payment.WechatMiniGame;

namespace GameFrameX.Client.Api.Services.Auth;

public sealed class WeChatMiniGameLoginProvider : GameLoginProvider<WeChatMiniGameLoginProvider.Parameters>
{
    private readonly IWeChatMiniGameOptionsProvider options;
    private readonly IWeChatMiniGameIdentityClient client;
    private readonly IWeChatMiniGameSessionStore? sessions;

    public WeChatMiniGameLoginProvider(IWeChatMiniGameOptionsProvider options, IWeChatMiniGameIdentityClient client,
        IWeChatMiniGameSessionStore? sessions = null)
    {
        this.options = options;
        this.client = client;
        this.sessions = sessions;
    }

    public const string ProviderName = GameFrameX.Core.Service.Application.ApplicationLoginSettings.WeChatMiniGame;
    public override string Name => ProviderName;

    private WeChatMiniGameOptions? Credentials { get; init; }

    internal WeChatMiniGameLoginProvider ForCredentials(long applicationId, long packageId, LoginConfigurationEntry entry)
    {
        var secret = entry.Fields[LoginProviderCatalog.ApplicationSecret];
        if (!SecretCrypto.IsEncrypted(secret))
        {
            throw new InvalidOperationException("微信登录凭据未加密");
        }
        return new WeChatMiniGameLoginProvider(options, client, sessions)
        {
            Credentials = new WeChatMiniGameOptions
            {
                ApplicationId = applicationId, PackageId = packageId, Enabled = true,
                AppId = entry.Fields[LoginProviderCatalog.ApplicationIdentifier],
                AppSecret = SecretCrypto.DecryptCached(secret)!
            }
        };
    }

    private long? LoginSourceId { get; init; }

    /// <summary>共享实例仅用于身份验证，不得向凭据来源分包写入支付会话。</summary>
    internal WeChatMiniGameLoginProvider ForLoginSource(long sourceId)
    {
        return new WeChatMiniGameLoginProvider(options, client) { LoginSourceId = sourceId };
    }

    private WeChatMiniGameOptions RequireSettings(long applicationId, long packageId)
    {
        var source = LoginSourceId ?? packageId;
        var settings = Credentials ?? options.FindForPackage(applicationId, source);
        if (settings == null || settings.ApplicationId != applicationId || settings.PackageId != source ||
            string.IsNullOrWhiteSpace(settings.AppId) || string.IsNullOrWhiteSpace(settings.AppSecret))
        {
            throw new InvalidOperationException("微信登录未配置");
        }

        return settings;
    }

    public override string GetPlatformId(long applicationId, long packageId)
    {
        return RequireSettings(applicationId, packageId).AppId;
    }

    public sealed class Parameters
    {
        public string Code { get; init; } = string.Empty;
    }

    protected override bool Validate(Parameters parameters)
    {
        return ValidText(parameters.Code, 256);
    }

    protected override async Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId, Parameters parameters, CancellationToken cancellation)
    {
        return await VerifyCodeAsync(applicationId, packageId, parameters.Code, cancellation);
    }

    internal async Task<GameLoginProof?> VerifyCodeAsync(long applicationId, long packageId, string credential, CancellationToken cancellation)
    {
        if (!ValidText(credential, 256))
        {
            return null;
        }

        var settings = RequireSettings(applicationId, packageId);
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(7));
            var verified = await client.CodeToSessionAsync(settings, credential, timeout.Token);
            if (!verified.Success || string.IsNullOrWhiteSpace(verified.OpenId) || string.IsNullOrWhiteSpace(verified.SessionKey))
            {
                return null;
            }

            return new GameLoginProof
            {
                Subject = verified.OpenId, PlatformId = settings.AppId,
                // 只使用本次 code2Session 的结果，绑定账号后在可信后端加密保存，禁止再次消费 Code。
                SavePaymentSessionAsync = sessions == null || settings.RequirePurchaseEnvelope ||
                                          !settings.Enabled
                    ? null
                    : (account, expires, cancellationToken) =>
                        sessions.SaveAsync(applicationId, packageId, settings.AppId, account, verified.OpenId,
                            verified.SessionKey, verified.UnionId ?? string.Empty, expires, cancellationToken),
                PayerDigest = WeChatMiniGameSignature.PayerDigest(settings.AppId, verified.OpenId)
            };
        }
    }
}