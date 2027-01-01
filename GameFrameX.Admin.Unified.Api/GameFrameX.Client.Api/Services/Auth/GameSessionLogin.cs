using GameFrameX.Core.Service.GameLoginConfiguration;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Service.Base;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>按服务端登记的分包渠道验证登录，游戏票据与支付角色票据用途隔离。</summary>
public sealed class GameSessionLogin
{
    private readonly SqlSugarRepository<GameUserEntity> users;
    private readonly GameUserPasswordService passwords;
    private readonly IReadOnlyDictionary<string, IGameLoginProvider> providers;
    private readonly ClientApiTokenIssuer tokens;
    private readonly ApplicationPlayerProfileService profiles;

    public GameSessionLogin(SqlSugarRepository<GameUserEntity> users,
        GameUserPasswordService passwords, IEnumerable<IGameLoginProvider> providers,
        ClientApiTokenIssuer tokens)
    {
        this.users = users;
        this.passwords = passwords;
        this.providers = providers.ToDictionary(provider => provider.Name, StringComparer.Ordinal);
        this.tokens = tokens;
        database = users.Context;
        profiles = new ApplicationPlayerProfileService(database);
    }

    /// <summary>玩家会话入口可省略传输签名，主动携带签名头的请求仍须经过验签中间件。</summary>
    public sealed class LoginEndpoint : Attribute
    {
        public static bool RequiresSignatureValidation(HttpContext context)
        {
            return context.GetEndpoint()?.Metadata.GetMetadata<LoginEndpoint>() == null ||
                   context.Request.Headers.ContainsKey(SignatureValidationMiddleware.ColaSignatureHeader);
        }
    }

    internal const string ProviderPrefix = "GameSession/";
    private readonly ISqlSugarClient database;

    private static string Digest(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    }

    internal async Task<IResult> LoginAsync(HttpContext context, GameAccountLoginRequest request)
    {
        if (request.Purpose == null)
        {
            return await AuthenticateAsync(context, request, null);
        }

        // 订单签名票据只能经机器签名入口申请。普通游戏登录不能获得签名密钥。
        if (request.Purpose != "player-order" || request.Provider != WeChatMiniGameLoginProvider.ProviderName ||
            request.Channel != WeChatMiniGameLoginProvider.ProviderName ||
            context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] is not VerifiedSignatureKey { IsPlayerSession: false })
        {
            return ClientApiEnvelope.Forbidden();
        }

        if (request.Credential.ValueKind != JsonValueKind.Object || request.Credential.GetRawText().Length > 16384)
        {
            return ClientApiEnvelope.BadRequest();
        }

        GamePlayerOrderAuthorizeRequest? credential;
        try
        {
            credential = JsonHelper.Deserialize<GamePlayerOrderAuthorizeRequest>(request.Credential.GetRawText(),
                Core.Serialization.JsonSerializerOptionsProvider.LoginCredential);
        }
        catch (JsonException)
        {
            return ClientApiEnvelope.BadRequest();
        }

        if (credential == null)
        {
            return ClientApiEnvelope.BadRequest();
        }

