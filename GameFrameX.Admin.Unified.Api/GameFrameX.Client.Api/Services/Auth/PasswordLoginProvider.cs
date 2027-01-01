using System.Globalization;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>只验证现有全局账号。标识冲突时不得按密码试探并选择账号。</summary>
public sealed class PasswordLoginProvider
    : GameLoginProvider<PasswordLoginProvider.Parameters>
{
    private readonly ISqlSugarClient database;
    private readonly GameUserPasswordService passwords;

    public PasswordLoginProvider(ISqlSugarClient database, GameUserPasswordService passwords)
    {
        this.database = database;
        this.passwords = passwords;
    }

    public const string ProviderName = GameFrameX.Core.Service.Application.ApplicationLoginSettings.Password;
    public override string Name => ProviderName;

    public sealed class Parameters
    {
        public string Identifier { get; init; } = string.Empty;
        public string Password { get; init; } = string.Empty;
    }

    protected override bool Validate(Parameters credential)
    {
        return IsValidCredential(credential.Identifier, credential.Password);
    }

    internal static bool IsValidCredential(string? identifier, string? password)
    {
        return ValidText(identifier) && ValidText(password);
    }

    protected override async Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId,
        Parameters credential, CancellationToken cancellation)
    {
        // 与历史注册和邮件绑定一致，精确匹配，不能通过大小写折叠改变已有身份。
        var identifier = credential.Identifier;
        var matches = await database.Queryable<GameUserEntity>()
            .Where(user => user.UserName == identifier || user.Email == identifier).Take(2).ToListAsync(cancellation);
        var account = matches.Count == 1 ? matches[0] : null;
        var username = account?.UserName == identifier;
        var email = account?.Email == identifier;

        bool Verify(string? hash)
        {
            var missing = string.IsNullOrWhiteSpace(hash);
            return passwords.Verify(credential.Password, missing ? GameUserPasswordService.EnumerationDecoyHash : hash!) && !missing;
        }

        // 同一账号可以同时使用相同用户名和邮箱，两份密码仍各自有效。
        var valid = Verify(username ? account?.Password : null) | Verify(email ? account?.EmailPassword : null);
        if (!valid || account == null || account.Status != GameUserStatus.Active)
        {
            return null;
        }

        return new GameLoginProof { Subject = account.Id.ToString(CultureInfo.InvariantCulture), ExistingUserId = account.Id };
    }
}