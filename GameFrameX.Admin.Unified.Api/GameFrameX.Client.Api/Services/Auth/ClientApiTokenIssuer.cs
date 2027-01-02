using GameFrameX.Core.Logging;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>
/// Client API 账号访问令牌签发服务。
/// <para>签名密钥与有效期从主库 <see cref="IClientApiOptionsProvider"/> 读取；未配置密钥时抛出异常。</para>
/// </summary>
public sealed class ClientApiTokenIssuer
{
    public const string UserIdClaim = "userId";
    public const string TokenUseClaim = "tokenUse";
    public const string ClientApiAccessTokenUse = "client_api_access";
    public const string ClientApiTokenAudience = "client-api";

    private readonly IClientApiOptionsProvider _optionsProvider;
    private readonly SqlSugar.ISqlSugarClient? _database;
    private readonly JsonWebTokenHandler _handler = new();

    /// <summary>
    /// </summary>
    public ClientApiTokenIssuer(IClientApiOptionsProvider optionsProvider, SqlSugar.ISqlSugarClient? database = null)
    {
        _optionsProvider = optionsProvider;
        _database = database;
    }

    /// <summary>
    /// 为登录后的游戏账号签发 Client API 访问令牌。
    /// </summary>
    public async Task<ClientApiTokenResponse> IssueAsync(GameUserEntity user, string provider, long applicationId = 0, string? sessionKeyId = null, long? purchasePackageId = null)
    {
        var policy = await _optionsProvider.GetTokenPolicyAsync();
        var signingKey = policy.SigningKey
                         ?? throw new InvalidOperationException("主库未配置 Client API 访问令牌签名密钥，禁止回落到进程级密钥。");

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(Math.Max(1, policy.LifetimeMinutes));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = ClientApiPlatformDefaults.GameLoginTicketIssuer,
            Audience = ClientApiTokenAudience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(UserIdClaim, user.Id.ToString()),
                new Claim(TokenUseClaim, ClientApiAccessTokenUse),
                new Claim("applicationId", applicationId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new Claim("status", user.Status.ToString()),
                new Claim("provider", provider ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Jti, sessionKeyId ?? Guid.NewGuid().ToString("N"))
            }),
            SigningCredentials = CreateSigningCredentials(signingKey, "client-api-hmac-v1")
        };

        if (purchasePackageId is > 0)
        {
            descriptor.Subject.AddClaim(new Claim("purchasePackageId", purchasePackageId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        return new ClientApiTokenResponse(_handler.CreateToken(descriptor), TimerHelper.DateTimeToSeconds(expiresAt.UtcDateTime, true));
    }

    /// <summary>
    /// 校验 Client API 访问令牌并返回账号 ID。
    /// </summary>
    public Task<ClientApiTokenValidationResponse> ValidateAsync(string token)
    {
        return ValidateCoreAsync(token, false);
    }

    internal Task<ClientApiTokenValidationResponse> InspectSessionAsync(string token)
    {
        return ValidateCoreAsync(token, true);
    }

    private async Task<ClientApiTokenValidationResponse> ValidateCoreAsync(string token, bool distinguishExpiration)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return ClientApiTokenValidationResponse.Fail;
        }

        string? signingKey;
        if (_database == null)
        {
            ClientRequestTrace.Current?.Step("读取会话令牌策略");
            signingKey = (await _optionsProvider.GetTokenPolicyAsync()).SigningKey;
        }
        else
        {
            long candidateApplication;
            try
            {
                var candidate = new JsonWebToken(token);
                long.TryParse(candidate.Claims.FirstOrDefault(c => c.Type == "applicationId")?.Value, out candidateApplication);
            }
            catch (Exception exception) when (exception is ArgumentException or SecurityTokenException or FormatException)
            {
                return ClientApiTokenValidationResponse.Fail;
            }

            // 未验证的声明只用于选择验签材料，绝不作为已认证归属；旧令牌仅在策略唯一时兼容。
            var query = _database.Queryable<Entity.Business.ClientApiConfig.ClientApiPolicyEntity>()
                .Where(x => x.IsEnabled == true && x.IsDeleted == false);
            Entity.Business.ClientApiConfig.ClientApiPolicyEntity? row;
            if (candidateApplication > 0)
            {
                ClientRequestTrace.Current?.Step("查询指定应用的会话配置");
                row = await query.Where(x => x.ApplicationId == candidateApplication).OrderByDescending(x => x.Id).FirstAsync();
            }
            else
            {
                ClientRequestTrace.Current?.Step("查找唯一会话配置");
                var rows = await query.Take(2).ToListAsync();
                row = rows.Count == 1 ? rows[0] : null;
            }

            signingKey = Core.Service.Business.SecretCrypto.DecryptCached(row?.SigningKey);
        }

        if (string.IsNullOrWhiteSpace(signingKey))
            // 当前策略行未配置签名密钥，无法校验任何令牌
        {
            return ClientApiTokenValidationResponse.Fail;
        }

        var parameters = new TokenValidationParameters
        {
            ValidIssuer = ClientApiPlatformDefaults.GameLoginTicketIssuer,
            ValidAudience = ClientApiTokenAudience,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = CreateSecurityKey(signingKey),
            ClockSkew = TimeSpan.FromSeconds(10)
        };
        ClientRequestTrace.Current?.Step("验证令牌签名与有效期");
        var result = await _handler.ValidateTokenAsync(token, parameters);
        var expired = distinguishExpiration && !result.IsValid && result.Exception is SecurityTokenExpiredException;
        if (expired)
        {
            // 首次生命周期验证可能先于验签失败。重新完整验证，仅接受确已过期且生效时间合法的令牌。
            parameters.LifetimeValidator = (start, end, _, policy) =>
                end.HasValue && end.Value < DateTime.UtcNow - policy.ClockSkew &&
                (!start.HasValue || start.Value <= end.Value);
            ClientRequestTrace.Current?.Step("复核过期令牌身份");
            result = await _handler.ValidateTokenAsync(token, parameters);
        }

        if (!result.IsValid)
        {
            return ClientApiTokenValidationResponse.Fail;
        }

        var claims = result.ClaimsIdentity.Claims.ToArray();
        var tokenUse = claims.FirstOrDefault(c => c.Type == TokenUseClaim)?.Value;
        var userIdText = claims.FirstOrDefault(c => c.Type == UserIdClaim)?.Value ??
                         claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Sub)?.Value;
        long.TryParse(claims.FirstOrDefault(c => c.Type == "applicationId")?.Value, out var applicationId);
        return tokenUse == ClientApiAccessTokenUse && long.TryParse(userIdText, out var userId)
            ? new ClientApiTokenValidationResponse(!expired, userId, applicationId)
            {
                IsExpired = expired, SessionKeyId = claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.Jti)?.Value,
                Provider = claims.FirstOrDefault(c => c.Type == "provider")?.Value,
                PurchasePackageId = long.TryParse(claims.FirstOrDefault(c => c.Type == "purchasePackageId")?.Value, out var pkg) ? pkg : null
            }
            : ClientApiTokenValidationResponse.Fail;
    }

    internal SigningCredentials CreateSigningCredentials(string configuredKey, string keyId)
    {
        var key = CreateSecurityKey(configuredKey);
        key.KeyId = keyId;
        return new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    private static SymmetricSecurityKey CreateSecurityKey(string configuredKey)
    {
        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            throw new InvalidOperationException("Client API token signing key is not configured.");
        }

        return new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey)));
    }
}