        var authorization = context.RequestServices.GetRequiredService<GamePlayerOrderAuthorizationService>();
        return ClientApiEnvelope.Json(await authorization.AuthorizeAsync(context, request.PackageId, credential));
    }

    internal Task<IResult> AuthorizePlayerAsync(HttpContext context, long packageId, string channel,
        Func<GameLoginIdentityEntity, string, Task<IResult>> action)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(ClientApiEnvelope.Unauthorized());
        }

        return AuthenticateAsync(context, new GameAccountLoginRequest
        {
            PackageId = packageId,
            Channel = channel,
            Provider = SessionLoginProvider.ProviderName,
            Credential = JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(
                new SessionLoginProvider.Parameters { AccessToken = header[7..].Trim() }, JsonSerializerOptions.Default))
        }, action);
    }

    private async Task<IResult> AuthenticateAsync(HttpContext context, GameAccountLoginRequest request,
        Func<GameLoginIdentityEntity, string, Task<IResult>>? action)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (request.PackageId <= 0 || !ApplicationLoginSettings.ValidName(request.Channel) || !ApplicationLoginSettings.ValidName(request.Provider) ||
                request.Credential.ValueKind != JsonValueKind.Object || request.Credential.GetRawText().Length > 16384)
            {
                return ClientApiEnvelope.BadRequest();
            }

            var package = request.PackageId;
            var channel = request.Channel;
            var distribution = await database.Queryable<GameAppPackageEntity>()
                .FirstAsync(item => item.Id == package && item.IsEnabled == true && item.IsDeleted == false);
            if (distribution == null)
            {
                return ClientApiEnvelope.Forbidden();
            }

            var application = distribution.ApplicationId;
            var ownerSettings = await database.Queryable<ApplicationEntity>()
                .FirstAsync(item => item.Id == application && item.IsEnabled == true && item.IsDeleted == false);
            var enabled = ApplicationLoginSettings.Read(ownerSettings?.LoginProviders);
            var snapshot = LoginConfigurationSnapshot.Read(distribution.LoginConfiguration);
            var credentials = snapshot.Entries.GetValueOrDefault($"{channel}:{WeChatMiniGameLoginProvider.ProviderName}");
            var sourceId = credentials == null ? distribution.WeChatLoginSourceId.GetValueOrDefault() : credentials.SourcePackageId.GetValueOrDefault();
            var sharedSources = ApplicationLoginSettings.Read(ownerSettings?.WeChatLoginSources);
            IGameLoginProvider Resolve(IGameLoginProvider provider)
            {
                if (provider is not WeChatMiniGameLoginProvider weChat)
                {
                    return provider;
                }
                if (credentials != null && credentials.SourcePackageId == null)
                {
                    return weChat.ForCredentials(application, package, credentials);
                }
                return sourceId > 0 && sourceId != package ? weChat.ForLoginSource(sourceId) : provider;
            }
            var grants = ApplicationLoginSettings.Read(distribution.LoginGrants);

            bool Allowed(string name)
            {
                var grant = $"{channel}:{name}";
                return enabled.Contains(name) && grants.Contains(grant) && snapshot.Entries.GetValueOrDefault(grant)?.Enabled != false &&
                       (name != WeChatMiniGameLoginProvider.ProviderName || sourceId == 0 || sharedSources.Contains(sourceId.ToString()));
            }

            if (ownerSettings == null || application <= 0 || !grants.Any(grant => grant.StartsWith(channel + ":", StringComparison.Ordinal)) ||
                !providers.TryGetValue(request.Provider, out var adapter) ||
                (action == null && !Allowed(request.Provider)))
            {
                return ClientApiEnvelope.Forbidden();
            }

            if (request.Provider is PasswordLoginProvider.ProviderName or BindingLoginProvider.ProviderName || context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem))
            {
                if (context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] is not VerifiedSignatureKey { IsPlayerSession: false } ||
                    await new ApplicationRuntimeResolver(database).RequireAsync(context, package) != application)
                {
                    return ClientApiEnvelope.Forbidden();
                }
            }

            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = application;
            await new ApplicationRuntimeResolver(database).RequireAsync(context, package);
            var proof = await Resolve(adapter).VerifyAsync(application, package, request.Credential, context.RequestAborted);
            if (proof == null)
            {
                return request.Provider == BindingLoginProvider.ProviderName ? ClientApiEnvelope.Forbidden() : ClientApiEnvelope.Unauthorized();
            }

            var principal = proof.Session;
            var source = request.Provider;
            var platform = proof.PlatformId;
            if (principal != null)
            {
                var parts = principal.SessionKeyId!.Split('.');
                source = parts.Length == 3 ? parts[2] : string.Empty;
                if (!ApplicationLoginSettings.ValidName(source) || source == SessionLoginProvider.ProviderName || !Allowed(source) ||
                    !providers.TryGetValue(source, out var original))
                {
                    return ClientApiEnvelope.Unauthorized();
                }

                platform = Resolve(original).GetPlatformId(application, package);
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
                if (binding == null || binding.UserId != principal.UserId)
                {
                    return ClientApiEnvelope.Unauthorized();
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(proof.Subject))
                {
                    return ClientApiEnvelope.Unauthorized();
                }

                var digest = Digest(prefix + proof.Subject);
                if (proof.DeviceMarker.Length != 0)
                {
                    digest = proof.DeviceMarker + digest[2..];
                }

                binding = await FindAsync(digest) ?? await CreateAsync(application, package, digest, proof.PayerDigest, platform, proof.ExistingUserId);
                if (binding == null || binding.PayerDigest != proof.PayerDigest ||
                    (proof.ExistingUserId.HasValue && binding.UserId != proof.ExistingUserId.Value))
                {
                    return ClientApiEnvelope.Unauthorized();
                }
            }

            if (binding == null || binding.ApplicationId != application || binding.PackageId != package ||
                binding.IsEnabled != true || binding.IsDeleted != false || binding.UserId <= 0 ||
                source == WeChatMiniGameLoginProvider.ProviderName != !string.IsNullOrEmpty(binding.PayerDigest))
            {
                return ClientApiEnvelope.Unauthorized();
            }

            var owner = await PaymentOwnerAsync(application, binding.PayerDigest, platform);
            if (owner != null && owner != binding.UserId)
            {
                return ClientApiEnvelope.Unauthorized();
            }

            var signed = source is PasswordLoginProvider.ProviderName or BindingLoginProvider.ProviderName;
            if (!signed || principal?.IsExpired == true)
            {
                await profiles.EnsureAsync(application, binding.UserId);
            }

            var user = await database.Queryable<GameUserEntity>().SingleAsync(row => row.Id == binding.UserId);
            if (user == null || user.Status != GameUserStatus.Active)
            {
                return ClientApiEnvelope.Unauthorized();
            }

            // 仅在验签、用途、归属和当前账号状态均通过后返回可恢复的过期标识。
            if (principal?.IsExpired == true)
            {
                return ClientApiEnvelope.Rejected(StatusCodes.Status401Unauthorized, AuthErrorCode.TokenExpired);
            }

            var previous = proof.SourceSession;
            if (signed && principal != null)
            {
                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                previous = await database.Queryable<SessionKeyEntity>().Where(row => row.ApplicationId == application &&
                                                                                     row.PackageId == package && row.Kid == principal.SessionKeyId && row.IsEnabled == true &&
                                                                                     row.IsDeleted == false && (row.NotBeforeTime == null || row.NotBeforeTime <= now) &&
                                                                                     (row.ExpireTime == null || row.ExpireTime > now)).FirstAsync();
                if (previous == null)
                {
                    return ClientApiEnvelope.Unauthorized();
                }
            }

            async Task<IResult> IssueAsync()
            {
                if (signed)
                {
                    await profiles.EnsureAsync(application, binding.UserId);
                }

                if (action != null)
                {
                    return await action(binding, scope);
                }

                var sessionKey = SessionBinding(binding.SubjectDigest) + "." + Guid.NewGuid().ToString("N") + "." + source;
                var access = await tokens.IssueAsync(user, ProviderPrefix + binding.SubjectDigest, application, sessionKey, package);
                if (proof.SavePaymentSessionAsync != null)
                {
                    await proof.SavePaymentSessionAsync(user.Id, access.ExpireTime, context.RequestAborted);
                }

                var session = signed
                    ? await context.RequestServices.GetRequiredService<ClientApiSessionKeyIssuer>()
                        .IssueAsync(access.ExpireTime, application, sessionKey, package)
                    : null;
                return ClientApiEnvelope.Success(new GameAccountLoginResponse
                {
                    AccountId = user.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    AccessToken = access.Token,
                    ExpireTime = access.ExpireTime,
                    ApplicationId = application.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    SessionKeyId = session?.Kid,
                    SessionKeySecret = session?.Secret
                });
            }

            if (!signed || action != null)
            {
                return await IssueAsync();
            }

            return await CommitAccountAsync(database, async () =>
            {
                if (previous != null)
                {
                    ParentSnapshots.Track(previous);
                }

                return await IssueAsync();
            });
        }
        catch (BadHttpRequestException)
        {
            return ClientApiEnvelope.Forbidden();
        }
        catch (Exception)
        {
            return ClientApiEnvelope.Unavailable();
        } // 上游异常可能包含请求地址和凭证
    }

    /// <summary>账号和档案写入与会话签发一起提交。并发首次建档可能使 PostgreSQL 事务中止，须整笔回滚后重读。</summary>
    internal static Task<T> CommitAccountAsync<T>(ISqlSugarClient database, Func<Task<T>> write, bool claimsIdentifier = false)
    {
        return OptimisticRetry.ExecuteAsync(async () =>
        {
            using (ParentSnapshots.BeginScope())
            {
                if (claimsIdentifier)
                    // 用户名与绑定邮箱跨列共享名称，串行化检查与写入，避免两个请求同时占用。
                {
                    await database.Ado.BeginTranAsync(System.Data.IsolationLevel.Serializable);
                }
                else
                {
                    await database.Ado.BeginTranAsync();
                }

                var committing = false;
                try
                {
                    var result = await write();
                    await ParentSnapshots.ConfirmPendingAsync(database);
                    committing = true;
                    await database.Ado.CommitTranAsync();
                    return result;
                }
                catch (Npgsql.PostgresException exception) when (committing && OptimisticRetry.IsVersionConflict(exception))
                {
                    // PostgreSQL 在提交时已回滚冲突事务。再次回滚会覆盖原错误，令外层无法重试。
                    database.Ado.Transaction = null;
                    throw;
                }
                catch
                {
                    await database.Ado.RollbackTranAsync();
                    throw;
                }
            }
        }, failure => OptimisticRetry.IsVersionConflict(failure) || GamePlayerOrderStorage.IsUniqueViolation(failure)
                                                                 || failure.GetBaseException() is Npgsql.PostgresException { SqlState: "25P02" });
    }

    private Task<GameLoginIdentityEntity> FindAsync(string digest)
    {
        return database.Queryable<GameLoginIdentityEntity>().ClearFilter().SingleAsync(row => row.SubjectDigest == digest);
    }

    private async Task<long?> PaymentOwnerAsync(long application, string payer, string? applicationName)
    {
        if (string.IsNullOrEmpty(payer))
        {
            return null;
        }

        var payment = await database.Queryable<GameWeChatMiniGameBindingEntity>().ClearFilter()
            .SingleAsync(row => row.ApplicationId == application && row.PayerDigest == payer);
        if (payment == null)
        {
            return null;
        }

        if (payment.IsEnabled != true || payment.IsDeleted != false || payment.WeChatApplicationId != applicationName)
        {
            throw new BadHttpRequestException("支付身份冲突", 403);
        }

        return payment.UserId;
    }

    private async Task<GameLoginIdentityEntity> CreateAsync(long application, long package, string digest, string payer, string? applicationName, long? existingUserId)
    {
        await database.Ado.BeginTranAsync();
        try
        {
            var owner = existingUserId ?? await PaymentOwnerAsync(application, payer, applicationName);
            if (owner == null)
            {
                var account = await GameAccountController.RegisterIdentityAsync(users, new GameAccountGuestRegisterRequest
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
            if (await database.Insertable(identity).ExecuteCommandAsync() != 1)
            {
                throw new InvalidOperationException();
            }

            await database.Ado.CommitTranAsync();
            return identity;
        }
        catch (Exception failure)
        {
            await database.Ado.RollbackTranAsync();
            if (!GamePlayerOrderStorage.IsUniqueViolation(failure))
            {
                throw;
            }

            return await FindAsync(digest);
        }
    }
}