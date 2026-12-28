using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using System.Text.Json.Serialization;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>按服务端登记的分包渠道验证登录，游戏票据与支付角色票据用途隔离。</summary>
public sealed class GameSessionLogin
{
    private readonly IConfiguration configuration;
    private readonly SqlSugarRepository<GameUserEntity> users;
    private readonly GameUserPasswordService passwords;
    private readonly IReadOnlyDictionary<string, IGameLoginProvider> providers;
    private readonly ClientApiTokenIssuer tokens;
    private readonly ApplicationPlayerProfileService profiles;

    public GameSessionLogin(IConfiguration configuration, SqlSugarRepository<GameUserEntity> users,
        GameUserPasswordService passwords, IEnumerable<IGameLoginProvider> providers,
        ClientApiTokenIssuer tokens, ApplicationPlayerProfileService profiles)
    {
        this.configuration = configuration;
        this.users = users;
        this.passwords = passwords;
        this.providers = providers.ToDictionary(provider => provider.Name, StringComparer.Ordinal);
        this.tokens = tokens;
        this.profiles = profiles;
        database = users.AsSugarClient();
    }
    public sealed class LoginEndpoint { }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class LoginRequest
    {
        public long PackageId { get; init; }
        public string Channel { get; init; } = string.Empty;
        public string Provider { get; init; } = string.Empty;
        public JsonElement Credential { get; init; }
    }

