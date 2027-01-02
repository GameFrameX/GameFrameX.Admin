using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GameAccount.Dto;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Logging;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家订单会话入口的鉴权矩阵：`/api/GamePlayerOrder/{Create,QueryOrder,ListPendingOrders}WithSession` 只认
/// `/api/GameAccount/Login` 签发的玩家 Bearer——无令牌 401，应用签名或玩家会话 v2 签名都不能替代会话；
/// 角色 / 应用 / 区服 / 分包 / 账号不符 403；跨玩家查单 404；令牌过期或吊销 401。
/// 宿主管线与 `GameFrameX.Client.Api/Program.cs` 同形：路由后只对「非 LoginEndpoint」或「带 Signature 头」的请求运行
/// `SignatureValidationMiddleware`，端点来自 两个 Session 命名空间中的控制器。
/// </summary>
public sealed class GamePlayerOrderSessionTests
{
    private const long Application = 12001;
    private const long OtherApplication = 12002;
    private const long Package = 701;

    /// <summary>与登录分包同应用、已配置微信渠道的另一分包：令牌的分包声明与请求分包不符。</summary>
    private const long SiblingPackage = 703;

    /// <summary>未配置微信渠道的分包。</summary>
    private const long UnconfiguredPackage = 702;

    private const long Area = 901;
    private const long OtherArea = 902;
    private const string AreaText = "901";
    private const string OtherAreaText = "902";
    private const string MiniProgram = "wx-session-matrix";
    private const string OwnerPlayer = "501";
    private const string FreshPlayer = "503";
    private const string ProductId = "100001";
    private const long Price = 600;
    private const string ApplicationKid = "session-matrix-application";
    private const string ApplicationSecret = "session-matrix-application-secret";

