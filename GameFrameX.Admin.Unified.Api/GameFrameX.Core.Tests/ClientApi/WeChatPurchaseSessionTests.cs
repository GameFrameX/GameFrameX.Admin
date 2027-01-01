using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using System.Reflection;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using GameFrameX.Client.Api.GamePlayerOrder;
using System.Security.Cryptography;
using System.Text;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.ClientApi;

[Collection("MenuSeedCatalog")]
public sealed class WeChatPurchaseSessionTests
{
    [Fact]
    public void SharedIdentity_DoesNotSelectPaymentEnvironment_AndRejectsCredentialConflict()
    {
        var sandbox = WeChatMiniGameDeliveryTests.Options();
        var release = WeChatMiniGameDeliveryTests.Options("release");
        release.AppKey = "different-payment-key";
        var provider = new WeChatMiniGameOptionsProvider(new GamePlayerOrderOptions { WeChatMiniGames = { sandbox, release } });
        var shared = provider.FindForPackage(sandbox.ApplicationId, sandbox.PackageId);
        Assert.NotNull(shared);
        Assert.Equal(sandbox.AppId, shared.AppId);
        Assert.True(string.IsNullOrEmpty(shared.AppKey));
        Assert.True(string.IsNullOrEmpty(shared.Environment));
        Assert.Null(provider.FindForPackage(sandbox.ApplicationId, 7002));
        Assert.Same(release, provider.FindPayment(sandbox.ApplicationId, 7001, "release"));
        release.MessagePushToken = "mismatch";
        Assert.Null(provider.FindForPackage(sandbox.ApplicationId, 7001));
    }

