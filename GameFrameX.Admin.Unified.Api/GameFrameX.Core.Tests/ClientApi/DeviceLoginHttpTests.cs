using GameFrameX.Client.Api.GameUser.Dto;
using GameFrameX.Client.Api.GameUserEmail.Dto;
using GameFrameX.Core.Bootstrap;
using System.Net;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>通过真实 HMAC、MVC 过滤器及 SQLite 验证公开标识不能替代本人会话。</summary>
public sealed class DeviceLoginHttpTests
{
    private static long _nonce;

    private sealed class EnforceSignatures : IGameAppRiskEnforcementModeResolver
    {
        public GameFrameX.Entity.Enum.RiskEnforcementModeEnum Resolve()
        {
            return GameFrameX.Entity.Enum.RiskEnforcementModeEnum.FailClosed;
        }
    }

    public static IEnumerable<object[]> RejectedLogins()
    {
        foreach (var endpoint in new[] { new[] { "DeviceLogin", "deviceId" }, new[] { "WeChatLogin", "weChatId" },
                     new[] { "QQLogin", "qqId" }, new[] { "FacebookLogin", "facebookId" }, new[] { "GoogleLogin", "googleId" }, new[] { "AppleLogin", "appleId" } })
        {
            foreach (var value in new[] { "known", "unknown", "", " " })
                { foreach (var session in new[] { false, true })
                    { if (value != "known" || !session) { yield return new object[] { endpoint[0], endpoint[1], value, session }; } } }
        }
    }

