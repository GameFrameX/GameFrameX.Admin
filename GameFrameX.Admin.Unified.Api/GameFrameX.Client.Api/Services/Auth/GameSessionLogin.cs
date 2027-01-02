using GameFrameX.Core.Logging;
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
    private readonly ILogger<GameSessionLogin> logger;
    private readonly ClientApiTokenIssuer tokens;
    private readonly ApplicationPlayerProfileService profiles;

    public GameSessionLogin(SqlSugarRepository<GameUserEntity> users,
        GameUserPasswordService passwords, IEnumerable<IGameLoginProvider> providers,
        ClientApiTokenIssuer tokens, ILogger<GameSessionLogin> logger)
    {
        this.logger = logger;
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
        using (var localTrace = ClientRequestTrace.Current == null ? new ClientRequestTrace(context.TraceIdentifier, "GameAccount.Login") : null)
        {
            var trace = ClientRequestTrace.Current!;
            var credential = request.Credential;
            var codeLength = credential.ValueKind == JsonValueKind.Object &&
                             credential.TryGetProperty(nameof(WeChatMiniGameLoginProvider.Parameters.Code), out var code) &&
                             code.ValueKind == JsonValueKind.String ? code.GetString()?.Length : null;
            var channel = ApplicationLoginSettings.ValidName(request.Channel) ? request.Channel : "无效";
            var provider = ApplicationLoginSettings.ValidName(request.Provider) ? request.Provider : "无效";
            var purpose = request.Purpose switch { null => "游戏会话", "player-order" => "player-order", _ => "无效" };
            trace.Write($"请求 POST /api/GameAccount/Login PackageId={request.PackageId} Channel={channel} Provider={provider} Purpose={purpose} Credential={credential.ValueKind} Code长度={codeLength} 请求字节={context.Request.ContentLength} 已验签={context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem)}");
            try
            {
                var result = await ProcessLoginAsync(context, request);
                var status = (result as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status200OK;
                var response = (result as IValueHttpResult)?.Value;
                var summary = response switch
                {
                    HttpJsonResultData<BaseOperationAckResponse> error => $"code={error.Code} data=null",
                    HttpJsonResultData<GameAccountLoginResponse> login => $"code={login.Code} ApplicationId={login.Data?.ApplicationId} AccountId={login.Data?.AccountId} ExpireTime={login.Data?.ExpireTime} AccessToken长度={login.Data?.AccessToken?.Length} 已签发会话密钥={login.Data?.SessionKeySecret != null}",
                    HttpJsonResultData<GamePlayerOrderAuthorizeResponse> order => $"code={order.Code} 已返回订单授权={order.Data != null}",
                    _ => "无响应摘要"
                };
                trace.Write($"登录结果 HTTP={status} {summary}");
                return result;
            }
            catch (Exception exception)
            {
                trace.Failure(exception);
                throw;
            }
        }
    }

    private async Task<IResult> ProcessLoginAsync(HttpContext context, GameAccountLoginRequest request)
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
                LoginCredentialJson.Options);
        }
        catch (JsonException)
        {
            return ClientApiEnvelope.BadRequest();
        }

        if (credential == null)
        {
            return ClientApiEnvelope.BadRequest();
        }

        ClientRequestTrace.Current?.Step("订单身份授权");
        var authorization = context.RequestServices.GetRequiredService<GamePlayerOrderAuthorizationService>();
        return ClientApiEnvelope.Json(await authorization.AuthorizeAsync(context, request.PackageId, credential));
    }

    internal Task<IResult> AuthorizePlayerAsync(HttpContext context, long packageId, string channel,
        Func<GameLoginIdentityEntity, string, Task<IResult>> action)
    {
        ClientRequestTrace.Current?.Step("检查玩家 Bearer", $"PackageId={packageId}");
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
        var trace = ClientRequestTrace.Current;
        trace?.Step("校验登录参数");
        try
        {
            if (request.PackageId <= 0 || !ApplicationLoginSettings.ValidName(request.Channel) || !ApplicationLoginSettings.ValidName(request.Provider) ||
                request.Credential.ValueKind != JsonValueKind.Object || request.Credential.GetRawText().Length > 16384)
            {
                return ClientApiEnvelope.BadRequest();
            }

            var package = request.PackageId;
            var channel = request.Channel;
            trace?.Step("查询启用分包");
            var distribution = await database.Queryable<GameAppPackageEntity>()
                .FirstAsync(item => item.Id == package && item.IsEnabled == true && item.IsDeleted == false);
            if (distribution == null)
            {
                return ClientApiEnvelope.Forbidden();
            }

            var application = distribution.ApplicationId;
            trace?.Step("查询启用应用", $"ApplicationId={application} WeChatLoginSourceId={distribution.WeChatLoginSourceId}");
            var ownerSettings = await database.Queryable<ApplicationEntity>()
                .FirstAsync(item => item.Id == application && item.IsEnabled == true && item.IsDeleted == false);
            var enabled = ApplicationLoginSettings.Read(ownerSettings?.LoginProviders);
            trace?.Step("解析分包登录配置", $"应用存在={ownerSettings != null} 登录方式数={enabled.Length} 配置长度={distribution.LoginConfiguration?.Length}");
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

            // 玩家操作先验会话，再按令牌中的原始登录方式核验授权。
            var directGrant = action == null ? Allowed(request.Provider) : (bool?)null;
            var grantStatus = directGrant.HasValue ? $"直接登录授权={directGrant.Value}" : "会话来源授权=待验证";
            trace?.Step("检查渠道授权", $"配置条目数={snapshot.Entries.Count} 微信条目启用={credentials?.Enabled} 来源分包={sourceId} 独立凭据={credentials != null && credentials.SourcePackageId == null} 已注册={providers.ContainsKey(request.Provider)} {grantStatus}");
            if (ownerSettings == null || application <= 0 || !grants.Any(grant => grant.StartsWith(channel + ":", StringComparison.Ordinal)) ||
                !providers.TryGetValue(request.Provider, out var adapter) ||
                directGrant == false)
            {
                return ClientApiEnvelope.Forbidden();
            }

            trace?.Step("检查签名与应用归属");
            if (request.Provider is PasswordLoginProvider.ProviderName or BindingLoginProvider.ProviderName || context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem))
            {
                if (context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] is not VerifiedSignatureKey { IsPlayerSession: false } ||
                    await new ApplicationRuntimeResolver(database).RequireAsync(context, package) != application)
                {
                    return ClientApiEnvelope.Forbidden();
                }
            }

            trace?.Step("解析应用");
            context.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = application;
            await new ApplicationRuntimeResolver(database).RequireAsync(context, package);
            trace?.Step("解析登录凭据配置");
            var provider = Resolve(adapter);
            trace?.Step("验证登录凭据");
            var proof = await provider.VerifyAsync(application, package, request.Credential, context.RequestAborted);
            trace?.Write($"验证通过={proof != null} 已有会话={proof?.Session != null} 需保存支付会话={proof?.SavePaymentSessionAsync != null}");
            if (proof == null)
            {
                return request.Provider == BindingLoginProvider.ProviderName ? ClientApiEnvelope.Forbidden() : ClientApiEnvelope.Unauthorized();
            }

            var principal = proof.Session;
            var source = request.Provider;
            var platform = proof.PlatformId;
            if (principal != null)
            {
                trace?.Step("校验会话来源授权");
                var parts = principal.SessionKeyId!.Split('.');
                source = parts.Length == 3 ? parts[2] : string.Empty;
                if (!ApplicationLoginSettings.ValidName(source) || source == SessionLoginProvider.ProviderName || !Allowed(source) ||
                    !providers.TryGetValue(source, out var original))
                {
                    trace?.Write("会话来源授权=拒绝");
                    return ClientApiEnvelope.Unauthorized();
                }

                trace?.Step("解析会话来源平台", $"会话来源授权=通过 登录方式={source}");
                platform = Resolve(original).GetPlatformId(application, package);
            }

            // 保持历史主体摘要、D0/D1 标记和游戏服 loginScope；发行渠道只额外约束会话。
            var scope = $"{application}:{package}:{source}:{platform}";
            var prefix = scope + ":";

            string SessionBinding(string subject)
            {
                return Digest(prefix + subject + (source == channel ? string.Empty : ":" + channel));
            }

            trace?.Step("查询或建立账号绑定");
            GameLoginIdentityEntity? binding;
            if (principal != null)
            {
                var subject = principal.Provider![ProviderPrefix.Length..];
                if (!principal.SessionKeyId!.StartsWith(SessionBinding(subject) + ".", StringComparison.Ordinal))
                {
                    return ClientApiEnvelope.Unauthorized();
                }

                trace?.Step("查询会话账号绑定");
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

            trace?.Write($"绑定账号={binding?.UserId} ApplicationId={binding?.ApplicationId} PackageId={binding?.PackageId} IsEnabled={binding?.IsEnabled} IsDeleted={binding?.IsDeleted}");
            if (binding == null || binding.ApplicationId != application || binding.PackageId != package ||
                binding.IsEnabled != true || binding.IsDeleted != false || binding.UserId <= 0 ||
                source == WeChatMiniGameLoginProvider.ProviderName != !string.IsNullOrEmpty(binding.PayerDigest))
            {
                return ClientApiEnvelope.Unauthorized();
            }

            trace?.Step("检查支付归属");
            var owner = await PaymentOwnerAsync(application, binding.PayerDigest, platform);
            trace?.Write($"支付归属账号={owner}");
            if (owner != null && owner != binding.UserId)
            {
                return ClientApiEnvelope.Unauthorized();
            }

            trace?.Step("检查玩家档案与会话");
            var signed = source is PasswordLoginProvider.ProviderName or BindingLoginProvider.ProviderName;
            if (!signed || principal?.IsExpired == true)
            {
                await profiles.EnsureAsync(application, binding.UserId);
            }

            trace?.Step("查询账号状态");
            var user = await database.Queryable<GameUserEntity>().SingleAsync(row => row.Id == binding.UserId);
            trace?.Write($"账号状态={user?.Status} 会话过期={principal?.IsExpired}");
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
                trace?.Step("查询原会话密钥");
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
                    trace?.Step("确保签名账号档案");
                    await profiles.EnsureAsync(application, binding.UserId);
                }

                if (action != null)
                {
                    trace?.Step("执行已认证操作");
                    return await action(binding, scope);
                }

                trace?.Step("签发访问令牌");
                var sessionKey = SessionBinding(binding.SubjectDigest) + "." + Guid.NewGuid().ToString("N") + "." + source;
                var access = await tokens.IssueAsync(user, ProviderPrefix + binding.SubjectDigest, application, sessionKey, package);
                if (proof.SavePaymentSessionAsync != null)
                {
                    trace?.Step("保存支付会话");
                    await proof.SavePaymentSessionAsync(user.Id, access.ExpireTime, context.RequestAborted);
                }

                trace?.Step(signed ? "签发会话密钥" : "组装登录响应");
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

            trace?.Step("开启账号事务");
            return await CommitAccountAsync(database, async () =>
            {
                if (previous != null)
                {
                    ParentSnapshots.Track(previous);
                }

                return await IssueAsync();
            });
        }
        catch (BadHttpRequestException exception)
        {
            trace?.Failure(exception);
            return ClientApiEnvelope.Forbidden();
        }
        catch (Exception exception)
        {
            trace?.Write($"客户端已取消={context.RequestAborted.IsCancellationRequested}");
            trace?.Failure(exception);
            // 上游异常可能携带含密钥的完整地址，只记录类型，不传异常对象或原文。
            logger.LogError("游戏登录失败，分包 {PackageId}，阶段 {Stage}，异常类型 {ExceptionType}，请求 {TraceIdentifier}",
                request.PackageId, trace?.Stage, exception.GetType().Name, context.TraceIdentifier);
            return ClientApiEnvelope.Unavailable();
        }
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
                    ClientRequestTrace.Current?.Step("校验账号事务快照");
                    await ParentSnapshots.ConfirmPendingAsync(database);
                    committing = true;
                    ClientRequestTrace.Current?.Step("提交账号事务");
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
        ClientRequestTrace.Current?.Step("查询登录绑定");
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
        ClientRequestTrace.Current?.Step("开启绑定事务");
        await database.Ado.BeginTranAsync();
        try
        {
            ClientRequestTrace.Current?.Step("匹配已有支付账号");
            var owner = existingUserId ?? await PaymentOwnerAsync(application, payer, applicationName);
            if (owner == null)
            {
                ClientRequestTrace.Current?.Step("注册游戏账号");
                var account = await GameAccountController.RegisterIdentityAsync(users, new GameAccountGuestRegisterRequest
                {
                    UserName = Guid.NewGuid().ToString("N"), Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), PackageId = package
                }, passwords);
                owner = account.Id;
            }

            ClientRequestTrace.Current?.Step("写入登录绑定", $"UserId={owner}");
            var identity = new GameLoginIdentityEntity
            {
                ApplicationId = application, PackageId = package, SubjectDigest = digest, UserId = owner.Value,
                PayerDigest = payer, IsEnabled = true, IsDeleted = false
            };
            if (await database.Insertable(identity).ExecuteCommandAsync() != 1)
            {
                throw new InvalidOperationException();
            }

            ClientRequestTrace.Current?.Step("提交绑定事务");
            await database.Ado.CommitTranAsync();
            return identity;
        }
        catch (Exception failure)
        {
            ClientRequestTrace.Current?.Failure(failure);
            ClientRequestTrace.Current?.Step("回滚绑定事务");
            await database.Ado.RollbackTranAsync();
            if (!GamePlayerOrderStorage.IsUniqueViolation(failure))
            {
                throw;
            }

            return await FindAsync(digest);
        }
    }
}