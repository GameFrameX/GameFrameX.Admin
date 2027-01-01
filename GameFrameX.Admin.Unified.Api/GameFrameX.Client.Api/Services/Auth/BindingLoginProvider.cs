using System.Globalization;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>旧外部标识仅允许凭本人有效会话重登，不能注册或推断账号归属。</summary>
public sealed class BindingLoginProvider : GameLoginProvider<BindingLoginProvider.Parameters>
{
    public const string ProviderName = GameFrameX.Core.Service.Application.ApplicationLoginSettings.Binding;
    public override string Name => ProviderName;
    private readonly ISqlSugarClient database;
    private readonly ClientApiTokenIssuer tokens;

    public BindingLoginProvider(ISqlSugarClient database, ClientApiTokenIssuer tokens)
    {
        this.database = database;
        this.tokens = tokens;
    }

    public sealed class Parameters
    {
        public string Kind { get; init; } = string.Empty;
        public string Identifier { get; init; } = string.Empty;
        public string AccessToken { get; init; } = string.Empty;
    }

    protected override bool Validate(Parameters credential)
    {
        return ValidText(credential.Kind) && ValidText(credential.Identifier) && ValidText(credential.AccessToken);
    }

    protected override async Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId,
        Parameters credential, CancellationToken cancellation)
    {
        var identity = await tokens.ValidateAsync(credential.AccessToken);
        if (!identity.IsValid || identity.ApplicationId != applicationId || string.IsNullOrEmpty(identity.SessionKeyId) ||
            (identity.PurchasePackageId.HasValue && identity.PurchasePackageId != packageId))
        {
            return null;
        }

        var user = await database.Queryable<GameUserEntity>().SingleAsync(row => row.Id == identity.UserId);
        if (user == null || user.Status != GameUserStatus.Active)
        {
            return null;
        }

        var bound = credential.Kind switch
        {
            "device" => user.DeviceId,
            "wechat" => user.WeChatId,
            "qq" => user.QqId,
            "facebook" => user.FacebookId,
            "apple" => user.AppleId,
            "google" => user.GoogleId,
            _ => null
        };
        if (bound != credential.Identifier)
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var session = await database.Queryable<SessionKeyEntity>().Where(row => row.ApplicationId == applicationId
                                                                                && row.Kid == identity.SessionKeyId && row.IsEnabled == true && row.IsDeleted == false
                                                                                && (row.NotBeforeTime == null || row.NotBeforeTime <= now) && (row.ExpireTime == null || row.ExpireTime > now)).FirstAsync();
        if (session == null || (session.PackageId > 0 && session.PackageId != packageId))
        {
            return null;
        }

        return new GameLoginProof
        {
            Subject = user.Id.ToString(CultureInfo.InvariantCulture), ExistingUserId = user.Id, SourceSession = session
        };
    }
}