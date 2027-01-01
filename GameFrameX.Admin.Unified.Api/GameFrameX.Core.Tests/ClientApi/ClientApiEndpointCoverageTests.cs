using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc.Routing;
using System.Text.Json;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using GameFrameX.Client.Api.Integrations.Advertisement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiEndpointCoverageTests
{
    [Fact]
    public void Matrix_DeclaresSuccessAndFailureBoundaryForEveryAction()
    {
        foreach (var endpoint in ClientApiEndpointCoverageMatrix.ByKey.Values)
        {
            Assert.False(string.IsNullOrWhiteSpace(endpoint.SuccessCase));
            Assert.NotEmpty(endpoint.FailureCases);
            Assert.All(endpoint.FailureCases, failure => Assert.False(string.IsNullOrWhiteSpace(failure)));
        }
    }

    [Fact]
    public async Task Matrix_RouteAndHttpMethodMatchRuntimeEndpoints()
    {
        using (var host = await StartClientHost())
        {
            var endpoints = new Dictionary<string, string>(StringComparer.Ordinal);
            var sessionCount = 0;
            foreach (var endpoint in host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            {
                if (endpoint.Metadata.GetMetadata<GameSessionLogin.LoginEndpoint>() != null)
                {
                    // 免签标记不能取代 MVC 描述符，按公开路径对照契约矩阵。
                    sessionCount++;
                    var descriptor = Assert.IsType<ControllerActionDescriptor>(endpoint.Metadata.GetMetadata<ControllerActionDescriptor>());
                    Assert.Contains(descriptor.ControllerName, new[] { "GamePlayer", "GameAccount", "GamePlayerOrder" });
                    Assert.NotNull(endpoint.Metadata.GetMetadata<GameFrameX.Core.Logging.SuppressMonitorAttribute>());
                    var method = Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
                    var sessionRoute = endpoint.RoutePattern.RawText!.TrimStart('/');
                    Assert.StartsWith("api/", sessionRoute);
                    Assert.DoesNotContain("{", sessionRoute);
                    endpoints.Add(method + " " + sessionRoute["api/".Length..].Replace('/', '.'), sessionRoute);
                    continue;
                }

                var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
                Assert.NotNull(action);
                if (action.ControllerTypeInfo.Assembly != typeof(GameAdWebHookController).Assembly)
                {
                    continue;
                }

                var key = $"{action.ControllerName}.{action.MethodInfo.Name}";
                var httpMethod = Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
                var route = endpoint.RoutePattern.RawText!.TrimStart('/');
                if (action.ControllerName == "GameAccount")
                {
                    var input = Assert.Single(action.MethodInfo.GetParameters(),
                        parameter => !parameter.IsDefined(typeof(FromServicesAttribute), false));
                    Assert.True(input.IsDefined(typeof(FromBodyAttribute), false));
                    Assert.True(input.ParameterType.IsClass && input.ParameterType != typeof(string));
                    var envelope = Assert.Single(action.MethodInfo.ReturnType.GetGenericArguments());
                    Assert.Equal(typeof(HttpJsonResultData<>), envelope.GetGenericTypeDefinition());
                    var response = Assert.Single(envelope.GetGenericArguments());
                    Assert.True(response.IsClass && response != typeof(string));
                }

                if (action.ControllerName == "GamePlayerOrder")
                {
                    var verb = Assert.Single(action.MethodInfo.GetCustomAttributes(false).OfType<IRouteTemplateProvider>());
                    var callback = endpoint.Metadata.GetMetadata<PublicCallbackEndpointAttribute>();
                    Assert.Equal(callback?.CallbackKind == "payment" ? PaymentCallbackRoute.Template : null, verb.Template);
                }

                endpoints.Add($"{httpMethod} {key}", route);
            }

            Assert.Equal(9, sessionCount);
            var expected = ClientApiEndpointCoverageMatrix.ByKey;
            Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), endpoints.Keys.Order(StringComparer.Ordinal));
            foreach (var entry in expected)
            {
                Assert.Equal(entry.Value.Route, endpoints[entry.Key]);
            }
        }
    }

    [Fact]
    public void PublicCallbackEndpoints_DeclareOptionalPackageBoundary()
    {
        var callbacks = ClientApiEndpointCoverageMatrix.ByKey.Values
            .Where(endpoint => endpoint.IsPublicCallback)
            .Where(endpoint => endpoint.Group == "payment-callback" || endpoint.Group == "web-shop-callback")
            .ToArray();

        Assert.NotEmpty(callbacks);
        foreach (var endpoint in callbacks)
        {
            Assert.Contains("invalid-route", endpoint.FailureCases);
            Assert.DoesNotContain("{tenantId:long}", endpoint.Route); // c406-keep
            Assert.DoesNotContain("{appId:long}", endpoint.Route); // c406-keep
            Assert.False(endpoint.Requires);
            Assert.False(endpoint.RequiresApp);
        }
    }

    [Fact]
    public void AccountLoginEndpoints_ProtectPascalCaseAccessTokenContract()
    {
        var loginEndpoints = ClientApiEndpointCoverageMatrix.ByKey.Values
            .Where(endpoint => endpoint.SuccessCase.Contains("returns AccessToken", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(loginEndpoints);
        Assert.All(loginEndpoints, endpoint => Assert.Contains("pascal-case", endpoint.FailureCases));
    }

    [Theory]
    [InlineData("GameUser/Register")]
    [InlineData("GameUser/Get")]
    [InlineData("GameUser/Login")]
    [InlineData("GameUser/EmailLogin")]
    [InlineData("GameUserEmail/VerifyCode")]
    [InlineData("GameAccount/EmailLogin")]
    [InlineData("GameAccount/DeviceLogin")]
    [InlineData("GamePurchaseOrderWeChatMiniGame/Login")]
    [InlineData("GamePlayerOrderWeChatMiniGame/Login")]
    [InlineData("GameOrder/Create")]
    [InlineData("GameOrder/QueryOrder")]
    [InlineData("GameOrder/ListPendingOrders")]
    [InlineData("GameOrder/Verify")]
    [InlineData("GameOrder/Report")]
    // 旧角色控制器八条路由随 C475 删除（能力并入 GamePlayer.Get / ChangeName；Delete 为阻塞项，见 C475 change.md）。
    [InlineData("GameRole/ChangePlayerName")]
    [InlineData("GameRole/Add")]
    [InlineData("GameRole/Delete")]
    [InlineData("GameRole/Update")]
    [InlineData("GameRole/GetList")]
    [InlineData("GameRole/Login")]
    [InlineData("GameRole/Get")]
    [InlineData("GameRole/GetById")]
    [InlineData("GameAnnouncementService/List", "GET")]
    [InlineData("GameAnnouncementService/ListByAreaId", "POST")]
    public async Task RemovedRoutesAreAbsent(string route, string method = "POST")
    {
        using (var host = await StartClientHost())
        using (var client = host.GetTestClient())
        using (var request = new HttpRequestMessage(new HttpMethod(method), "/api/" + route))
        using (var response = await client.SendAsync(request))
        {
            Assert.Equal(StatusCodes.Status404NotFound, (int)response.StatusCode);
        }
    }

    [Fact]
    public async Task AdvertisementCallback_LegacyThreeSegmentRoute_ReturnsNotFound()
    {
        using (var host = await StartClientHost())
        {
            using (var client = host.GetTestClient())
            {
                var response = await client.GetAsync("/api/GameAdWebHook/TopOnNotify/100/200/300");
                Assert.Equal(StatusCodes.Status404NotFound, (int)response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task PlayerSessions_ExposeOnlyDocumentedPostRequests()
    {
        using (var host = await StartClientHost())
        using (var client = host.GetTestClient())
        using (var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")))
        {
            var paths = document.RootElement.GetProperty("paths");
            var sessions = ClientApiEndpointCoverageMatrix.ByKey.Values.Where(entry =>
                entry.Key.StartsWith("GamePlayer.", StringComparison.Ordinal) ||
                entry.Key == "GameAccount.Login" || entry.Key.EndsWith("WithSession", StringComparison.Ordinal)).ToArray();
            Assert.Equal(9, sessions.Length);
            foreach (var session in sessions)
            {
                var path = "/" + session.Route;
                var operation = paths.GetProperty(path).GetProperty("post");
                Assert.True(operation.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _));
                using (var response = await client.GetAsync(path))
                {
                    Assert.Equal(StatusCodes.Status405MethodNotAllowed, (int)response.StatusCode);
                }
            }
        }
    }

    [Fact]
    public async Task PaymentRoutes_ExposeDocumentedVerbsAndRejectInvalidRequests()
    {
        using (var host = await StartClientHost())
        using (var client = host.GetTestClient())
        using (var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")))
        {
            var paths = document.RootElement.GetProperty("paths");
            var payments = ClientApiEndpointCoverageMatrix.ByKey.Values
                .Where(endpoint => (endpoint.Key.StartsWith("GamePlayerOrder.", StringComparison.Ordinal) && !endpoint.Key.EndsWith("WithSession", StringComparison.Ordinal)) || endpoint.Group == "web-shop-callback").ToArray();
            Assert.Equal(13, payments.Length);
            foreach (var payment in payments)
            {
                var path = "/" + payment.Route.Replace(":long:min(1)", "");
                var operation = paths.GetProperty(path).GetProperty(payment.HttpMethod.ToLowerInvariant());
                if (payment.IsPublicCallback)
                {
                    Assert.Equal(2, operation.GetProperty("parameters").EnumerateArray()
                        .Count(parameter => parameter.GetProperty("in").GetString() == "path" && parameter.GetProperty("required").GetBoolean()));
                    foreach (var invalid in new[] { "0", "-1", "invalid", "9223372036854775808" })
                    {
                        foreach (var segments in new[] { $"{invalid}/1", $"1/{invalid}" })
                        {
                            using (var request = new HttpRequestMessage(new HttpMethod(payment.HttpMethod), $"/{segments}/{path.Split('/').Last()}"))
                            using (var response = await client.SendAsync(request))
                            {
                                Assert.Equal(404, (int)response.StatusCode);
                            }
                        }
                    }
                }
                else
                {
                    Assert.True(operation.TryGetProperty("requestBody", out _));
                }

                var address = path.Replace("{" + PublicCallbackRouteContext.ApplicationRouteKey + "}", "1")
                    .Replace("{" + PublicCallbackRouteContext.PackageRouteKey + "}", "1");
                using (var response = await client.PutAsync(address, null))
                {
                    Assert.Equal(405, (int)response.StatusCode);
                }
            }
        }
    }

    [Fact]
    public async Task WeChatDelivery_SameAddressVerifiesChallengeAndReceivesNotification()
    {
        using (var database = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(database);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(database);
            var push = WeChatMiniGameDeliveryTests.BuildDeliveryPush(order, false, false, actualPrice: order.Amount);
            var address = $"/{order.ApplicationId}/7001/NotifyGoodsDelivery?timestamp={push.Timestamp}&nonce={push.Nonce}&signature={push.Signature}";
            using (var host = await StartClientHost(database))
            using (var client = host.GetTestClient())
            {
                Assert.Equal("fixture-echo", await client.GetStringAsync(address + "&echostr=fixture-echo"));
                using (var content = new StringContent(push.Body))
                using (var response = await client.PostAsync(address, content))
                using (var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                {
                    // 支付事实已入账，游戏服尚未回执时必须要求渠道重试。
                    Assert.Equal(200, (int)response.StatusCode);
                    Assert.Equal(99999, result.RootElement.GetProperty("ErrCode").GetInt32());
                    var recorded = await database.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
                    Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.NotShipped, recorded.Status);
                    Assert.Equal(1, await database.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
                }
            }
        }
    }

    /// <summary>与 Client.Api 一致，通过 MVC 发现全部会话控制器。</summary>
    internal static async Task<IHost> StartClientHost(ClientApiTestDb? database = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var controllers = builder.Services.AddHostControllers().AddApplicationPart(typeof(GameAdWebHookController).Assembly);
        builder.Services.AddHostSwaggerGen();
        builder.Services.AddScoped<GameSessionLogin>();
        builder.Services.AddScoped<GamePlayerSessionService>();
        if (database != null)
        {
            controllers.AddControllersAsServices();
            builder.Services.AddSingleton(WeChatMiniGameDeliveryTests.CallbackController(database));
            builder.Services.AddSingleton(new PublicCallbackRouteResolver(database.MainDb));
        }

        var app = builder.Build();
        app.UseRouting();
        app.UseSwagger();
        if (database != null)
        {
            app.UseMiddleware<PublicCallbackResolutionMiddleware>();
        }

        app.MapControllers();
        await app.StartAsync();
        return app;
    }
}