    [Theory]
    [MemberData(nameof(RejectedLogins))]
    public async Task PublicIdentifier_RejectsWithoutWrites(string action, string field, string value, bool session)
    {
        using (var db = new ClientApiTestDb())
        {
            using (var server = CreateServer(db))
            {
                using (var client = server.CreateClient())
                {
                    if (value.Length == 0)
                        { await db.MainDb.Updateable<GameUserEntity>().SetColumns(x => new GameUserEntity
                        { DeviceId = "", WeChatId = "", QqId = "", FacebookId = "", GoogleId = "", AppleId = "" })
                            .Where(x => x.Id == 3001).ExecuteCommandAsync(); }
                    var user = await db.MainDb.Queryable<GameUserEntity>().InSingleAsync(3001);
                    var bearer = session ? "Bearer " + (await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, user)).Token : "";
                    var before = await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db);
                    using (var response = await Send(client, db.TestApplication.Id, action, field, value, bearer))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                        Assert.Equal(before, await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db));
                    }
                }
            }
        }
    }

    [Fact]
    public async Task DeviceBinding_ValidSelfSessionRelogs_AndForeignOrInvalidSessionCannot()
    {
        using (var db = new ClientApiTestDb())
        {
            using (var server = CreateServer(db))
            {
                using (var client = server.CreateClient())
                {
                    var foreign = db.SeedUser(3002, "foreign");
                    var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
                    var owner = await db.MainDb.Queryable<GameUserEntity>().InSingleAsync(3001);
                    var bearer = "Bearer " + (await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, owner)).Token;
                    var foreignToken = await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, foreign);
                    Assert.Equal(2, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
                    var before = await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db);
                    foreach (var rejected in new[] { "Bearer " + foreignToken.Token, "Bearer invalid" })
                    {
                        using (var response = await Send(client, db.TestApplication.Id, "DeviceLogin", "deviceId", "known", rejected))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                            Assert.Equal(before, await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db));
                        }
                    }
                    using (var success = await Send(client, db.TestApplication.Id, "DeviceLogin", "deviceId", "known", bearer))
                    {
                        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
                        using (var document = JsonDocument.Parse(await success.Content.ReadAsStringAsync()))
                        {
                            Assert.Equal(0, document.RootElement.GetProperty("code").GetInt32());
                            var data = document.RootElement.GetProperty("data");
                            Assert.Equal("3001", data.GetProperty("AccountId").GetString());
                            Assert.True((await issuer.ValidateAsync(data.GetProperty("AccessToken").GetString()!)).IsValid);
                            Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("SessionKeyId").GetString()));
                            Assert.Matches("^[0-9a-f]{64}$", data.GetProperty("SessionKeySecret").GetString());
                            Assert.Equal(2, await db.MainDb.Queryable<GameUserEntity>().CountAsync());
                            Assert.Equal(1, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
                            Assert.Equal(3, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public async Task PasswordAndEmailShareOneSessionIdentity()
    {
        using (var database = new ClientApiTestDb())
        using (var server = CreateServer(database))
        using (var client = server.CreateClient())
        {
            database.SeedUser(3002, "player", "valid-password", email: "player@example.test");
            var application = database.TestApplication.Id;
            foreach (var identifier in new[] { "player", "player@example.test" })
            {
                using (var response = await Send(client, application, "password", identifier, "valid-password", ""))
                {
                    var content = await response.Content.ReadAsStringAsync();
                    Assert.True(response.IsSuccessStatusCode, content);
                    using (var document = JsonDocument.Parse(content))
                    {
                        var data = document.RootElement.GetProperty("data");
                        Assert.Equal("3002", data.GetProperty("AccountId").GetString());
                        var token = data.GetProperty("AccessToken").GetString()!;
                        using (var resumed = await Send(client, application, "session", "", token, ""))
                        {
                            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
                        }
                    }
                }
            }
            Assert.Equal(1, await database.MainDb.Queryable<GameLoginIdentityEntity>().CountAsync());
            var before = await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(database);
            foreach (var identifier in new[] { "player", "missing", "player@example.test" })
            {
                using (var response = await Send(client, application, "password", identifier, "wrong-password", ""))
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                }
            }
            Assert.Equal(before, await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(database));
        }
    }

    [Fact]
    public async Task EmailActionRequiresSignatureWithoutPlayerSession()
    {
        using (var database = new ClientApiTestDb())
        using (var server = CreateServer(database))
        using (var client = server.CreateClient())
        {
            var email = $"{Guid.NewGuid():N}@example.test";
            using (var denied = await Send(client, database.TestApplication.Id + 1, "SendRegister", email, "zh", ""))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
                Assert.Empty(await database.MainDb.Queryable<GameUserEmailEntity>().ToListAsync());
            }
            using (var accepted = await Send(client, database.TestApplication.Id, "SendRegister", email, "zh", ""))
            {
                Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
                Assert.Equal(email, (await database.MainDb.Queryable<GameUserEmailEntity>().SingleAsync()).Email);
            }
        }
    }

    [Fact]
    public async Task EmailConfirmationsReturnEmptyObjectsWithoutDisclosingAccountExistence()
    {
        using (var database = new ClientApiTestDb())
        using (var server = CreateServer(database))
        using (var client = server.CreateClient())
        {
            var sender = server.Services.GetRequiredService<GameFrameX.Client.Api.Services.Email.IEmailSender>();
            var recorder = Assert.IsType<ClientApiUserEmailEndpointTests.RecordingEmailSender>(sender);
            var known = $"{Guid.NewGuid():N}@example.test";
            var unknown = $"{Guid.NewGuid():N}@example.test";
            var owner = database.SeedUser(3002, "reset-owner", email: known);
            async Task<JsonElement> Post(string action, object request, string bearer = "")
            {
                using (var response = await SendSignedAsync(client, database.TestApplication.Id,
                    "/api/GameAccount/" + action, JsonSerializer.Serialize(request), bearer))
                {
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                    {
                        return document.RootElement.Clone();
                    }
                }
            }
            static void Confirm(JsonElement envelope)
            {
                Assert.Equal(0, envelope.GetProperty("code").GetInt32());
                Assert.Empty(envelope.GetProperty("data").EnumerateObject());
            }
            var absent = await Post("SendReset", new GameAccountEmailCodeRequest { Email = unknown, Language = "zh" });
            Confirm(absent);
            Assert.Equal(0, recorder.SendCount);
            var existing = await Post("SendReset", new GameAccountEmailCodeRequest { Email = known, Language = "zh" });
            Confirm(existing);
            Assert.Equal(absent.GetProperty("message").GetString(), existing.GetProperty("message").GetString());
            Assert.Equal(1, recorder.SendCount);
            var record = await database.MainDb.Queryable<GameUserEmailEntity>().SingleAsync();
            var access = await server.Services.GetRequiredService<ClientApiTokenIssuer>()
                .IssueAsync(owner, "Email", database.TestApplication.Id);
            var bearer = "Bearer " + access.Token;
            Confirm(await Post("EmailReset", new GameUserResetEntityRequest
            {
                UserName = known, Code = record.Code, Password = "updated-password"
            }, bearer));
            Confirm(await Post("LogOff", new GameUserLogOffRequest { Id = owner.Id, AccessToken = access.Token }, bearer));
            Confirm(await Post("ReActive", new GameUserReActiveRequest { Id = owner.Id }, bearer));

            Confirm(await Post("SendRegister", new GameAccountEmailCodeRequest { Email = unknown, Language = "zh" }));
            var registration = await database.MainDb.Queryable<GameUserEmailEntity>().SingleAsync(row => row.Email == unknown);
            var verification = new GameUserMailVerifyEntityRequest { Email = unknown, Code = registration.Code };
            Confirm(await Post("VerifyCode", verification));
            var rejected = await Post("VerifyCode", verification);
            Assert.NotEqual(0, rejected.GetProperty("code").GetInt32());
            Assert.Equal(JsonValueKind.Null, rejected.GetProperty("data").ValueKind);
            Assert.Equal(2, recorder.SendCount);
        }
    }

    [Fact]
    public async Task RegistrationRoutesSeparateDeliveryAndAcceptOnlyVerifiedEmail()
    {
        using (var database = new ClientApiTestDb())
        using (var server = CreateServer(database))
        using (var client = server.CreateClient())
        {
            var application = database.TestApplication.Id;
            var sender = (ClientApiUserEmailEndpointTests.RecordingEmailSender)server.Services
                .GetRequiredService<GameFrameX.Client.Api.Services.Email.IEmailSender>();
            var email = $"{Guid.NewGuid():N}@example.test";
            const string password = "test-password";
            var package = CommerceTestContext.PackageId;
            async Task<JsonElement> Post(string action, object input, bool success)
            {
                using (var response = await SendSignedAsync(client, application, "/api/GameAccount/" + action, JsonSerializer.Serialize(input)))
                {
                    if (!success && response.StatusCode == HttpStatusCode.BadRequest) { return default; }
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                    {
                        var resultCode = document.RootElement.GetProperty("code").GetInt32();
                        Assert.True(success == (resultCode == 0), $"{action} returned {resultCode}");
                        return success ? document.RootElement.GetProperty("data").Clone() : default;
                    }
                }
            }
            async Task CheckLogin(string identifier, string accountId)
            {
                using (var response = await Send(client, application, "password", identifier, password, ""))
                {
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                    {
                        Assert.Equal(accountId, document.RootElement.GetProperty("data").GetProperty("AccountId").GetString());
                    }
                }
            }
            var ordinary = await Post("Register", new { UserName = "ordinary", Password = password, PackageId = package }, true);
            await CheckLogin("ordinary", ordinary.GetProperty("Id").GetString()!);
            await Post("Register", new { UserName = "invalid", Password = "invalid\npassword", PackageId = package }, false);
            await Post("Register", new { UserName = email, Password = password, PackageId = package }, false);
            await Post("Register", new { UserName = "another", Email = email, Password = password, PackageId = package }, false);
            await Post("RegisterByEmail", new { Email = email, Password = password, PackageId = package }, false);
            Assert.Equal(0, sender.SendCount);
            var confirmation = await Post("SendRegister", new { Email = email, Language = "zh", PackageId = package }, true);
            Assert.Empty(confirmation.EnumerateObject());
            var code = (await database.MainDb.Queryable<GameUserEmailEntity>().SingleAsync()).Code;
            object Registration(string address, string verification)
            {
                return new { Email = address, Password = password, PackageId = package, Code = verification };
            }
            await Post("RegisterByEmail", Registration(email, "000000"), false);
            await Post("RegisterByEmail", Registration("other@example.test", code), false);
            var registered = await Post("RegisterByEmail", Registration(email, code), true);
            await CheckLogin(email, registered.GetProperty("Id").GetString()!);
            await Post("RegisterByEmail", Registration(email, code), false);
            await Post("VerifyCode", new { Email = email, Code = code }, false);
            Assert.Equal(1, sender.SendCount);
            Assert.Equal(3, await database.MainDb.Queryable<GameUserEntity>().CountAsync());
            var other = database.SeedApplication(55331, "other-registration");
            database.SeedEmailCode(351, "expired@example.test", "123456", expired: true);
            database.SeedEmailCode(352, "foreign@example.test", "123456", applicationId: other.Id);
            database.SeedEmailCode(353, "reset@example.test", "123456");
            await database.MainDb.Updateable<GameUserEmailEntity>().SetColumns(row => row.TemplateId == "145227")
                .Where(row => row.Id == 353).ExecuteCommandAsync();
            foreach (var address in new[] { "expired@example.test", "foreign@example.test", "reset@example.test" })
            {
                await Post("RegisterByEmail", Registration(address, "123456"), false);
            }
            Assert.Equal(3, await database.MainDb.Queryable<GameUserEntity>().CountAsync());
            Assert.Equal(1, sender.SendCount);
        }
    }

    private static TestServer CreateServer(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEmailEntity), typeof(SessionKeyEntity), typeof(GameLoginIdentityEntity));
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
            { db.SeedPackage(CommerceTestContext.PackageId, "identity.fixture"); }
        db.SeedUser(3001, "existing", deviceId: "known");
        var controller = new GameAccountController(db.Repository<GameUserEntity>(),
            new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(), new GameUserPasswordService());
        PlayerBusinessTestContext.Attach(controller, db, 3001);
        db.MainDb.Updateable<GameUserEntity>().SetColumns(x => new GameUserEntity
        { WeChatId = "known", QqId = "known", FacebookId = "known", GoogleId = "known", AppleId = "known" })
            .Where(x => x.Id == 3001).ExecuteCommand();
        var cache = new MemoryCacheService();
        var server = new TestServer(new WebHostBuilder().ConfigureServices(services =>
        {
            services.AddLogging();
            services.AddSingleton<IGameAppRiskEnforcementModeResolver, EnforceSignatures>();
            services.AddSingleton<GameFrameX.Client.Api.Services.Email.IEmailSender>(new ClientApiUserEmailEndpointTests.RecordingEmailSender());
            services.AddSingleton<global::SqlSugar.ISqlSugarClient>(db.MainDb);
            services.AddSingleton(new ApplicationPlayerProfileService(db.MainDb));
            services.AddScoped<IGameLoginProvider, BindingLoginProvider>();
            services.AddScoped<IGameLoginProvider, PasswordLoginProvider>();
            services.AddScoped<IGameLoginProvider, SessionLoginProvider>();
            services.AddScoped<GameSessionLogin>();
            var configuration = new Microsoft.Extensions.Configuration.ConfigurationManager();
            var section = $"GameSessionLogin:{CommerceTestContext.PackageId}:Channels:store";
            configuration[section + ":ApplicationId"] = db.TestApplication.Id.ToString();
            foreach (var provider in new[] { "password", "session", "binding" })
            {
                configuration[section + ":Providers:" + provider] = "true";
            }
            services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration);
            services.AddHostControllers(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                options.Filters.Add<ApplicationRuntimeRejectionFilter>();
            }).AddApplicationPart(typeof(GameAccountController).Assembly);
            services.AddScoped<GameFrameX.Core.SqlSugar.SqlSugarRepository<GameUserEntity>>(_ => db.Repository<GameUserEntity>());
            services.AddSingleton(db.Repository<GameUserEmailEntity>());
            services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)));
            services.AddScoped(_ => new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()));
            services.AddSingleton(new GameUserPasswordService());
        }).Configure(app =>
        {
            app.UseRouting();
            app.Use(next => context => new SignatureValidationMiddleware(next).InvokeAsync(context,
                Options.Create(new SignatureValidationOptions { IsEnabled = true, TimestampToleranceSeconds = 300 }),
                cache, new SignatureKeyResolver(db.MainDb), NullLogger<SignatureValidationMiddleware>.Instance));
            app.UseEndpoints(endpoints =>
            {
                endpoints.MapControllers();
                GameSessionLogin.MapLogin(endpoints);
            });
        }));
        return server;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, long applicationId, string action, string field, string value, string bearer)
    {
        var path = action == "SendRegister" ? "/api/GameAccount/SendRegister" : "/api/GameAccount/Login";
        var body = JsonSerializer.Serialize(new
        {
            PackageId = CommerceTestContext.PackageId, Channel = "store",
            Provider = action is "password" or "session" ? action : "binding",
            Credential = action switch
            {
                "password" => (object)new { Identifier = field, Password = value },
                "session" => new { AccessToken = value },
                _ => new { Kind = action[..^5].ToLowerInvariant(), Identifier = value, AccessToken = bearer.Length > 7 ? bearer[7..] : "" }
            }
        });
        if (action == "SendRegister")
        {
            body = JsonSerializer.Serialize(new { Email = field, Language = value });
        }
        return await SendSignedAsync(client, applicationId, path, body, bearer);
    }

    private static async Task<HttpResponseMessage> SendSignedAsync(HttpClient client, long applicationId,
        string path, string body, string bearer = "")
    {
        var kid = "player-test-" + applicationId;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = Interlocked.Increment(ref _nonce).ToString(global::System.Globalization.CultureInfo.InvariantCulture);
        var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", kid, timestamp, nonce, Encoding.UTF8.GetBytes(body));
        var signature = CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes("player-business-test"), message);
        using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
        {
            request.Headers.TryAddWithoutValidation("Signature", $"v2;{kid};{timestamp};{nonce};{signature}");
            if (bearer.Length > 0) { request.Headers.TryAddWithoutValidation("Authorization", bearer); }
            return await client.SendAsync(request);
        }
    }
}