    [Fact]
    public async Task VerifiedLogin_MintsBoundSession_OnlySignedOwnerCanUseOrderRoute()
    {
        var prior = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "u2-session-test-db-key");
        try
        {
            using (var db = new ClientApiTestDb())
            {
                await GamePlayerOrderTestContext.SeedAsync(db);
                db.InitBusinessTables(typeof(GamePlayerOrderSignatureNonceEntity), typeof(GameWeChatMiniGameBindingEntity), typeof(SessionKeyEntity), typeof(GameWeChatMiniGameSessionEntity));
                var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
                var fakeHttp = new ClientApiRecordingHttpHandler();
                fakeHttp.SetJson("/sns/jscode2session", "{\"errcode\":0,\"openid\":\"verified-player\",\"session_key\":\"provider-session-test\"}");
                var identity = new WeChatMiniGameHttpIdentityClient(new ClientApiTestHttpClientFactory(fakeHttp), "https://identity.invalid");
                var sessions = new WeChatMiniGameSessionStore(db.MainDb);
                var packagePolicy = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
                var logger = new BindingLogger();
                var login = new GamePlayerOrderAuthorizationService(db.Repository<GameUserEntity>(), identity,
                    new WeChatMiniGameDeliveryTests.StubOptionsProvider(packagePolicy),
                    sessions, issuer, new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), logger);
                var loginContext = PlayerBusinessTestContext.Attach(new SessionContextController(), db, 1001).HttpContext;
                db.SeedPackage(7001, "purchase-session");
                // 会话密钥行的分包列带外键：下方把绑定分包改成 7002 做对照，7002 必须是真实分包。
                db.SeedPackage(7002, "purchase-session-other");
                var request = new GamePlayerOrderAuthorizeRequest { Code = "fixture-code" };
                packagePolicy.RequirePurchaseEnvelope = true;
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                Assert.Empty(fakeHttp.RequestPaths);
                Assert.Equal(0, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
                packagePolicy.RequirePurchaseEnvelope = false;
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                await db.MainDb.Updateable<GameUserEntity>().SetColumns(u => u.WeChatId == "verified-player").Where(u => u.Id == 1001).ExecuteCommandAsync();
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                var independent = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>().SingleAsync(row => row.Id == 1001), "Email", db.TestApplication.Id);
                request.BindVerifiedAccount = true;
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                Assert.Contains(logger.Warnings, message => message.Contains("缺少有效独立账号证明"));

                async Task RejectInvalidOwner(long userId, long applicationId, string reason)
                {
                    var invalidToken = await issuer.IssueAsync(new GameUserEntity { Id = userId }, "Email", applicationId);
                    loginContext.Request.Headers.Authorization = "Bearer " + invalidToken.Token;
                    var before = logger.Warnings.Count;
                    Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                    Assert.Contains(logger.Warnings.Skip(before), message => message.Contains(reason));
                    Assert.Empty(await db.MainDb.Queryable<GameWeChatMiniGameBindingEntity>().ToListAsync());
                }

                foreach (var invalid in new long[] { 0, -1 })
                {
                    await RejectInvalidOwner(invalid, db.TestApplication.Id, "缺少有效独立账号证明");
                    await RejectInvalidOwner(1001, invalid, "应用归属不一致");
                }

                logger.Warnings.Clear();
                var wrongApplication = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>()
                    .SingleAsync(row => row.Id == 1001), "Email", db.TestApplication.Id + 1);
                loginContext.Request.Headers.Authorization = "Bearer " + wrongApplication.Token;
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                Assert.Contains(logger.Warnings, message => message.Contains("应用归属不一致"));
                Assert.Empty(await db.MainDb.Queryable<GameWeChatMiniGameBindingEntity>().ToListAsync());
                loginContext.Request.Headers.Authorization = "Bearer " + independent.Token;
                var bound = ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request));
                Assert.Equal(0, ClientApiResultReader.Code(bound));
                var other = await issuer.IssueAsync(await db.MainDb.Queryable<GameUserEntity>()
                    .SingleAsync(row => row.Id == GamePlayerOrderTestContext.ForeignUserId), "Email", db.TestApplication.Id);
                loginContext.Request.Headers.Authorization = "Bearer " + other.Token;
                Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request))));
                Assert.Contains(logger.Warnings, message => message.Contains("付款人已绑定其他账号"));
                var confirmed = await db.MainDb.Queryable<GameWeChatMiniGameBindingEntity>().SingleAsync();
                Assert.Equal(db.TestApplication.Id, confirmed.ApplicationId);
                Assert.Equal(1001, confirmed.UserId);
                request.BindVerifiedAccount = false;
                loginContext.Request.Headers.Authorization = "";
                var result = ClientApiResultReader.Read(await login.AuthorizeAsync(loginContext, 7001, request));
                Assert.Equal(0, ClientApiResultReader.Code(result));
                var data = ClientApiResultReader.Data(result);
                Assert.Equal(db.TestApplication.Id.ToString(), data.GetProperty("ApplicationId").GetString());
                Assert.False(data.TryGetProperty("Environment", out _));
                var session = await db.MainDb.Queryable<GameWeChatMiniGameSessionEntity>().SingleAsync();
                Assert.Equal(7001, session.PackageId);
                Assert.Equal(packagePolicy.AppId, session.WeChatApplicationId);
                var players = data.GetProperty("Players").EnumerateArray().ToArray();
                Assert.Contains(players, player => player.GetProperty("PlayerId").GetString() == "3001" && player.GetProperty("AreaId").GetString() == "2001");
                Assert.DoesNotContain(players, player => player.GetProperty("PlayerId").GetString() == GamePlayerOrderTestContext.ForeignPlayerId.ToString());
                var token = data.GetProperty("AccessToken").GetString()!;
                var kid = data.GetProperty("SessionKeyId").GetString()!;
                var secret = data.GetProperty("SessionKeySecret").GetString()!;
                Assert.Equal(kid, (await issuer.ValidateAsync(token)).SessionKeyId);
                Assert.True(SecretCrypto.IsEncrypted((await db.MainDb.Queryable<GameWeChatMiniGameSessionEntity>().SingleAsync()).SessionKeyCipherText));
                Assert.DoesNotContain("provider-session-test", data.ToString());
                var context = new DefaultHttpContext();
                context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new ControllerActionDescriptor { ControllerTypeInfo = typeof(GamePlayerOrderController).GetTypeInfo(), ActionName = nameof(GamePlayerOrderController.QueryOrder) }), "query"));
                context.Request.Method = "POST";
                context.Request.Path = "/api/GamePlayerOrder/QueryOrder";
                context.Request.Headers.Authorization = "Bearer " + token;
                var accessor = new HttpContextAccessor { HttpContext = context };
                var resolver = new GamePlayerOrderSignatureResolver(new SignatureKeyResolver(db.MainDb), accessor, db.MainDb, issuer, new WeChatMiniGameDeliveryTests.StubOptionsProvider(packagePolicy));
                // 令牌声明的分包必须等于会话登录时绑定的分包：不一致时拒绝解析该会话密钥。
                await db.MainDb.Updateable<SessionKeyEntity>().SetColumns(row => row.PackageId == 7002).Where(row => row.Kid == kid).ExecuteCommandAsync();
                Assert.Equal(SignatureKeyLookupResult.NotFound, (await resolver.ResolveAsync(kid)).Result);
                await db.MainDb.Updateable<SessionKeyEntity>().SetColumns(row => row.PackageId == 7001).Where(row => row.Kid == kid).ExecuteCommandAsync();
                var body = Encoding.UTF8.GetBytes("{\"orderId\":\"PO100122\"}");
                context.Request.Body = new MemoryStream(body);
                context.Request.ContentLength = body.Length;
                var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var wire = CanonicalRequestBuilder.BuildV2Message("POST", context.Request.Path!, "", kid, ts, "123", body);
                var signingKey = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes("GameFrameX/GamePlayerOrder/signature/v1")));
                var sig = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(signingKey), wire));
                context.Request.Headers[SignatureValidationMiddleware.ColaSignatureHeader] = $"v2;{kid};{ts};123;{sig}";
                var middleware = new SignatureValidationMiddleware(_ => Task.CompletedTask);
                await middleware.InvokeAsync(context, Options.Create(new SignatureValidationOptions { IsEnabled = true }), new MemoryCacheService(), resolver, NullLogger<SignatureValidationMiddleware>.Instance);
                Assert.Equal(db.TestApplication.Id, await new ApplicationRuntimeResolver(db.MainDb).RequireAsync(context, areaId: 2001));
                context.Request.Headers.Authorization = "Bearer invalid";
                Assert.Equal(SignatureKeyLookupResult.NotFound, (await resolver.ResolveAsync(kid)).Result);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, prior);
        }
    }

    private sealed class SessionContextController : Microsoft.AspNetCore.Mvc.Controller
    {
    }

    internal sealed class BindingLogger : ILogger<GamePlayerOrderAuthorizationService>, ILogger<GamePlayerOrderController>
    {
        public List<string> Warnings { get; } = new();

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
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}