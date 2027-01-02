using GameFrameX.Core.Logging;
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
        var trace = ClientRequestTrace.Current;
        trace?.Step("读取独立微信凭据", $"ApplicationId={applicationId} PackageId={packageId} 含AppId={entry.Fields.ContainsKey(LoginProviderCatalog.ApplicationIdentifier)} 含AppSecret={entry.Fields.ContainsKey(LoginProviderCatalog.ApplicationSecret)}");
        var secret = entry.Fields[LoginProviderCatalog.ApplicationSecret];
        trace?.Write($"密文格式有效={SecretCrypto.IsEncrypted(secret)} 密钥已配置={!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable))}");
        if (!SecretCrypto.IsEncrypted(secret))
        {
            throw new InvalidOperationException("微信登录凭据未加密");
        }
        trace?.Step("解密微信登录凭据");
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
        var trace = ClientRequestTrace.Current;
        trace?.Step("获取微信配置", $"ApplicationId={applicationId} 来源分包={source} 独立配置={Credentials != null} 共享来源={LoginSourceId != null}");
        var settings = Credentials ?? options.FindForPackage(applicationId, source);
        trace?.Write($"命中={settings != null} ApplicationId={settings?.ApplicationId} 来源分包={settings?.PackageId} ConfigId={settings?.ConfigId} VersionId={settings?.VersionId} Environment={settings?.Environment} Enabled={settings?.Enabled} AppId={settings?.AppId} AppSecret已配置={!string.IsNullOrWhiteSpace(settings?.AppSecret)} RequirePurchaseEnvelope={settings?.RequirePurchaseEnvelope}");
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
            var trace = ClientRequestTrace.Current;
            trace?.Step("微信登录换取会话", $"GET /sns/jscode2session AppId={settings.AppId} grant_type=authorization_code js_code长度={credential.Length} 超时=7000ms");
            var verified = await client.CodeToSessionAsync(settings, credential, timeout.Token);
            trace?.Step("校验微信响应", $"Success={verified.Success} errcode={verified.ErrorCode} OpenId长度={verified.OpenId?.Length} UnionId长度={verified.UnionId?.Length} SessionKey长度={verified.SessionKey?.Length}");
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