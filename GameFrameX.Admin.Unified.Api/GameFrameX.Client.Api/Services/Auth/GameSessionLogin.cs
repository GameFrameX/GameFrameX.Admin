using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.WechatMiniGame;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>按服务端登记的分包渠道验证登录，游戏票据与支付角色票据用途隔离。</summary>
public sealed class GameSessionLogin
{
    private readonly IConfiguration configuration;
    private readonly SqlSugarRepository<GameUserEntity> users;
    private readonly GameUserPasswordService passwords;
    private readonly IWeChatMiniGameOptionsProvider options;
    private readonly IWeChatMiniGameIdentityClient weChat;
    private readonly ClientApiTokenIssuer tokens;
    private readonly ApplicationPlayerProfileService profiles;

    public GameSessionLogin(IConfiguration configuration, SqlSugarRepository<GameUserEntity> users,
        GameUserPasswordService passwords, IWeChatMiniGameOptionsProvider options, IWeChatMiniGameIdentityClient weChat,
        ClientApiTokenIssuer tokens, ApplicationPlayerProfileService profiles)
    {
        this.configuration = configuration;
        this.users = users;
        this.passwords = passwords;
        this.options = options;
        this.weChat = weChat;
        this.tokens = tokens;
        this.profiles = profiles;
        database = users.AsSugarClient();
    }
    public sealed class LoginEndpoint { }
    public sealed record LoginRequest(long PackageId, string Channel, string? Code, string? DeviceSecret, string? AccessToken);
    public sealed record LoginResponse(string AccountId, string AccessToken);
    // 登录与角色入口的线缆统一按声明名写出，不依赖字段重命名特性。
    internal static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = null };

    private const string ProviderPrefix = "GameSession/";
    internal const string ConfigurationSection = "GameSessionLogin";
    private const string WeChatChannel = "wechatminigame";
    private const string DeviceChannel = "device";
    private readonly ISqlSugarClient database;

    // 独立入口避免 MVC 请求和响应正文审计记录凭证。
    public static void Map(WebApplication application)
    {
        application.MapPost("/api/GameAccount/Login", (HttpContext context, GameSessionLogin service, LoginRequest request) =>
            service.LoginAsync(context, request)).WithMetadata(new LoginEndpoint());
        GamePlayerService.Map(application);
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
            return Task.FromResult(Results.Unauthorized());
        }
        return AuthenticateAsync(context, new LoginRequest(packageId, channel, null, null, header[7..].Trim()), action);
    }

    private async Task<IResult> AuthenticateAsync(HttpContext context, LoginRequest request,
        Func<GameLoginIdentityEntity, string, Task<IResult>>? action)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (request.PackageId <= 0 || request.Channel is not (WeChatChannel or DeviceChannel) ||
                new[] { request.Code, request.DeviceSecret, request.AccessToken }.Count(value => value != null) != 1)
            {
                return Results.BadRequest();
            }
            var package = request.PackageId;
            var application = configuration.GetValue<long>($"{ConfigurationSection}:{package}:{request.Channel}");
            if (application <= 0) { return Results.StatusCode(403); }
            // 此映射由运维配置，包号只作索引。交叉核实主库的应用和分包。
            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = application;
            await new ApplicationRuntimeResolver(database).RequireAsync(context, package);
            var scope = $"{application}:{package}:{request.Channel}";
            var settings = request.Channel == WeChatChannel ? options.FindForPackage(application, package) : null;
            if (request.Channel == WeChatChannel && (settings == null || string.IsNullOrWhiteSpace(settings.AppId) ||
                string.IsNullOrWhiteSpace(settings.AppSecret))) { return Results.StatusCode(503); }
            var prefix = $"{scope}:{settings?.AppId}:";
            GameLoginIdentityEntity? binding;
            if (request.AccessToken != null)
            {
                if (request.AccessToken.Length is 0 or > 4096) { return Results.Unauthorized(); }
                var principal = await tokens.ValidateAsync(request.AccessToken);
                if (!principal.IsValid || principal.ApplicationId != application || principal.PurchasePackageId != package ||
                    principal.Provider?.StartsWith(ProviderPrefix, StringComparison.Ordinal) != true)
                {
                    return Results.Unauthorized();
                }
                var subject = principal.Provider[ProviderPrefix.Length..];
                binding = await FindAsync(subject);
                if (binding == null || binding.UserId != principal.UserId || principal.SessionKeyId?.StartsWith(Digest(prefix + subject) + ".", StringComparison.Ordinal) != true)
                {
                    return Results.Unauthorized();
                }
            }
            else
            {
                string credential;
                string payer = string.Empty;
                if (settings != null)
                {
                    if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 256) { return Results.BadRequest(); }
                    WeChatMiniGameIdentityResult verified;
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(7));
                        verified = await weChat.CodeToSessionAsync(settings, request.Code, timeout.Token);
                    }
                    if (!verified.Success || string.IsNullOrWhiteSpace(verified.OpenId) || string.IsNullOrWhiteSpace(verified.SessionKey))
                    {
                        return Results.Unauthorized();
                    }
                    credential = verified.OpenId;
                    payer = WeChatMiniGameSignature.PayerDigest(settings.AppId, credential);
                }
                else
                {
                    // 安装密钥或旧版随机重登令牌，禁止设备编号作为证明。
                    if (request.DeviceSecret is not { Length: 48 or 64 } secret || !secret.All(char.IsAsciiHexDigit))
                    {
                        return Results.BadRequest();
                    }
                    credential = secret;
                }
                var digest = Digest(prefix + credential);
                if (settings == null)
                {
                    // D0 必须由冻结清单找回旧角色。D1 是随机安装密钥，可建立新角色。
                    digest = (credential.Length == 48 ? "D0" : "D1") + digest.Substring(2);
                }
                binding = await FindAsync(digest) ?? await CreateAsync(application, package, digest, payer, settings?.AppId);
            }
            if (binding == null || binding.ApplicationId != application || binding.PackageId != package ||
                binding.IsEnabled != true || binding.IsDeleted != false || binding.UserId <= 0 ||
                (settings != null) != !string.IsNullOrEmpty(binding.PayerDigest))
            {
                return Results.Unauthorized();
            }
            var owner = await PaymentOwnerAsync(application, binding.PayerDigest, settings?.AppId);
            if (owner != null && owner != binding.UserId) { return Results.Unauthorized(); }
            await profiles.EnsureAsync(application, binding.UserId);
            var user = await database.Queryable<GameUserEntity>().SingleAsync(row => row.Id == binding.UserId);
            if (user == null || user.Status != GameUserStatus.Active) { return Results.Unauthorized(); }
            if (action != null)
            {
                return await action(binding, scope + ":" + settings?.AppId);
            }
            var access = await tokens.IssueAsync(user, ProviderPrefix + binding.SubjectDigest, application, Digest(prefix + binding.SubjectDigest) + "." + Guid.NewGuid().ToString("N"), package);
            return Results.Json(new LoginResponse(user.Id.ToString(), access.Token), Wire);
        }
        catch (BadHttpRequestException) { return Results.StatusCode(403); }
        catch (Exception) { return Results.StatusCode(503); } // 上游异常可能包含请求地址和凭证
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
