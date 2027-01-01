using Microsoft.Extensions.Logging;
using GameFrameX.Core.Service.GameLoginConfiguration;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Json;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.Abstract;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class GameSessionLoginTests
{
    private sealed class FixtureLoginProvider : GameLoginProvider<FixtureLoginProvider.Parameters>
    {
        public override string Name => "fixture";

        public sealed class Parameters
        {
            public string Code { get; init; } = string.Empty;
            public int Region { get; init; }
        }

        protected override bool Validate(Parameters parameters)
        {
            return ValidText(parameters.Code) && parameters.Region == 7;
        }

        public int Attempts { get; private set; }

        protected override Task<GameLoginProof?> VerifyCredentialAsync(long applicationId, long packageId, Parameters credential, CancellationToken cancellation)
        {
            Attempts++;
            return Task.FromResult<GameLoginProof?>(credential.Code == "accepted"
                ? new GameLoginProof { Subject = new string('a', 48) }
                : null);
        }
    }

    private sealed class PaymentSessions : IWeChatMiniGameSessionStore
    {
        private readonly Dictionary<StoredSession, WeChatMiniGameSession> sessions = new();
        public bool WrongPayer { get; set; }

        public Task SaveAsync(long applicationId, long packageId, string appId, long userId, string openId, string sessionKey,
            string unionId, long expiresAt, CancellationToken cancellationToken)
        {
            sessions[new StoredSession(applicationId, packageId, appId, userId)] = new WeChatMiniGameSession { OpenId = openId, SessionKey = sessionKey };
            return Task.CompletedTask;
        }

        public Task<WeChatMiniGameSession?> FindLatestAsync(long applicationId, long packageId, string appId, long userId,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(WrongPayer
                ? new WeChatMiniGameSession { OpenId = "different", SessionKey = "fixture" }
                : sessions.GetValueOrDefault(new StoredSession(applicationId, packageId, appId, userId)));
        }
    }

    /// <summary>会话存储的定位键：应用、分包、小程序与玩家；记录类型保证按值相等。</summary>
    private sealed record StoredSession(long ApplicationId, long PackageId, string MiniProgram, long UserId);

    private sealed class LoginLogger : ILogger<GameSessionLogin>
    {
        public List<string> Errors { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Assert.Null(exception);
                Errors.Add(formatter(state, exception));
            }
        }
    }

    private sealed class Provider : IWeChatMiniGameIdentityClient
    {
        private readonly HashSet<string> consumed = new();

        public Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
        {
            if (code == "invalid")
            {
                var handler = new ClientApiRecordingHttpHandler();
                handler.SetJson("/sns/jscode2session", "{\"errcode\":40029,\"errmsg\":\"invalid private-code\"}");
                var client = new WeChatMiniGameHttpIdentityClient(new ClientApiTestHttpClientFactory(handler), "https://identity.invalid");
                return client.CodeToSessionAsync(options, code, cancellationToken);
            }

            if (code == "private-code")
            {
                throw new HttpRequestException($"secret={options.AppSecret}&js_code={code}");
            }

            if (code == "independent")
            {
                Assert.Equal("standalone", options.AppId);
                Assert.Equal("independent-secret", options.AppSecret);
            }
            return Task.FromResult(new WeChatMiniGameIdentityResult
            {
                Success = consumed.Add(code),
                OpenId = code == "new" ? "new-player" : "existing-player", SessionKey = "private-session"
            });
        }
    }

    private sealed class Keys : IGameLoginTicketKeyResolver
    {
        public GameLoginTicketSigningKey SigningKey { get; }

        public Keys(RSA rsa)
        {
            SigningKey = GameLoginTicketSigningKey.CreateRsa("fixture", rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
        }

        public Task<GameLoginTicketSigningKey> ResolveSigningKeyAsync()
        {
            return Task.FromResult(SigningKey);
        }

        public Task<IReadOnlyCollection<GameLoginTicketPublicKey>> GetPublicKeysAsync()
        {
            throw new NotSupportedException();
        }
    }

    // 联调模式转发到本地游戏服。第一次返回后模拟超时，确保 Admin 没有收到 PlayerId 也能安全重试。
    private sealed class RegistrationTransport : HttpMessageHandler
    {
        public readonly ConcurrentBag<string> Observed = new();
        private int loseResponse = 1;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var ticket = (await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("Ticket").GetString();
            var token = new JsonWebToken(ticket);
            var account = token.GetClaim("userId").Value;
            Assert.Equal("game_player_register", token.GetClaim("tokenUse").Value);
            Assert.DoesNotContain(token.Claims, claim => claim.Type == "playerId");
            HttpResponseMessage result;
            if (request.RequestUri!.IsLoopback)
            {
                using (var client = new HttpClient())
                {
                    result = await client.PostAsJsonAsync(request.RequestUri, new Dictionary<string, string> { ["Ticket"] = ticket! }, cancellationToken);
                }
            }
            else
            {
                Assert.Equal("http://game.example.test:28080/game/api/game_player_register", request.RequestUri.AbsoluteUri);
                result = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        AccountId = account, AreaId = "901",
                        PlayerId = account == "891" ? "501" : token.GetClaim("loginScope").Value.Contains("device") ? "502" : "503",
                        RequestId = token.Id
                    }))
                };
            }

            var response = JsonSerializer.Deserialize<JsonElement>(await result.Content.ReadAsStringAsync(cancellationToken));
            Observed.Add(response.GetProperty("PlayerId").GetString()!);
            if (Interlocked.Exchange(ref loseResponse, 0) == 1)
            {
                result.Dispose();
                throw new TaskCanceledException();
            }

            return result;
        }
    }

    [Fact]
    public async Task VerifiedLoginAndResume()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var signing = RSA.Create(2048))
        {
            database.InitBusinessTables(typeof(GameUserEntity), typeof(GameLoginIdentityEntity), typeof(SessionKeyEntity), typeof(GameAppPlayerProfileEntity),
                typeof(GamePenaltyEntity), typeof(GameWeChatMiniGameBindingEntity), typeof(GamePlayerEntity));
            var fixture = Environment.GetEnvironmentVariable("GAME_SESSION_TEST_OUTPUT");
            var application = database.SeedApplication(12001, "game").Id;
            database.SeedAreaClassify(801, application);
            database.SeedArea(901, 801);
            if (!string.IsNullOrEmpty(fixture))
            {
                var address = File.ReadAllText(fixture + ".ready");
                Assert.True(new Uri(address).IsLoopback);
                await database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == address)
                    .Where(row => row.Id == 901).ExecuteCommandAsync();
                File.WriteAllText(fixture + ".public", signing.ExportSubjectPublicKeyInfoPem());
            }
            else
            {
                await database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == "http://game.example.test:28080")
                    .Where(row => row.Id == 901).ExecuteCommandAsync();
            }

            database.SeedPackage(701, "game-session", application);
            database.SeedPackage(702, "other-session", database.SeedApplication(12002, "other").Id);

            database.InitBusinessTables(typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderFulfillmentEntity),
                typeof(GamePlayerOrderPolicyEntity), typeof(GamePlayerOrderCatalogEntity));
            GamePlayerOrderTestContext.SeedPaymentVersions(database, application, 701);
            await GamePlayerOrderTestContext.PublishCatalogAsync(database, GamePlayerOrderTestContext.CatalogVersion, applicationId: application);
            database.MainDb.Insertable(new GamePlayerOrderPolicyEntity
            {
                ApplicationId = application, AreaId = 0, IsContractEnabled = true,
                Environment = GamePlayerOrderEnvironment.Release, CatalogVersion = GamePlayerOrderTestContext.CatalogVersion,
                AllowedChannels = "wechatminigame", OrderPayableSeconds = 1800
            }).ExecuteCommand();
            var builder = WebApplication.CreateBuilder();
            var paymentSessions = new PaymentSessions();
            builder.Services.AddSingleton<IWeChatMiniGameSessionStore>(paymentSessions);
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.Configure<GamePlayerOrderOptions>(options => options.CursorSigningKeys.Add(GamePlayerOrderTestContext.CursorKey));
            builder.Services.AddScoped<IGamePlayerOrderChannelBinding, GamePlayerOrderChannelBinding>();
            builder.Services.AddScoped<IPurchasePaymentPayloadProvider, WeChatMiniGamePaymentPayloadProvider>();
            builder.WebHost.UseTestServer();
            LoginSettingsFixture.Configure(database.MainDb, application, 701, "device:device,device:session,wechatminigame:wechatminigame,wechatminigame:session", 901);
            LoginSettingsFixture.Configure(database.MainDb, 12002, 702, "device:device,device:session");
            builder.Services.AddSingleton(new ApplicationPlayerProfileService(database.MainDb));
            builder.Services.AddSingleton(new GameUserPasswordService());
            builder.Services.AddSingleton<IGameLoginTicketKeyResolver>(new Keys(signing));
            var testKey = Guid.NewGuid().ToString("N");
            builder.Services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy(testKey, 60)));
            var loginLogger = new LoginLogger();
            builder.Services.AddSingleton<ILogger<GameSessionLogin>>(loginLogger);
            builder.Services.AddSingleton<IWeChatMiniGameIdentityClient>(new Provider());
            builder.Services.AddSingleton<IWeChatMiniGameOptionsProvider>(new WeChatMiniGameDeliveryTests.StubOptionsProvider(
                new WeChatMiniGameOptions
                {
                    ApplicationId = application, PackageId = 701, AppId = "fixture-app", AppSecret = "fixture-only",
                    Enabled = true, Environment = "release", EffectivePackageId = 701, VersionId = 802,
                    AppKey = "fixture", ZoneId = "1", OfferId = "100", Platform = "android"
                }));
            var transport = new RegistrationTransport();
            builder.Services.AddHttpClient(nameof(GamePlayerSessionService)).ConfigurePrimaryHttpMessageHandler(() => transport);
            builder.Services.AddMainDatabase(database.MainDb);
            builder.Services.AddScoped<GamePlayerSessionService>();
            var additional = new FixtureLoginProvider();
            builder.Services.AddGameLoginProviders();
            builder.Services.AddSingleton<IGameLoginProvider>(additional);
            builder.Services.AddHostControllers().AddApplicationPart(typeof(GameSessionLogin).Assembly);
            builder.Services.AddScoped<GameSessionLogin>();
            builder.Services.AddScoped<GamePlayerOrderAuthorizationService>();
            builder.Services.AddScoped(_ => new ClientApiSessionKeyIssuer(database.Repository<SessionKeyEntity>()));
            await using (var host = builder.Build())
            {
                // 仅在此隔离宿主模拟已验签的应用上下文，完整请求签名由 DeviceLoginHttpTests 覆盖。
                VerifiedSignatureKey? verified = null;
                host.Use(async (context, next) =>
                {
                    if (verified != null)
                    {
                        context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] = verified;
                    }

                    await next();
                });
                host.MapControllers();
                await host.StartAsync();
                using (var scope = host.Services.CreateScope())
                {
                    var registered = scope.ServiceProvider.GetServices<IGameLoginProvider>()
                        .Where(provider => provider != additional).Select(provider => provider.Name);
                    Assert.Equal(LoginProviderCatalog.Providers.Select(provider => provider.Name).Order(), registered.Order());
                }
                using (var client = host.GetTestClient())
                {
                    async Task<GameAccountLoginResponse?> Login(string? code = null, string? access = null,
                        string channel = "wechatminigame", string? device = null, long package = 701, bool rejected = false)
                    {
                        using (var response = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                               {
                                   PackageId = package.ToString(), Channel = channel,
                                   Provider = access != null ? "session" : device != null ? "device" : "wechatminigame",
                                   Credential = access != null ? (object)new { AccessToken = access } : device != null ? (object)new { DeviceSecret = device } : new { Code = code }
                               }, new JsonSerializerOptions()))
                        {
                            Assert.Equal(rejected ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, response.StatusCode);
                            if (rejected)
                            {
                                return null;
                            }

                            var body = await response.Content.ReadAsStringAsync();
                            Assert.DoesNotContain("private-session", body);
                            Assert.DoesNotContain("existing-player", body);
                            using (var document = JsonDocument.Parse(body))
                            {
                                AssertEnvelope(document.RootElement);
                                return document.RootElement.GetProperty("data").Deserialize<GameAccountLoginResponse>();
                            }
                        }
                    }

                    // 会话接口统一写出 Foundation 信封：七个字段齐全，code 为整数，time 为数值。
                    static void AssertEnvelope(JsonElement root, int code = 0)
                    {
                        Assert.Equal(new[] { "code", "data", "extras", "message", "time", "trackId", "type" },
                            root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
                        Assert.Equal(code, root.GetProperty("code").GetInt32());
                        Assert.Equal(JsonValueKind.Number, root.GetProperty("time").ValueKind);
                    }

                    async Task<GameAccountLoginResponse?> Submit(string provider, string credential, string channel,
                        HttpStatusCode expected = HttpStatusCode.OK, long package = 701)
                    {
                        using (var response = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                               {
                                   PackageId = package.ToString(), Provider = provider, Channel = channel,
                                   Credential = provider switch
                                   {
                                       "device" => (object)new { DeviceSecret = credential },
                                       "session" => new { AccessToken = credential },
                                       "password" => new { Identifier = credential, Password = "test-password" },
                                       _ => new { Code = credential, Region = 7 }
                                   }
                               }, new JsonSerializerOptions()))
                        {
                            Assert.Equal(expected, response.StatusCode);
                            if (!response.IsSuccessStatusCode)
                            {
                                return null;
                            }

                            using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                            {
                                AssertEnvelope(document.RootElement);
                                var result = document.RootElement.GetProperty("data").Deserialize<GameAccountLoginResponse>();
                                Assert.True(result!.ExpireTime > DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                                return result;
                            }
                        }
                    }

                    using (var mixed = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                           {
                               PackageId = "701", Channel = "device", Provider = "device",
                               Credential = new string('a', 48), Code = "unexpected"
                           }))
                    {
                        Assert.Equal(HttpStatusCode.BadRequest, mixed.StatusCode);
                    }

                    foreach (var malformed in new object[]
                             {
                                 new { }, "legacy", new { DeviceSecret = 1 }, new { Code = "wrong" },
                                 new { DeviceSecret = new string('a', 48), Unknown = true }
                             })
                    {
                        using (var invalid = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                               {
                                   PackageId = "701", Channel = "device", Provider = "device", Credential = malformed
                               }, new JsonSerializerOptions()))
                        {
                            Assert.True(invalid.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized);
                        }
                    }

                    await Submit("device", " ", "device", HttpStatusCode.Unauthorized);
                    await Submit("device", "invalid", "device", HttpStatusCode.Unauthorized);
                    await Submit("unknown", "x", "device", HttpStatusCode.Forbidden);
                    await Submit("device", new string('a', 48), "wechatminigame", HttpStatusCode.Forbidden);
                    await Submit("fixture", "accepted", "device", HttpStatusCode.Forbidden);
                    await Submit("fixture", "accepted", "missing", HttpStatusCode.Forbidden);
                    Assert.Equal(0, additional.Attempts);
                    using (var failure = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                           {
                               PackageId = 701, Channel = "wechatminigame", Provider = "wechatminigame",
                               Credential = new { Code = "private-code" }
                           }, new JsonSerializerOptions()))
                    {
                        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
                        var body = await failure.Content.ReadAsStringAsync();
                        using (var document = JsonDocument.Parse(body))
                        {
                            Assert.Equal(10000001, document.RootElement.GetProperty("code").GetInt32());
                        }

                        var diagnostic = Assert.Single(loginLogger.Errors);
                        Assert.Contains("701", diagnostic);
                        Assert.Contains("微信登录换取会话", diagnostic);
                        Assert.Contains(nameof(HttpRequestException), diagnostic);
                        Assert.DoesNotContain("private-code", diagnostic + body);
                        Assert.DoesNotContain("fixture-only", diagnostic + body);
                    }

                    await Login("invalid", rejected: true);
                    Assert.Equal(0, database.MainDb.Queryable<GameUserEntity>().Count());
                    // 同应用另一分包复用 701 的微信身份，撤销共享后不得继续登录或续登。
                    database.SeedPackage(703, "shared-login", application);
                    await database.MainDb.Updateable<GameFrameX.Entity.Business.Game.App.GameAppPackageEntity>()
                        .SetColumns(item => new GameFrameX.Entity.Business.Game.App.GameAppPackageEntity
                        {
                            WeChatLoginSourceId = 701, LoginGrants = "wechatminigame:wechatminigame,wechatminigame:session"
                        }).Where(item => item.Id == 703).ExecuteCommandAsync();
                    await Submit("wechatminigame", "denied", "wechatminigame", HttpStatusCode.Forbidden, 703);
                    var existing = database.SeedUser(891, "verified");
                    var payer = WeChatMiniGameSignature.PayerDigest("fixture-app", "existing-player");
                    await database.MainDb.Insertable(new GameWeChatMiniGameBindingEntity
                    {
                        UserId = existing.Id, ApplicationId = application, PayerDigest = payer,
                        WeChatApplicationId = "fixture-app", VerificationSource = "fixture", IsEnabled = true, IsDeleted = false
                    }).ExecuteCommandAsync();
                    // 同一登录入口仅允许已验签的机器请求换取支付专用票据。
                    var authorization = new
                    {
                        PackageId = 701, Channel = "wechatminigame", Provider = "wechatminigame",
                        Purpose = "player-order", Credential = new { Code = "payment-authorization" }
                    };
                    using (var denied = await client.PostAsJsonAsync("/api/GameAccount/Login", authorization, JsonSerializerOptions.Default))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                    }

                    var machine = new Microsoft.AspNetCore.Http.DefaultHttpContext();
                    ClientIdentityTestContext.ApplyCredential(database, machine, application);
                    verified = (VerifiedSignatureKey)machine.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem]!;
                    var originalKey = Environment.GetEnvironmentVariable(Service.Business.SecretCrypto.KeyEnvironmentVariable);
                    try
                    {
                        Environment.SetEnvironmentVariable(Service.Business.SecretCrypto.KeyEnvironmentVariable, Guid.NewGuid().ToString("N"));
                        using (var authorized = await client.PostAsJsonAsync("/api/GameAccount/Login", authorization, JsonSerializerOptions.Default))
                        {
                            Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
                            var result = await authorized.Content.ReadFromJsonAsync<JsonElement>();
                            Assert.Equal(0, result.GetProperty("code").GetInt32());
                            Assert.Equal(existing.Id.ToString(), result.GetProperty("data").GetProperty("UserId").GetString());
                            Assert.StartsWith("u2-session-", result.GetProperty("data").GetProperty("SessionKeyId").GetString());
                        }
                    }
                    finally
                    {
                        verified = null;
                        Environment.SetEnvironmentVariable(Service.Business.SecretCrypto.KeyEnvironmentVariable, originalKey);
                    }

                    var old = (await Login("first"))!;
                    Assert.Equal(existing.Id.ToString(), old.AccountId);
                    await Login("first", rejected: true);
                    var repeat = (await Login("second"))!;
                    var resume = (await Login(access: old.AccessToken))!;
                    var fresh = (await Login("new"))!;
                    Assert.Equal(old.AccountId, repeat.AccountId);
                    Assert.Equal(old.AccountId, resume.AccountId);
                    Assert.NotEqual(old.AccessToken, resume.AccessToken);
                    Assert.NotEqual(old.AccountId, fresh.AccountId);
                    await Login(access: "invalid", rejected: true);
                    await Login(access: old.AccessToken, channel: "device", rejected: true);
                    await Login(access: old.AccessToken, channel: "device", package: 702, rejected: true);
                    var device = (await Login(channel: "device", device: new string('a', 48)))!;
                    Assert.Equal(device.AccountId, (await Login(channel: "device", access: device.AccessToken))!.AccountId);

                    string ExpiredToken(string key)
                    {
                        var original = new JsonWebToken(device.AccessToken);
                        var payload = original.Claims.Where(claim => claim.Type is not ("exp" or "nbf" or "iat"))
                            .ToDictionary(claim => claim.Type, claim => (object)claim.Value);
                        return new JsonWebTokenHandler().CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
                        {
                            Claims = payload, NotBefore = DateTime.UtcNow.AddMinutes(-10),
                            IssuedAt = DateTime.UtcNow.AddMinutes(-10), Expires = DateTime.UtcNow.AddMinutes(-2),
                            SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(SHA256.HashData(global::System.Text.Encoding.UTF8.GetBytes(key))),
                                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256)
                        });
                    }

                    async Task CheckExpired(string token, string channel, bool expired, HttpStatusCode expected = HttpStatusCode.Unauthorized)
                    {
                        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/GamePlayer/List"))
                        {
                            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                            request.Content = JsonContent.Create(new { PackageId = "701", Channel = channel });
                            using (var response = await client.SendAsync(request))
                            {
                                Assert.Equal(expected, response.StatusCode);
                                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                                Assert.Equal(expired, body.RootElement.GetProperty("code").GetInt32() == (int)AuthErrorCode.TokenExpired);
                            }
                        }
                    }

                    var deviceAccount = long.Parse(device.AccountId);
                    await database.MainDb.Updateable<GameUserEntity>().SetColumns(row => row.Status == Entity.Enum.GameUserStatus.Banned)
                        .Where(row => row.Id == deviceAccount).ExecuteCommandAsync();
                    await CheckExpired(ExpiredToken(testKey), "device", false, HttpStatusCode.Forbidden);
                    await database.MainDb.Updateable<GameUserEntity>().SetColumns(row => row.Status == Entity.Enum.GameUserStatus.Active)
                        .Where(row => row.Id == deviceAccount).ExecuteCommandAsync();
                    await CheckExpired(ExpiredToken(testKey), "device", true);
                    await CheckExpired(ExpiredToken(testKey), "wechatminigame", false);
                    await CheckExpired(ExpiredToken(Guid.NewGuid().ToString("N")), "device", false);
                    Assert.Equal(3, database.MainDb.Queryable<GameUserEntity>().Count());

                    async Task<JsonElement> Player(GameAccountLoginResponse identity, string operation, string? player = null,
                        HttpStatusCode expected = HttpStatusCode.OK, string? distribution = null)
                    {
                        using (var message = new HttpRequestMessage(HttpMethod.Post, "/api/GamePlayer/" + operation))
                        {
                            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", identity.AccessToken);
                            message.Content = JsonContent.Create(new { PackageId = "701", Channel = distribution ?? (identity == device ? "device" : "wechatminigame"), PlayerId = player });
                            using (var response = await client.SendAsync(message))
                            {
                                Assert.Equal(expected, response.StatusCode);
                                if (!response.IsSuccessStatusCode)
                                {
                                    return default;
                                }

                                var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                                AssertEnvelope(body);
                                Assert.Equal(identity.AccountId, body.GetProperty("data").GetProperty("AccountId").GetString());
                                return body.GetProperty("data");
                            }
                        }
                    }

                    Assert.Equal(0, database.MainDb.Queryable<GamePlayerEntity>().Count());
                    Assert.Empty((await Player(fresh, "List")).GetProperty("PlayerIds").EnumerateArray());
                    await Player(fresh, "Register", expected: HttpStatusCode.ServiceUnavailable);
                    Assert.Single(transport.Observed);
                    Assert.Equal(0, database.MainDb.Queryable<GamePlayerEntity>().Count());
                    // 游戏服已完成，模拟主库登记时约束失败。重试仍须复用第一个 PlayerId。
                    var table = database.MainDb.EntityMaintenance.GetTableName<GamePlayerEntity>();
                    database.MainDb.Ado.ExecuteCommand($@"
                        CREATE FUNCTION reject_player() RETURNS trigger LANGUAGE plpgsql AS $$
                        BEGIN
                            RAISE unique_violation USING MESSAGE = 'fixture';
                        END;
                        $$;
                        CREATE TRIGGER reject_player BEFORE INSERT ON {table}
                            FOR EACH ROW EXECUTE FUNCTION reject_player();");
                    try
                    {
                        await Player(fresh, "Register", expected: HttpStatusCode.Conflict);
                        Assert.Equal(0, database.MainDb.Queryable<GamePlayerEntity>().Count());
                    }
                    finally
                    {
                        database.MainDb.Ado.ExecuteCommand($"DROP TRIGGER reject_player ON {table}; DROP FUNCTION reject_player();");
                    }

                    var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Player(fresh, "Register")));
                    var playerId = results[0].GetProperty("PlayerId").GetString()!;
                    Assert.NotEqual(fresh.AccountId, playerId);
                    Assert.All(results, result => Assert.Equal(playerId, result.GetProperty("PlayerId").GetString()));
                    Assert.All(transport.Observed, value => Assert.Equal(playerId, value));
                    Assert.Equal(1, database.MainDb.Queryable<GamePlayerEntity>().Count());
                    var calls = transport.Observed.Count;
                    await Player(fresh, "Register");
                    Assert.Equal(calls, transport.Observed.Count);
                    await Player(old, "Login", playerId, HttpStatusCode.Forbidden);
                    var freshTicket = (await Player(fresh, "Login", playerId)).GetProperty("Token").GetString();
                    var original = (await Player(old, "Register")).GetProperty("PlayerId").GetString();
                    Assert.Equal("501", original);
                    Assert.Equal("502", (await Player(device, "Register")).GetProperty("PlayerId").GetString());
                    var deviceTicket = (await Player(device, "Login", "502")).GetProperty("Token").GetString();
                    var oldTicket = (await Player(old, "Login", original)).GetProperty("Token").GetString();
                    var repeatTicket = (await Player(repeat, "Login", original)).GetProperty("Token").GetString();
                    var resumeTicket = (await Player(resume, "Login", original)).GetProperty("Token").GetString();

                    async Task<JsonElement> Order(string operation, GameAccountLoginResponse? account,
                        string? orderId = null, HttpStatusCode expected = HttpStatusCode.OK, string player = "501",
                        long app = 12001, string? ownerId = null, long price = 600, string area = "901", long package = 701, string environment = "release")
                    {
                        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/GamePlayerOrder/" + operation + "WithSession"))
                        {
                            if (account != null)
                            {
                                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
                            }

                            request.Content = JsonContent.Create(new
                            {
                                PackageId = package, Channel = account == device ? "device" : "wechatminigame",
                                PlayerId = player, AreaId = area, OrderId = orderId,
                                ExpectedEnvironment = operation == "Create" ? environment : null,
                                Order = operation != "Create"
                                    ? null
                                    : new
                                    {
                                        AppId = app, PackageId = package, AccountId = ownerId ?? old.AccountId, PlayerId = player,
                                        AreaId = area, ProductId = "100001", Price = price, Channel = "wechatminigame"
                                    }
                            }, options: new JsonSerializerOptions());
                            using (var response = await client.SendAsync(request))
                            {
                                Assert.Equal(expected, response.StatusCode);
                                if (!response.IsSuccessStatusCode)
                                {
                                    return default;
                                }

                                var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                                AssertEnvelope(body, body.GetProperty("code").GetInt32());
                                return body;
                            }
                        }
                    }

                    await Order("Create", null, expected: HttpStatusCode.Unauthorized);
                    await Order("Create", device, expected: HttpStatusCode.Forbidden, player: "502");
                    await Order("Create", fresh, expected: HttpStatusCode.Forbidden);
                    await Order("Create", old, expected: HttpStatusCode.Forbidden, app: 12002);
                    await Order("Create", old, expected: HttpStatusCode.Forbidden, area: "902");
                    await Order("Create", old, expected: HttpStatusCode.Forbidden, package: 702);
                    await Order("Create", old, expected: HttpStatusCode.Forbidden, ownerId: fresh.AccountId);
                    await Order("Create", old, expected: HttpStatusCode.Forbidden, environment: "sandbox");
                    paymentSessions.WrongPayer = true;
                    await Order("Create", old, expected: HttpStatusCode.Forbidden);
                    paymentSessions.WrongPayer = false;
                    Assert.NotEqual(0, (await Order("Create", old, price: 1)).GetProperty("code").GetInt32());
                    Assert.Equal(0, database.MainDb.Queryable<GamePlayerOrderEntity>().Count());
                    var created = await Order("Create", old);
                    Assert.Equal(0, created.GetProperty("code").GetInt32());
                    var snapshot = created.GetProperty("data");
                    var number = snapshot.GetProperty("OrderId").GetString();
                    Assert.Equal(number, snapshot.GetProperty("PayPayload").GetProperty("outTradeNo").GetString());
                    Assert.Equal(600, snapshot.GetProperty("AmountMinor").GetInt64());
                    Assert.NotEqual(0, (await Order("Create", old)).GetProperty("code").GetInt32());
                    Assert.Equal(1, database.MainDb.Queryable<GamePlayerOrderEntity>().Count());
                    var queried = (await Order("QueryOrder", resume, number)).GetProperty("data");
                    Assert.Equal(number, queried.GetProperty("OrderId").GetString());
                    Assert.Equal(JsonValueKind.Null, queried.GetProperty("PayPayload").ValueKind);
                    await Order("QueryOrder", fresh, number, HttpStatusCode.NotFound, playerId);
                    Assert.Empty((await Order("ListPendingOrders", fresh, player: playerId)).GetProperty("data").GetProperty("Items").EnumerateArray());
                    Assert.Single((await Order("ListPendingOrders", repeat)).GetProperty("data").GetProperty("Items").EnumerateArray());
                    database.SeedPlayer(750, existing.Id, 901);
                    calls = transport.Observed.Count;
                    Assert.Equal(new[] { "501", "750" }, (await Player(old, "List")).GetProperty("PlayerIds").Deserialize<string[]>());
                    Assert.Equal("501", (await Player(old, "Register")).GetProperty("PlayerId").GetString());
                    Assert.Equal(calls, transport.Observed.Count);
                    await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsEnabled == false)
                        .Where(row => row.UserId == existing.Id).ExecuteCommandAsync();
                    await Player(old, "List", expected: HttpStatusCode.Conflict);
                    await Player(old, "Register", expected: HttpStatusCode.Conflict);
                    Assert.Equal(calls, transport.Observed.Count);
                    await database.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                        .SetColumns(item => item.WeChatLoginSources == "701").Where(item => item.Id == application).ExecuteCommandAsync();
                    var shared = (await Login("shared", package: 703))!;
                    Assert.Equal(shared.AccountId, (await Login(access: shared.AccessToken, package: 703))!.AccountId);
                    await database.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                        .SetColumns(item => item.WeChatLoginSources == "").Where(item => item.Id == application).ExecuteCommandAsync();
                    await Login(access: shared.AccessToken, package: 703, rejected: true);
                    // 703 没有支付配置。独立凭据必须覆盖已撤销的共享引用，停用后旧会话不能续登。
                    var originalEncryptionKey = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);
                    try
                    {
                        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, Guid.NewGuid().ToString("N"));
                        var entry = new LoginConfigurationEntry { Enabled = true };
                        entry.Fields[LoginProviderCatalog.ApplicationIdentifier] = "standalone";
                        entry.Fields[LoginProviderCatalog.ApplicationSecret] = SecretCrypto.Encrypt("independent-secret")!;
                        var configuration = new LoginConfigurationSnapshot();
                        configuration.Entries["wechatminigame:wechatminigame"] = entry;
                        async Task StoreConfigurationAsync()
                        {
                            var value = JsonHelper.Serialize(configuration, JsonSerializerOptions.Default);
                            Assert.DoesNotContain("independent-secret", value);
                            await database.MainDb.Updateable<GameAppPackageEntity>()
                                .SetColumns(item => item.LoginConfiguration == value)
                                .Where(item => item.Id == 703).ExecuteCommandAsync();
                        }

                        await StoreConfigurationAsync();
                        var independentLogin = (await Login("independent", package: 703))!;
                        Assert.Equal(independentLogin.AccountId, (await Login(access: independentLogin.AccessToken, package: 703))!.AccountId);
                        entry.Enabled = false;
                        await StoreConfigurationAsync();
                        await Submit("wechatminigame", "disabled", "wechatminigame", HttpStatusCode.Forbidden, 703);
                        await Login(access: independentLogin.AccessToken, package: 703, rejected: true);
                    }
                    finally
                    {
                        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, originalEncryptionKey);
                    }
                    var owner = long.Parse(fresh.AccountId);
                    await database.MainDb.Updateable<GameWeChatMiniGameBindingEntity>()
                        .SetColumns(row => row.UserId == owner).Where(row => row.PayerDigest == payer).ExecuteCommandAsync();
                    await Login(access: old.AccessToken, rejected: true);
                    await Login("conflict", rejected: true);
                    // 同一发行渠道可接多种登录方式。禁用原方式后续登和角色访问均拒绝。
                    const string grants = "store:device,store:session,store:fixture,store:password,other:session,other:device,other:fixture";
                    LoginSettingsFixture.Configure(database.MainDb, application, 701, grants, 901);
                    await Submit("password", "registered-player", "store", HttpStatusCode.Forbidden);
                    var signedContext = new Microsoft.AspNetCore.Http.DefaultHttpContext();
                    ClientIdentityTestContext.ApplyCredential(database, signedContext, application);
                    verified = (VerifiedSignatureKey)signedContext.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem]!;
                    var passwordHash = new GameUserPasswordService().Hash("test-password");
                    await database.MainDb.Updateable<GameUserEntity>().SetColumns(row => new GameUserEntity
                        { UserName = "registered-player", Password = passwordHash }).Where(row => row.Id == deviceAccount).ExecuteCommandAsync();
                    var passwordAccount = (await Submit("password", "registered-player", "store"))!;
                    verified = null;
                    Assert.Equal(device.AccountId, passwordAccount.AccountId);
                    var restored = (await Submit("session", passwordAccount.AccessToken, "store"))!;
                    Assert.Equal("502", (await Player(restored, "Register", distribution: "store")).GetProperty("PlayerId").GetString());
                    var passwordTicket = (await Player(restored, "Login", "502", distribution: "store")).GetProperty("Token").GetString();
                    await Submit("fixture", "bad", "store", HttpStatusCode.Unauthorized);
                    var independent = (await Submit("fixture", "accepted", "store"))!;
                    var second = (await Submit("session", independent.AccessToken, "store"))!;
                    Assert.Equal(independent.AccountId, second.AccountId);
                    Assert.NotEqual(independent.AccountId, device.AccountId);
                    await Player(second, "List", distribution: "store");
                    var sameDevice = (await Submit("device", new string('a', 48), "store"))!;
                    Assert.Equal(device.AccountId, sameDevice.AccountId);
                    await Submit("session", second.AccessToken, "other", HttpStatusCode.Unauthorized);
                    await Submit("session", device.AccessToken, "store", HttpStatusCode.Unauthorized);
                    LoginSettingsFixture.Configure(database.MainDb, application, 701, grants.Replace("store:fixture,", ""), 901);
                    await Submit("fixture", "accepted", "store", HttpStatusCode.Forbidden);
                    await Submit("session", second.AccessToken, "store", HttpStatusCode.Unauthorized);
                    await Player(second, "List", expected: HttpStatusCode.Unauthorized, distribution: "store");
                    Assert.Equal(2, additional.Attempts);
                    await database.MainDb.Updateable<GameFrameX.Entity.Business.ApplicationEntity>()
                        .SetColumns(item => item.LoginProviders == "session").Where(item => item.Id == application).ExecuteCommandAsync();
                    await Submit("device", new string('b', 64), "store", HttpStatusCode.Forbidden);
                    LoginSettingsFixture.Configure(database.MainDb, application, 701, "store:device", 901);
                    await Submit("session", sameDevice.AccessToken, "store", HttpStatusCode.Forbidden);
                    if (!string.IsNullOrEmpty(fixture))
                    {
                        using (var output = File.Open(fixture, FileMode.CreateNew))
                        {
                            JsonSerializer.Serialize(output, new
                            {
                                ApplicationId = application, PublicKey = signing.ExportSubjectPublicKeyInfoPem(),
                                Old = oldTicket, Repeat = repeatTicket, Resume = resumeTicket, Fresh = freshTicket, Device = deviceTicket, Password = passwordTicket
                            });
                        }
                    }
                }
            }
        }
    }
}