    public sealed record LoginResponse(string AccountId, string AccessToken, long ExpireTime, string ApplicationId)
    {
        public override string ToString()
        {
            return nameof(LoginResponse);
        }
    }
    // 登录与角色入口的线缆统一按声明名写出，不依赖字段重命名特性。
    internal static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = null };

    internal const string ProviderPrefix = "GameSession/";
    internal const string ConfigurationSection = "GameSessionLogin";
    private readonly ISqlSugarClient database;

    // 独立入口避免 MVC 请求和响应正文审计记录凭证。
    public static void Map(WebApplication application)
    {
        application.MapPost("/api/GameAccount/Login", (HttpContext context, GameSessionLogin service, LoginRequest request) =>
            service.LoginAsync(context, request)).WithMetadata(new LoginEndpoint());
        GamePlayerService.Map(application);
        GamePlayerOrder.GamePlayerOrderController.MapPlayerOrders(application);
    }

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private Task<IResult> LoginAsync(HttpContext context, LoginRequest request)
        => AuthenticateAsync(context, request, null);

    internal Task<IResult> AuthorizePlayerAsync(HttpContext context, long packageId, string channel,
        Func<GameLoginIdentityEntity, string, Task<IResult>> action)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(ClientApiEnvelope.Unauthorized());
        }
        return AuthenticateAsync(context, new LoginRequest
        {
            PackageId = packageId, Channel = channel, Provider = SessionLoginProvider.ProviderName, Credential = JsonSerializer.SerializeToElement(new SessionLoginProvider.Parameters { AccessToken = header[7..].Trim() })
        }, action);
    }

    private static bool ValidName(string name)
    {
        return name is { Length: > 0 and <= 64 } &&
            name.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '-' or '_');
    }

    private async Task<IResult> AuthenticateAsync(HttpContext context, LoginRequest request,
        Func<GameLoginIdentityEntity, string, Task<IResult>>? action)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (request.PackageId <= 0 || !ValidName(request.Channel) || !ValidName(request.Provider) ||
                request.Credential.ValueKind != JsonValueKind.Object || request.Credential.GetRawText().Length > 16384)
            {
                return ClientApiEnvelope.BadRequest();
            }

            var package = request.PackageId;
            var channel = request.Channel;
            var packageSettings = configuration.GetSection($"{ConfigurationSection}:{package}");
            var channels = packageSettings.GetSection("Channels");
            var distribution = channels.GetSection(channel);
            // 配置了新渠道表后只按显式允许项处理。旧配置仅开放原来的同名登录和续登。
            var legacy = !channels.Exists();
            if (legacy && channel is not (DeviceLoginProvider.ProviderName or WeChatMiniGameLoginProvider.ProviderName))
            {
                return ClientApiEnvelope.Forbidden();
            }
            var application = legacy ? packageSettings.GetValue<long>(channel) : distribution.GetValue<long>("ApplicationId");
            bool Allowed(string name)
            {
                return legacy
                    ? name == channel || name == SessionLoginProvider.ProviderName
                    : distribution.GetValue<bool>($"Providers:{name}");
            }
            if (application <= 0 || !providers.TryGetValue(request.Provider, out var adapter) ||
                (action == null && !Allowed(request.Provider)))
            {
                return ClientApiEnvelope.Forbidden();
            }

            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = application;
            await new ApplicationRuntimeResolver(database).RequireAsync(context, package);
            var proof = await adapter.VerifyAsync(application, package, request.Credential, context.RequestAborted);
            if (proof == null) { return ClientApiEnvelope.Unauthorized(); }

            var principal = proof.Session;
            var source = request.Provider;
            var platform = proof.PlatformId;
            if (principal != null)
            {
                // 历史会话只含摘要和随机编号，原登录方式与旧渠道同名。
                var parts = principal.SessionKeyId!.Split('.');
                source = parts.Length == 2 ? channel : parts.Length == 3 ? parts[2] : string.Empty;
                if (!ValidName(source) || source == SessionLoginProvider.ProviderName || !Allowed(source) ||
                    !providers.TryGetValue(source, out var original))
                {
                    return ClientApiEnvelope.Unauthorized();
                }
                platform = original.GetPlatformId(application, package);
            }

            // 保持历史主体摘要、D0/D1 标记和游戏服 loginScope；发行渠道只额外约束会话。
            var scope = $"{application}:{package}:{source}:{platform}";
            var prefix = scope + ":";
            string SessionBinding(string subject)
            {
                return Digest(prefix + subject + (source == channel ? string.Empty : ":" + channel));
            }

            GameLoginIdentityEntity? binding;
            if (principal != null)
            {
                var subject = principal.Provider![ProviderPrefix.Length..];
                if (!principal.SessionKeyId!.StartsWith(SessionBinding(subject) + ".", StringComparison.Ordinal))
                {
                    return ClientApiEnvelope.Unauthorized();
                }
                binding = await FindAsync(subject);
                if (binding == null || binding.UserId != principal.UserId) { return ClientApiEnvelope.Unauthorized(); }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(proof.Subject)) { return ClientApiEnvelope.Unauthorized(); }
                var digest = Digest(prefix + proof.Subject);
                if (proof.DeviceMarker.Length != 0) { digest = proof.DeviceMarker + digest[2..]; }
                binding = await FindAsync(digest) ?? await CreateAsync(application, package, digest, proof.PayerDigest, platform);
                if (binding == null || binding.PayerDigest != proof.PayerDigest) { return ClientApiEnvelope.Unauthorized(); }
            }
            if (binding == null || binding.ApplicationId != application || binding.PackageId != package ||
                binding.IsEnabled != true || binding.IsDeleted != false || binding.UserId <= 0 ||
                (source == WeChatMiniGameLoginProvider.ProviderName) != !string.IsNullOrEmpty(binding.PayerDigest))
            {
                return ClientApiEnvelope.Unauthorized();
            }
            var owner = await PaymentOwnerAsync(application, binding.PayerDigest, platform);
            if (owner != null && owner != binding.UserId) { return ClientApiEnvelope.Unauthorized(); }
            await profiles.EnsureAsync(application, binding.UserId);
            var user = await database.Queryable<GameUserEntity>().SingleAsync(row => row.Id == binding.UserId);
            if (user == null || user.Status != GameUserStatus.Active) { return ClientApiEnvelope.Unauthorized(); }
            // 仅在验签、用途、归属和当前账号状态均通过后返回可恢复的过期标识。
            if (principal?.IsExpired == true)
            {
                return ClientApiEnvelope.Rejected(StatusCodes.Status401Unauthorized, AuthErrorCode.TokenExpired);
            }
            if (action != null) { return await action(binding, scope); }

            var sessionKey = SessionBinding(binding.SubjectDigest) + "." + Guid.NewGuid().ToString("N");
            if (source != channel) { sessionKey += "." + source; }
            var access = await tokens.IssueAsync(user, ProviderPrefix + binding.SubjectDigest, application, sessionKey, package);
            if (proof.SavePaymentSessionAsync != null)
            {
                await proof.SavePaymentSessionAsync(user.Id, access.ExpireTime, context.RequestAborted);
            }
            return ClientApiEnvelope.Success(new LoginResponse(user.Id.ToString(), access.Token, access.ExpireTime, application.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch (BadHttpRequestException) { return ClientApiEnvelope.Forbidden(); }
        catch (Exception) { return ClientApiEnvelope.Unavailable(); } // 上游异常可能包含请求地址和凭证
    }

    private Task<GameLoginIdentityEntity> FindAsync(string digest) =>
        database.Queryable<GameLoginIdentityEntity>().ClearFilter().SingleAsync(row => row.SubjectDigest == digest);

    private async Task<long?> PaymentOwnerAsync(long application, string payer, string? applicationName)
    {
        if (string.IsNullOrEmpty(payer)) { return null; }
        var payment = await database.Queryable<GamePurchaseWeChatBindingEntity>().ClearFilter()
            .SingleAsync(row => row.ApplicationId == application && row.PayerDigest == payer);
        if (payment == null) { return null; }
        if (payment.IsEnabled != true || payment.IsDeleted != false || payment.WeChatApplicationId != applicationName)
        {
            throw new BadHttpRequestException("支付身份冲突", 403);
        }
        return payment.UserId;
    }

    private async Task<GameLoginIdentityEntity> CreateAsync(long application, long package, string digest, string payer, string? applicationName)
    {
        await database.Ado.BeginTranAsync();
        try
        {
            var owner = await PaymentOwnerAsync(application, payer, applicationName);
            if (owner == null)
            {
                var account = await GameUserController.RegisterIdentityAsync(users, new GameUserGuestRegisterEntityRequest
                {
                    UserName = Guid.NewGuid().ToString("N"), Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), PackageId = package
                }, passwords);
                owner = account.Id;
            }
            var identity = new GameLoginIdentityEntity
            {
                ApplicationId = application, PackageId = package, SubjectDigest = digest, UserId = owner.Value,
                PayerDigest = payer, IsEnabled = true, IsDeleted = false
            };
            if (await database.Insertable(identity).ExecuteCommandAsync() != 1) { throw new InvalidOperationException(); }
            await database.Ado.CommitTranAsync();
            return identity;
        }
        catch (Exception failure)
        {
            await database.Ado.RollbackTranAsync();
            if (!PurchaseOrderService.IsUniqueViolation(failure)) { throw; }
            return await FindAsync(digest);
        }
    }
}
