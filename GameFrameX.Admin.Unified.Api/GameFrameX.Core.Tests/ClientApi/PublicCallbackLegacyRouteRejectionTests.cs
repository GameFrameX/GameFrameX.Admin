using GameFrameX.Client.Api;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Advertisement;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class PublicCallbackLegacyRouteRejectionTests
{
    [Theory]
    [InlineData("/api/GameAdWebHook/TopOnNotify/100/200/300")] // c406-keep
    [InlineData("/api/GameAdWebHook/TopOnNotify")]
    [InlineData("/api/GameAdWebHook/PangleGlobalNotify")]
    [InlineData("/api/GameAdWebHook/AdMobNotify")]
    [InlineData("/api/GameAdWebHook/UnityAdsNotify")]
    public async Task AdvertisementCallback_RouteWithoutPackageIdSegment_ReturnsNotFound(string path)
    {
        using (var host = await new HostBuilder()
                           .ConfigureWebHost(webBuilder =>
                           {
                               webBuilder.UseTestServer();
                               webBuilder.ConfigureServices(services =>
                               {
                                   services.AddRouting();
                                   services.AddControllers().AddApplicationPart(typeof(GameAdWebHookController).Assembly);
                               });
                               webBuilder.Configure(app =>
                               {
                                   app.UseRouting();
                                   app.UseEndpoints(endpoints => endpoints.MapControllers());
                               });
                           })
                           .StartAsync())
        {
            using (var client = host.GetTestClient())
            {
                var response = await client.GetAsync(path);

                Assert.Equal(StatusCodes.Status404NotFound, (int)response.StatusCode);
            }
        }
    }

    [Theory]
    [InlineData("POST", "/api/GameOrder/NotifyAliPay")]
    [InlineData("POST", "/api/GamePlayerOrder/NotifyAliPay")]
    [InlineData("POST", "/api/GameOrder/NotifyApple")]
    [InlineData("POST", "/api/GamePlayerOrder/NotifyApple")]
    [InlineData("POST", "/api/GameOrder/NotifyGoogle")]
    [InlineData("POST", "/api/GamePlayerOrder/NotifyGoogle")]
    [InlineData("POST", "/api/GameOrder/NotifyWeChatPay")]
    [InlineData("POST", "/api/GamePlayerOrder/NotifyWeChatPay")]
    [InlineData("POST", "/api/GameOrder/NotifyXsolla")]
    [InlineData("POST", "/api/GamePlayerOrder/NotifyXsolla")]
    [InlineData("GET", "/api/GameWebShop/NotifyWebShop")]
    public async Task PaymentCallback_MultipleApplicationsRequirePackageRoute(string method, string path)
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedPackage(6001, "callback.a");
            database.SeedApplication(8_000_000_002, "callback-b");
            database.SeedPackage(6002, "callback.b", 8_000_000_002);
            using (var host = await new HostBuilder().ConfigureWebHost(web =>
            {
                web.UseTestServer();
                web.ConfigureServices(services =>
                {
                    services.AddSingleton<global::SqlSugar.ISqlSugarClient>(database.MainDb);
                    services.AddSingleton<PublicCallbackRouteResolver>();
                    services.AddControllers().AddApplicationPart(typeof(GameAdWebHookController).Assembly);
                });
                web.Configure(app => { app.UseRouting(); app.UseMiddleware<PublicCallbackResolutionMiddleware>(); app.UseEndpoints(endpoints => endpoints.MapControllers()); });
            }).StartAsync())
            {
                using (var response = await host.GetTestClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path)))
                {
                    Assert.Equal(404, (int)response.StatusCode);
                }
            }
        }
    }

    [Fact]
    public void PaymentRoute_RequiresBothSegmentsEvenWithOneApplication()
    {
        using (var database = new ClientApiTestDb())
        {
            database.SeedPackage(6001, "legacy.payment");
            var context = new DefaultHttpContext();
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
                new EndpointMetadataCollection(new PublicCallbackEndpointAttribute("alipay", "payment")), "callback"));
            var resolver = new PublicCallbackRouteResolver(database.MainDb);
            Assert.False(resolver.Resolve(context).IsSuccess);
            context.Request.RouteValues["packageId"] = 6001;
            Assert.False(resolver.Resolve(context).IsSuccess);
            context.Request.RouteValues["appId"] = database.TestApplication.Id;
            Assert.Equal(6001, resolver.Resolve(context).Context!.PackageId);
            context.Request.RouteValues["appId"] = 8_000_000_002;
            var historical = database.SeedApplication(8_000_000_002, "historical-app");
            historical.IsDeleted = true;
            database.MainDb.Updateable(historical).ExecuteCommand();
            Assert.False(resolver.Resolve(context).IsSuccess);
        }
    }

    [Fact]
    public async Task Middleware_AdvertisementRouteWithoutPackageId_IsRejected_AndLegacyFieldsIgnored()
    {
        using (var database = new ClientApiTestDb())
        {
            var context = new DefaultHttpContext();
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
                new EndpointMetadataCollection(new PublicCallbackEndpointAttribute("pangle", "ad")), "callback"));
            context.Request.RouteValues["tenantId"] = 999; // c406-keep
            context.Request.RouteValues["appId"] = 888; // c406-keep
            context.Request.RouteValues["gameAppId"] = 777; // c406-keep
            context.Response.Body = new MemoryStream();
            var invoked = false;
            var middleware = new PublicCallbackResolutionMiddleware(request =>
            {
                invoked = true;
                return Task.CompletedTask;
            });

            await middleware.InvokeAsync(context, new PublicCallbackRouteResolver(database.MainDb));

            // 缺少可验证分包时在中间件拒绝，旧作用域字段不能补齐归属。
            Assert.False(invoked);
            Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
            context.Response.Body.Position = 0;
            using (var document = await JsonDocument.ParseAsync(context.Response.Body))
            {
                var envelope = document.RootElement;
                Assert.Equal((int)CommonErrorCode.NotFound, envelope.GetProperty("code").GetInt32());
                Assert.Equal(GameFrameX.Core.Localization.Errors.ErrorLocalizer.Localize(CommonErrorCode.NotFound), envelope.GetProperty("message").GetString());
                Assert.Equal(JsonValueKind.Null, envelope.GetProperty("data").ValueKind);
                Assert.False(envelope.TryGetProperty("Code", out _));
            }
            Assert.False(context.Items.ContainsKey(PublicCallbackRouteContext.ItemKey));
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "TenantId", StringComparison.OrdinalIgnoreCase)); // c406-keep
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "AppId", StringComparison.OrdinalIgnoreCase)); // c406-keep
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "GameAppId", StringComparison.OrdinalIgnoreCase)); // c406-keep
        }
    }

    // ============ 旧路径 /api/GameOrder/* 的移除钉测试：三种验签模式下都不复活 ============

    /// <summary>
    /// `/api/GameOrder/{Create,QueryOrder,ListPendingOrders}` 已随 1599d491 迁至 GamePlayerOrder，端点清单里不再存在。
    /// 验签关闭、放行（FailOpen / AuditOnly）、FailClosed 三种模式的实际行为：关闭与放行一律 404；FailClosed 下未签名或
    /// 签名不符先被中间件 401（20300001），签名有效则到达路由后 404。同一管线里签名版三条仍可达，且不是会话入口的别名。
    /// </summary>
    [Theory]
    [InlineData(false, RiskEnforcementModeEnum.FailClosed, 404, 404, 404)]
    [InlineData(true, RiskEnforcementModeEnum.FailOpen, 404, 404, 404)]
    [InlineData(true, RiskEnforcementModeEnum.AuditOnly, 404, 404, 404)]
    [InlineData(true, RiskEnforcementModeEnum.FailClosed, 401, 401, 404)]
    public async Task LegacyGameOrderRoutes_StayRemovedInEverySignatureMode(bool signatureRequired, RiskEnforcementModeEnum mode,
        int unsignedStatus, int mismatchedSignatureStatus, int validSignatureStatus)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        {
            await PurchaseOrderTestContext.SeedAsync(database);
            var purchase = PurchaseOrderTestContext.CreateController(database);
            var applicationId = database.TestApplication.Id;
            var kid = "player-test-" + applicationId;
            var key = database.MainDb.Queryable<AppSignatureKeyEntity>().Single(row => row.Kid == kid);
            var failClosed = signatureRequired && mode == RiskEnforcementModeEnum.FailClosed;
            await using (var host = await StartSignatureModeHostAsync(database, purchase,
                new SignatureValidationOptions { IsEnabled = signatureRequired }, new SignatureMode(mode)))
            using (var client = host.GetTestClient())
            {
                var routes = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
                    .Select(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/')).ToArray();
                Assert.DoesNotContain(routes, route => route.StartsWith("api/GameOrder/", StringComparison.OrdinalIgnoreCase));
                foreach (var action in new[] { "Create", "QueryOrder", "ListPendingOrders" })
                {
                    Assert.Contains("api/GamePlayerOrder/" + action, routes);
                    Assert.Contains("api/GamePlayerOrder/" + action + "WithSession", routes);
                }

                var create = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(PurchaseOrderTestContext.Create(applicationId)));
                foreach (var action in new[] { "Create", "QueryOrder", "ListPendingOrders" })
                {
                    var path = "/api/GameOrder/" + action;
                    var unsigned = await PostAsync(client, path, create);
                    Assert.Equal(unsignedStatus, unsigned.Status);
                    // 按迁移前旧路径计算的签名：签名挪到已移除的路径同样不能让路径复活。
                    var mismatched = await PostAsync(client, path, create, Signed(key, create, "/api/GamePurchaseOrder/" + action));
                    Assert.Equal(mismatchedSignatureStatus, mismatched.Status);
                    var valid = await PostAsync(client, path, create, Signed(key, create, path));
                    Assert.Equal(validSignatureStatus, valid.Status);
                    if (failClosed)
                    {
                        Assert.Equal((int)TransportErrorCode.SignatureInvalid, EnvelopeCode(unsigned.Text));
                        Assert.Equal((int)TransportErrorCode.SignatureInvalid, EnvelopeCode(mismatched.Text));
                    }
                    Assert.Equal(string.Empty, valid.Text);
                }

                // 对照：同一管线里签名版三条可达，但不是会话入口的别名。
                var bearer = purchase.HttpContext.Request.Headers.Authorization.ToString();
                Assert.StartsWith("Bearer ", bearer);
                var query = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { PlayerId = "3001", PackageId = CommerceTestContext.PackageId, AreaId = "2001", OrderId = "PO-none" }));
                var pending = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { PlayerId = "3001", PackageId = CommerceTestContext.PackageId, AreaId = "2001" }));
                var sessionShaped = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    PackageId = CommerceTestContext.PackageId, Channel = "wechatminigame", PlayerId = "3001", AreaId = "2001", ExpectedEnvironment = "release",
                    Order = new { AppId = applicationId, PackageId = CommerceTestContext.PackageId, AccountId = PurchaseOrderTestContext.UserId, PlayerId = "3001", AreaId = "2001",
                        ProductId = "100121", Channel = "wechatminigame" }
                }));
                foreach (var entry in new[] { new SignedRoute("QueryOrder", query), new SignedRoute("ListPendingOrders", pending) })
                {
                    var path = "/api/GamePlayerOrder/" + entry.Action;
                    // 缺玩家 Bearer：应用签名有效也 403。
                    var noBearer = await PostAsync(client, path, entry.Body, Signed(key, entry.Body, path));
                    Assert.Equal(403, noBearer.Status);
                    Assert.NotEqual(0, EnvelopeCode(noBearer.Text));
                    // 只带玩家 Bearer、不签名：FailClosed 由中间件 401；关闭与放行到达动作后没有可信应用上下文，业务码非零。
                    var bearerOnly = await PostAsync(client, path, entry.Body, bearer: bearer);
                    Assert.Equal(failClosed ? 401 : 200, bearerOnly.Status);
                    Assert.NotEqual(0, EnvelopeCode(bearerOnly.Text));
                }
                // 建单：未签名（即使带玩家 Bearer）一律被拒且不落单；FailClosed 401，其余模式 ScopeMismatch。
                var unsignedCreate = await PostAsync(client, "/api/GamePlayerOrder/Create", create, bearer: bearer);
                Assert.Equal(failClosed ? 401 : 200, unsignedCreate.Status);
                Assert.Equal(failClosed ? (int)TransportErrorCode.SignatureInvalid : (int)PurchaseOrderErrorCode.ScopeMismatch, EnvelopeCode(unsignedCreate.Text));
                // 会话入口形态的请求体发给签名版 Create：签名与 Bearer 俱全也因未声明字段 400（校验失败体由 MVC 校验器给出）。
                var sessionCreate = await PostAsync(client, "/api/GamePlayerOrder/Create", sessionShaped,
                    Signed(key, sessionShaped, "/api/GamePlayerOrder/Create"), bearer);
                Assert.Equal(400, sessionCreate.Status);
                Assert.Contains("ExpectedEnvironment", sessionCreate.Text);
                Assert.Empty(await database.MainDb.Queryable<GameOrderEntity>().ToListAsync());
            }
        }
    }

    private sealed class SignatureMode : IGameAppRiskEnforcementModeResolver
    {
        private readonly RiskEnforcementModeEnum mode;

        public SignatureMode(RiskEnforcementModeEnum mode)
        {
            this.mode = mode;
        }

        public RiskEnforcementModeEnum Resolve()
        {
            return mode;
        }
    }

    private sealed record SignedRoute(string Action, byte[] Body);

    private sealed record Reply(int Status, string Text);

    /// <summary>与 Client.Api Program.cs 同形的全量端点宿主：MVC 控制器、登录与玩家订单会话入口、公开回调解析、可配置模式的验签。</summary>
    private static async Task<WebApplication> StartSignatureModeHostAsync(ClientApiTestDb database, GamePlayerOrderController purchase,
        SignatureValidationOptions signature, IGameAppRiskEnforcementModeResolver risk)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<global::SqlSugar.ISqlSugarClient>(database.MainDb);
        builder.Services.AddSingleton<ICache>(new MemoryCacheService());
        builder.Services.AddSingleton<ISignatureKeyResolver>(new SignatureKeyResolver(database.MainDb));
        builder.Services.AddSingleton(new PublicCallbackRouteResolver(database.MainDb));
        builder.Services.AddSingleton(risk);
        builder.Services.AddSingleton(Options.Create(signature));
        builder.Services.AddClientApiEnvelopeResponses();
        builder.Services.AddHostControllers().AddApplicationPart(typeof(GameAdWebHookController).Assembly).AddControllersAsServices();
        builder.Services.AddSingleton(purchase);
        // 最小 API 在启动时按「是否已注册为服务」推断参数来源：登录入口的 GameSessionLogin 必须登记为服务，否则被当成第二个正文参数。
        builder.Services.AddScoped<GameSessionLogin>();
        var host = builder.Build();
        host.UseMiddleware<PublicCallbackResolutionMiddleware>();
        host.UseWhen(context => context.GetEndpoint()?.Metadata.GetMetadata<GameSessionLogin.LoginEndpoint>() == null ||
            context.Request.Headers.ContainsKey(SignatureValidationMiddleware.ColaSignatureHeader),
            branch => branch.UseMiddleware<SignatureValidationMiddleware>());
        host.MapControllers();
        GameSessionLogin.MapLogin(host);
        GamePlayerOrderController.MapPlayerOrders(host);
        await host.StartAsync();
        return host;
    }

    private static long _messageIdentifier;

    /// <summary>按实际路径与完整原文计算 v2 应用签名头；<paramref name="signedPath"/> 用于构造与实际路径不符的签名。</summary>
    private static string Signed(AppSignatureKeyEntity key, byte[] body, string signedPath)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = Interlocked.Increment(ref _messageIdentifier).ToString();
        var message = CanonicalRequestBuilder.BuildV2Message("POST", signedPath, "", key.Kid, timestamp, nonce, body);
        return $"v2;{key.Kid};{timestamp};{nonce};{Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key.Secret), message))}";
    }

    private static async Task<Reply> PostAsync(HttpClient client, string path, byte[] body, string? signature = null, string? bearer = null)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(body) })
        {
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            if (signature != null) { request.Headers.Add(SignatureValidationMiddleware.ColaSignatureHeader, signature); }
            if (bearer != null) { request.Headers.Add("Authorization", bearer); }
            using (var response = await client.SendAsync(request))
            {
                return new Reply((int)response.StatusCode, await response.Content.ReadAsStringAsync());
            }
        }
    }

    /// <summary>信封 code；空体（路由 404）或非信封体返回 -1。</summary>
    private static int EnvelopeCode(string text)
    {
        if (text.Length == 0) { return -1; }
        using (var document = JsonDocument.Parse(text))
        {
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && (root.TryGetProperty("Code", out var code) || root.TryGetProperty("code", out code))
                ? code.GetInt32()
                : -1;
        }
    }
}
