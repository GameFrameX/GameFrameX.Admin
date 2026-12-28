using GameFrameX.Client.Api.Integrations.Advertisement;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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
            Assert.False(context.Items.ContainsKey(PublicCallbackRouteContext.ItemKey));
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "TenantId", StringComparison.OrdinalIgnoreCase)); // c406-keep
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "AppId", StringComparison.OrdinalIgnoreCase)); // c406-keep
            Assert.DoesNotContain(context.Items.Keys, key => string.Equals(key?.ToString(), "GameAppId", StringComparison.OrdinalIgnoreCase)); // c406-keep
        }
    }
}