    [Fact]
    public async Task PlayerActions_RejectInvalidSignatureBeforeSessionBinding()
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            fixture.Signature.IsEnabled = true;
            foreach (var action in new[] { "List", "Register", "Login", "Get", "ChangeName" })
            {
                var path = "/api/GamePlayer/" + action;
                var wrongKey = fixture.ApplicationSignature() with { Key = "incorrect-test-key" };
                var invalid = await fixture.SendToPathAsync(path, new { PackageId = Package, Channel = "wechatminigame" }, null, wrongKey);
                Assert.Equal(401, invalid.Status);
                Assert.Equal((int)TransportErrorCode.SignatureInvalid, invalid.Code);
                using (var request = new HttpRequestMessage(HttpMethod.Post, path))
                {
                    request.Headers.Add(SignatureValidationMiddleware.ColaSignatureHeader, "invalid-signature");
                    request.Content = JsonContent.Create(new { PackageId = Package, Channel = "wechatminigame" });
                    using (var response = await fixture.Client.SendAsync(request))
                    {
                        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                        Assert.Equal((int)TransportErrorCode.SignatureInvalid, body.GetProperty("code").GetInt32());
                    }
                }
            }
        }
    }

    public static IEnumerable<object[]> Operations()
    {
        foreach (var operation in new[] { "Create", "QueryOrder", "ListPendingOrders" })
        {
            yield return new object[] { operation };
        }
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task WithoutBearer_IsUnauthorized_AndNoSignatureSubstitutes(string operation)
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            var body = Fixture.Body(operation);

            // 关闭：验签中间件对带签名请求仍校验，但失败也放行，不建立可信归属；FailClosed：失败直接 401。
            foreach (var enforce in new[] { false, true })
            {
                fixture.Signature.IsEnabled = enforce;
                var missing = await fixture.SendAsync(operation, body);
                Assert.Equal(401, missing.Status);
                Assert.Equal((int)AuthErrorCode.Unauthorized, missing.Code);

                var garbage = await fixture.SendAsync(operation, body, "not-a-token");
                Assert.Equal(401, garbage.Status);
                Assert.Equal((int)AuthErrorCode.Unauthorized, garbage.Code);

                // 应用密钥签名通过传输验签，但会话入口在验签之前就要求 Bearer：拒绝码来自会话入口，不是 6010x。
                var signed = await fixture.SendAsync(operation, body, signature: fixture.ApplicationSignature());
                Assert.Equal(401, signed.Status);
                Assert.Equal((int)AuthErrorCode.Unauthorized, signed.Code);

                // 玩家会话 v2 签名只对两个 MVC 查询动作解析；会话入口不是 MVC 动作，关闭时落到会话入口 401，FailClosed 由中间件以「keyId 未知」拒绝。
                var session = await fixture.SendAsync(operation, body, signature: await fixture.SessionSignatureAsync());
                Assert.Equal(401, session.Status);
                Assert.Equal(enforce ? (int)TransportErrorCode.SigningKeyUnknown : (int)AuthErrorCode.Unauthorized, session.Code);
            }

            Assert.Equal(0, await fixture.CountOrdersAsync());
        }
    }

    [Fact]
    public async Task CreateWithMissingPaymentConfiguration_ReportsPaymentCodeBeforeOrderWrite()
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            var owner = await fixture.LoginAsync("owner");
            // 会话操作只要求原始登录渠道授权。角色在正式环境，支付仅配置沙箱。
            LoginSettingsFixture.Configure(fixture.Database.MainDb, Application, Package, "wechatminigame:wechatminigame", Area);
            var options = fixture.Host.Services.GetRequiredService<IWeChatMiniGameOptionsProvider>().FindForPackage(Application, Package);
            Assert.NotNull(options);
            options.Environment = "sandbox";
            var body = Fixture.Body("Create", account: owner.AccountId);
            var reply = await fixture.SendAsync("Create", body, owner.AccessToken);
            Assert.Equal(503, reply.Status);
            Assert.Equal((int)PaymentErrorCode.PaymentConfigMissing, reply.Code);
            Assert.Empty(fixture.Sessions.ReadStages);
            Assert.Equal(0, await fixture.CountOrdersAsync());

            LoginSettingsFixture.Configure(fixture.Database.MainDb, Application, Package, "wechatminigame:session", Area);
            var denied = await fixture.SendAsync("Create", body, owner.AccessToken);
            Assert.Equal(401, denied.Status);
            Assert.Equal((int)AuthErrorCode.Unauthorized, denied.Code);
        }
    }

    [Fact]
    public async Task CreateRejectsRetiredEnvironmentFieldBeforeWritingOrder()
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            var owner = await fixture.LoginAsync("owner");
            var body = JsonSerializer.SerializeToNode(Fixture.Body("Create", account: owner.AccountId))!.AsObject();
            body["ExpectedEnvironment"] = "release";
            var reply = await fixture.SendAsync("Create", body, owner.AccessToken);
            Assert.Equal(400, reply.Status);
            Assert.Equal(0, await fixture.CountOrdersAsync());
        }
    }

    [Theory]
    [InlineData(false, "release", 0)]
    [InlineData(true, "sandbox", 1)]
    public async Task CreateUsesPlayerEnvironmentForOrderAndPayment(bool isSandbox, string environment, int paymentEnvironment)
    {
        await using (var fixture = await Fixture.StartAsync(isSandbox))
        {
            var owner = await fixture.LoginAsync("owner");
            var reply = await fixture.SendAsync("Create", Fixture.Body("Create", account: owner.AccountId), owner.AccessToken);
            Assert.Equal(200, reply.Status);
            Assert.Equal(0, reply.Code);
            Assert.Equal(new[] { "读取微信支付会话", "复查载荷签发会话" }, fixture.Sessions.ReadStages);
            Assert.Null(ClientRequestTrace.Current);
            var order = Assert.Single(await fixture.Database.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync());
            Assert.Equal(environment, order.Environment);
            Assert.Equal(isSandbox, order.IsSandbox);
            using (var payload = JsonDocument.Parse(reply.Data.GetProperty("PayPayload").GetProperty("signData").GetString()!))
            {
                Assert.Equal(paymentEnvironment, payload.RootElement.GetProperty("env").GetInt32());
            }
        }
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task BearerSucceeds_AndApplicationSignatureIsToleratedNotRequired(string operation)
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            fixture.Signature.IsEnabled = true;
            var owner = await fixture.LoginAsync("owner");
            var existing = operation == "Create" ? null : await fixture.CreateOrderAsync(owner);

            var body = Fixture.Body(operation, orderId: existing, account: owner.AccountId);
            var plain = await fixture.SendAsync(operation, body, owner.AccessToken);
            Assert.Equal(200, plain.Status);
            Assert.Equal(0, plain.Code);
            // 同一玩家同一商品只允许一笔在途单：首单结清后第二次建单才成功，签名既不替代也不妨碍会话。
            if (operation == "Create")
            {
                await fixture.SettleAsync(plain.Data.GetProperty("OrderId").GetString()!);
            }

            var signed = await fixture.SendAsync(operation, body, owner.AccessToken, fixture.ApplicationSignature());
            Assert.Equal(200, signed.Status);
            Assert.Equal(0, signed.Code);

            switch (operation)
            {
                case "Create":
                    Assert.NotEqual(plain.Data.GetProperty("OrderId").GetString(), signed.Data.GetProperty("OrderId").GetString());
                    Assert.Equal(2, await fixture.CountOrdersAsync());
                    break;
                case "QueryOrder":
                    foreach (var reply in new[] { plain, signed })
                    {
                        Assert.Equal(existing, reply.Data.GetProperty("OrderId").GetString());
                        Assert.Equal(JsonValueKind.Null, reply.Data.GetProperty("PayPayload").ValueKind);
                    }

                    break;
                default:
                    foreach (var reply in new[] { plain, signed })
                    {
                        Assert.Equal(existing, Assert.Single(reply.Data.GetProperty("Items").EnumerateArray()).GetProperty("OrderId").GetString());
                    }

                    break;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task ForeignScope_IsForbidden_AndForeignOrdersAreInvisible(string operation)
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            var owner = await fixture.LoginAsync("owner");
            var fresh = await fixture.LoginAsync("fresh");
            fixture.Database.SeedPlayer(long.Parse(FreshPlayer), long.Parse(fresh.AccountId), Area);
            var existing = await fixture.CreateOrderAsync(owner);

            foreach (var foreign in Fixture.ForeignBodies(operation, owner.AccountId))
            {
                var reply = await fixture.SendAsync(operation, foreign.Body, owner.AccessToken);
                Assert.True(foreign.Status == reply.Status && foreign.Code == reply.Code, $"{foreign.Label}: {reply.Status} {reply.Body}");
            }

            switch (operation)
            {
                case "QueryOrder":
                    // 本人的角色 + 他人的订单号：与不存在对外等价。
                    var foreign = await fixture.CreateOrderAsync(fresh, FreshPlayer);
                    var invisible = await fixture.SendAsync(operation, Fixture.Body(operation, orderId: foreign), owner.AccessToken);
                    Assert.Equal(404, invisible.Status);
                    Assert.Equal((int)CommonErrorCode.NotFound, invisible.Code);
                    break;
                case "ListPendingOrders":
                    Assert.Empty((await fixture.SendAsync(operation, Fixture.Body(operation, FreshPlayer), fresh.AccessToken)).Data.GetProperty("Items").EnumerateArray());
                    break;
            }

            Assert.Equal(operation == "QueryOrder" ? 2 : 1, await fixture.CountOrdersAsync());
        }
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task ExpiredOrRevokedBearer_IsUnauthorized(string operation)
    {
        await using (var fixture = await Fixture.StartAsync())
        {
            var owner = await fixture.LoginAsync("owner");
            var ownerId = long.Parse(owner.AccountId);
            var body = Fixture.Body(operation);

            var expired = await fixture.SendAsync(operation, body, fixture.ExpiredToken(owner.AccessToken));
            Assert.Equal(401, expired.Status);
            Assert.Equal((int)AuthErrorCode.TokenExpired, expired.Code);

            // 吊销一：登录身份停用。
            await fixture.Database.MainDb.Updateable<GameLoginIdentityEntity>().SetColumns(row => row.IsEnabled == false)
                .Where(row => row.UserId == ownerId).ExecuteCommandAsync();
            var revoked = await fixture.SendAsync(operation, body, owner.AccessToken);
            Assert.Equal(401, revoked.Status);
            Assert.Equal((int)AuthErrorCode.Unauthorized, revoked.Code);
            await fixture.Database.MainDb.Updateable<GameLoginIdentityEntity>().SetColumns(row => row.IsEnabled == true)
                .Where(row => row.UserId == ownerId).ExecuteCommandAsync();

            // 吊销二：账号封禁。
            await fixture.Database.MainDb.Updateable<GameUserEntity>().SetColumns(row => row.Status == GameUserStatus.Banned)
                .Where(row => row.Id == ownerId).ExecuteCommandAsync();
            var banned = await fixture.SendAsync(operation, body, owner.AccessToken);
            Assert.Equal(401, banned.Status);
            Assert.Equal((int)AuthErrorCode.Unauthorized, banned.Code);

            Assert.Equal(0, await fixture.CountOrdersAsync());
        }
    }

    private static long _nonce;

    private readonly record struct Reply(int Status, JsonElement Body)
    {
        public int Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var code) ? code.GetInt32() : 0;
        public JsonElement Data => Body.GetProperty("data");
    }

    private sealed record Signature(string Kid, string Key);

    /// <summary>一条越权请求及其预期的 HTTP 状态与信封码。</summary>
    private sealed record Foreign(string Label, object Body, int Status, int Code);

    /// <summary>验签失败一律拒绝；「关闭」与「FailClosed」的差别只由 <see cref="SignatureValidationOptions.IsEnabled"/> 决定。</summary>
    private sealed class FailClosedEnforcement : IGameAppRiskEnforcementModeResolver
    {
        public RiskEnforcementModeEnum Resolve()
        {
            return RiskEnforcementModeEnum.FailClosed;
        }
    }

    /// <summary>按 code 换取稳定 openid。</summary>
    private sealed class IdentityClient : IWeChatMiniGameIdentityClient
    {
        public Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
        {
            return Task.FromResult(new WeChatMiniGameIdentityResult { Success = true, OpenId = code + "-openid", SessionKey = "session-" + code });
        }
    }

    /// <summary>内存版小游戏会话：登录时保存，建单时按账号回查付款人。</summary>
    private sealed class SessionStore : IWeChatMiniGameSessionStore
    {
        /// <summary>会话的定位键：应用、分包、小程序与玩家；记录类型保证按值相等。</summary>
        private sealed record StoredSession(long Application, long Package, string MiniProgram, long User);

        public List<string?> ReadStages { get; } = new();

        private readonly Dictionary<StoredSession, WeChatMiniGameSession> sessions = new();

        public Task SaveAsync(long applicationId, long packageId, string wechatApplicationId, long userId, string openId, string sessionKey,
            string unionId, long expiresAt, CancellationToken cancellationToken)
        {
            sessions[new StoredSession(applicationId, packageId, wechatApplicationId, userId)] = new WeChatMiniGameSession { OpenId = openId, SessionKey = sessionKey };
            return Task.CompletedTask;
        }

        public Task<WeChatMiniGameSession?> FindLatestAsync(long applicationId, long packageId, string wechatApplicationId, long userId,
            CancellationToken cancellationToken)
        {
            ReadStages.Add(ClientRequestTrace.Current?.Stage);
            return Task.FromResult(sessions.TryGetValue(new StoredSession(applicationId, packageId, wechatApplicationId, userId), out var session) ? session : null);
        }
    }

    /// <summary>独占 PostgreSQL 库与生产同形管线的测试宿主；每个用例各建一份。</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        public ClientApiTestDb Database { get; } = ClientApiTestDb.CreatePostgres();
        public SignatureValidationOptions Signature { get; } = new();
        public SessionStore Sessions { get; } = new();
        public string TokenSigningKey { get; } = Guid.NewGuid().ToString("N");
        public WebApplication Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;

        public static async Task<Fixture> StartAsync(bool isSandbox = false)
        {
            var fixture = new Fixture();
            try
            {
                await fixture.SeedAsync(isSandbox);
                fixture.Host = fixture.BuildHost(isSandbox);
                await fixture.Host.StartAsync();
                fixture.Client = fixture.Host.GetTestClient();
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Client?.Dispose();
            if (Host != null)
            {
                await Host.StopAsync();
                await Host.DisposeAsync();
            }

            Database.Dispose();
        }

        private async Task SeedAsync(bool isSandbox)
        {
            var database = Database;
            database.InitBusinessTables(typeof(GameUserEntity), typeof(GameLoginIdentityEntity), typeof(SessionKeyEntity), typeof(GameAppPlayerProfileEntity),
                typeof(GamePenaltyEntity), typeof(GameWeChatMiniGameBindingEntity), typeof(GamePlayerEntity));
            database.SeedApplication(Application, "session-matrix");
            database.SeedAreaClassify(801, Application);
            database.SeedArea(Area, 801);
            database.SeedArea(OtherArea, 801);
            database.SeedPackage(Package, "session-matrix", Application);
            database.SeedPackage(SiblingPackage, "session-matrix-sibling", Application);
            database.SeedPackage(UnconfiguredPackage, "other-session", database.SeedApplication(OtherApplication, "other").Id);
            database.InitBusinessTables(typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderFulfillmentEntity),
                typeof(GamePlayerOrderPolicyEntity), typeof(GamePlayerOrderCatalogEntity));
            GamePlayerOrderTestContext.SeedPaymentVersions(database, Application, Package);
            await GamePlayerOrderTestContext.PublishCatalogAsync(database, GamePlayerOrderTestContext.CatalogVersion, applicationId: Application);
            database.MainDb.Insertable(new GamePlayerOrderPolicyEntity
            {
                ApplicationId = Application, AreaId = 0, IsContractEnabled = true,
                Environment = GamePlayerOrderEnvironment.Release, CatalogVersion = GamePlayerOrderTestContext.CatalogVersion,
                AllowedChannels = "wechatminigame", OrderPayableSeconds = 1800
            }).ExecuteCommand();
            database.MainDb.Insertable(new AppSignatureKeyEntity
            {
                ApplicationId = Application, Kid = ApplicationKid, Secret = ApplicationSecret, IsEnabled = true, IsDeleted = false
            }).ExecuteCommand();
            var ownerId = database.SeedUser(891, "owner").Id;
            database.SeedPlayer(long.Parse(OwnerPlayer), ownerId, Area, isSandbox: isSandbox);
            database.MainDb.Insertable(new GameWeChatMiniGameBindingEntity
            {
                UserId = ownerId, ApplicationId = Application, PayerDigest = WeChatMiniGameSignature.PayerDigest(MiniProgram, "owner-openid"),
                WeChatApplicationId = MiniProgram, VerificationSource = "fixture", IsEnabled = true, IsDeleted = false
            }).ExecuteCommand();
        }

        private WebApplication BuildHost(bool isSandbox)
        {
            var database = Database;
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            LoginSettingsFixture.Configure(database.MainDb, Application, Package, "wechatminigame:wechatminigame,wechatminigame:session", Area);
            LoginSettingsFixture.Configure(database.MainDb, Application, SiblingPackage, "wechatminigame:wechatminigame,wechatminigame:session");
            LoginSettingsFixture.Configure(database.MainDb, OtherApplication, UnconfiguredPackage, "device:device,device:session");
            builder.Services.AddSingleton<IWeChatMiniGameSessionStore>(Sessions);
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.Configure<GamePlayerOrderOptions>(options => options.CursorSigningKeys.Add(GamePlayerOrderTestContext.CursorKey));
            builder.Services.AddScoped<IGamePlayerOrderChannelBinding, GamePlayerOrderChannelBinding>();
            builder.Services.AddScoped<IPurchasePaymentPayloadProvider, WeChatMiniGamePaymentPayloadProvider>();
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(new ApplicationPlayerProfileService(database.MainDb));
            builder.Services.AddSingleton(new GameUserPasswordService());
            builder.Services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy(TokenSigningKey, 60)));
            builder.Services.AddSingleton<IWeChatMiniGameIdentityClient>(new IdentityClient());
            builder.Services.AddSingleton<IWeChatMiniGameOptionsProvider>(new WeChatMiniGameDeliveryTests.StubOptionsProvider(new WeChatMiniGameOptions
            {
                ApplicationId = Application, PackageId = Package, AppId = MiniProgram, AppSecret = "session-matrix-secret",
                Enabled = true, Environment = isSandbox ? "sandbox" : "release", EffectivePackageId = Package, VersionId = 802,
                AppKey = "fixture", ZoneId = "1", OfferId = "100", Platform = "android"
            }));
            builder.Services.AddMainDatabase(database.MainDb);
            builder.Services.AddSingleton<ICache>(new MemoryCacheService());
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton<SignatureKeyResolver>();
            builder.Services.AddScoped<ISignatureKeyResolver, GamePlayerOrderSignatureResolver>();
            builder.Services.AddSingleton<IGameAppRiskEnforcementModeResolver, FailClosedEnforcement>();
            builder.Services.AddSingleton(Options.Create(Signature));
            builder.Services.AddGameLoginProviders();
            builder.Services.AddControllers(options => options.Filters.Add<GameFrameX.Client.Api.Filter.ClientRequestTraceFilter>(int.MinValue)).AddApplicationPart(typeof(GameSessionLogin).Assembly);
            builder.Services.AddScoped<GameSessionLogin>();
            builder.Services.AddScoped(_ => new ClientApiSessionKeyIssuer(database.Repository<SessionKeyEntity>()));
            var host = builder.Build();

            // 与 Client.Api Program.cs 同形：LoginEndpoint 端点不带 Signature 头时跳过验签，带了就验。
            host.UseMiddleware<GameFrameX.Client.Api.Middleware.ClientRequestTraceMiddleware>();
            host.UseWhen(GameSessionLogin.LoginEndpoint.RequiresSignatureValidation,
                branch => branch.UseMiddleware<SignatureValidationMiddleware>());
            host.MapControllers();
            return host;
        }

        public async Task<GameAccountLoginResponse> LoginAsync(string code)
        {
            using (var response = await Client.PostAsJsonAsync("/api/GameAccount/Login", new
                   {
                       PackageId = Package.ToString(), Channel = "wechatminigame", Provider = "wechatminigame", Credential = new { Code = code }
                   }, new JsonSerializerOptions()))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using (var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync()))
                {
                    return document.RootElement.GetProperty("data").Deserialize<GameAccountLoginResponse>()!;
                }
            }
        }

        /// <summary>会话入口请求体；越权用例按字段替换。</summary>
        public static object Body(string operation, string player = OwnerPlayer, string area = AreaText, long package = Package,
            string? orderId = null, long application = Application, string account = "")
        {
            var order = new { AppId = application, PackageId = package, AccountId = account, PlayerId = player, AreaId = area, ProductId = ProductId, Price = Price, Channel = "wechatminigame" };
            return operation switch
            {
                "Create" => new { PackageId = package, Channel = "wechatminigame", PlayerId = player, AreaId = area, Order = order },
                "QueryOrder" => new { PackageId = package, Channel = "wechatminigame", PlayerId = player, AreaId = area, OrderId = orderId },
                _ => new { PackageId = package, Channel = "wechatminigame", PlayerId = player, AreaId = area }
            };
        }

        /// <summary>
        /// 每个越权维度一条请求及其预期：别人的角色 403；别的区服 403；未配置微信渠道的分包无法判定归属 403；
        /// 已配置的另一分包与令牌的分包声明不符，属凭证不匹配 401；建单另有应用、账号不符 403。
        /// </summary>
        public static IEnumerable<Foreign> ForeignBodies(string operation, string account)
        {
            const int forbidden = (int)AuthErrorCode.AuthorizeInvalid;
            const int unauthorized = (int)AuthErrorCode.Unauthorized;
            yield return new Foreign("player", Body(operation, FreshPlayer), 403, forbidden);
            yield return new Foreign("area", Body(operation, area: OtherAreaText), 403, forbidden);
            yield return new Foreign("package-unconfigured", Body(operation, package: UnconfiguredPackage), 403, forbidden);
            yield return new Foreign("package-claim", Body(operation, package: SiblingPackage), 401, unauthorized);
            if (operation == "Create")
            {
                yield return new Foreign("application", Body(operation, application: OtherApplication, account: account), 403, forbidden);
                yield return new Foreign("account", Body(operation, account: "1"), 403, forbidden);
            }
        }

        public async Task<string> CreateOrderAsync(GameAccountLoginResponse account, string player = OwnerPlayer)
        {
            var created = await SendAsync("Create", Body("Create", player, account: account.AccountId), account.AccessToken);
            Assert.True(created.Status == 200 && created.Code == 0, $"建单失败：{created.Status} {created.Body}");
            return created.Data.GetProperty("OrderId").GetString()!;
        }

        /// <summary>把订单推到终态，释放「同一商品一笔在途单」占位。</summary>
        public async Task SettleAsync(string orderId)
        {
            await Database.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Status == GamePlayerOrderStatusEnum.Completed)
                .Where(row => row.OrderId == orderId).ExecuteCommandAsync();
        }

        public async Task<int> CountOrdersAsync()
        {
            return await Database.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync();
        }

        public async Task<Reply> SendAsync(string operation, object body, string? bearer = null, Signature? signature = null)
        {
            return await SendToPathAsync("/api/GamePlayerOrder/" + operation + "WithSession", body, bearer, signature);
        }

        public async Task<Reply> SendToPathAsync(string path, object body, string? bearer, Signature? signature)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(body, new JsonSerializerOptions());
            using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(bytes) })
            {
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                if (bearer != null)
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                }

                if (signature != null)
                {
                    var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    var nonce = Interlocked.Increment(ref _nonce).ToString();
                    var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", signature.Kid, timestamp, nonce, bytes);
                    request.Headers.Add(SignatureValidationMiddleware.ColaSignatureHeader,
                        $"v2;{signature.Kid};{timestamp};{nonce};{Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(signature.Key), message))}");
                }

                using (var response = await Client.SendAsync(request))
                {
                    var text = await response.Content.ReadAsStringAsync();
                    using (var document = JsonDocument.Parse(text.Length == 0 ? "{}" : text))
                    {
                        return new Reply((int)response.StatusCode, document.RootElement.Clone());
                    }
                }
            }
        }

        /// <summary>应用密钥签名：机器入口的凭证，可代任意账号建单。</summary>
        public Signature ApplicationSignature()
        {
            return new Signature(ApplicationKid, ApplicationSecret);
        }

        /// <summary>玩家会话 v2 签名：真实签发一把会话密钥环密钥并按解析器同形派生签名密钥。</summary>
        public async Task<Signature> SessionSignatureAsync()
        {
            var kid = "u2-session-" + Guid.NewGuid().ToString("N");
            var issued = await new ClientApiSessionKeyIssuer(Database.Repository<SessionKeyEntity>())
                .IssueAsync(DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(), Application, kid, Package);
            return new Signature(kid, Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(issued.Secret), Encoding.ASCII.GetBytes("GameFrameX/GamePlayerOrder/signature/v1"))));
        }

        /// <summary>同声明、同会话密钥 ID，只把有效期移到过去的令牌。</summary>
        public string ExpiredToken(string token)
        {
            var claims = new JsonWebToken(token).Claims.Where(claim => claim.Type is not ("exp" or "nbf" or "iat"))
                .ToDictionary(claim => claim.Type, claim => (object)claim.Value);
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Claims = claims, NotBefore = DateTime.UtcNow.AddMinutes(-10), IssuedAt = DateTime.UtcNow.AddMinutes(-10), Expires = DateTime.UtcNow.AddMinutes(-2),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(TokenSigningKey))), SecurityAlgorithms.HmacSha256)
            });
        }
    }
}
