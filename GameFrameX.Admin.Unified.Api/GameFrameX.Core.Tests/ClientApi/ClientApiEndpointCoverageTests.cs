using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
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
            foreach (var endpoint in host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            {
                if (endpoint.Metadata.GetMetadata<GameSessionLogin.LoginEndpoint>() != null)
                {
                    var method = Assert.Single(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
                    endpoints.Add(method + " GameAccount.Login", endpoint.RoutePattern.RawText!.TrimStart('/'));
                    continue;
                }
                var action = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
                if (action?.ControllerTypeInfo.Assembly != typeof(GameAdWebHookController).Assembly)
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
                    Assert.Null(verb.Template);
                }

                endpoints.Add($"{httpMethod} {key}", route);
            }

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
    [InlineData("GameOrder/Create")]
    [InlineData("GameOrder/QueryOrder")]
    [InlineData("GameOrder/ListPendingOrders")]
    [InlineData("GameOrder/Verify")]
    [InlineData("GameOrder/Report")]
    public async Task RemovedRoutesAreAbsent(string route)
    {
        using (var host = await StartClientHost())
        using (var client = host.GetTestClient())
        using (var response = await client.PostAsync("/api/" + route, null))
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
                var response = await client.GetAsync("/api/GameAdWebHook/TopOnNotify/100/200/300"); // c406-keep
                Assert.Equal(StatusCodes.Status404NotFound, (int)response.StatusCode);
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
                .Where(endpoint => endpoint.Key.StartsWith("GamePlayerOrder.", StringComparison.Ordinal) || endpoint.Group == "web-shop-callback").ToArray();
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
            await PurchaseOrderTestContext.SeedAsync(database);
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
                    var recorded = await database.MainDb.Queryable<GameOrderEntity>().SingleAsync(row => row.Id == order.Id);
                    Assert.Equal(GameFrameX.Entity.Enum.OrderStatusEnum.NotShipped, recorded.Status);
                    Assert.Equal(1, await database.MainDb.Queryable<GameOrderFulfillmentEntity>().CountAsync());
                }
            }
        }
    }

    private static Task<IHost> StartClientHost(ClientApiTestDb? database = null) =>
        new HostBuilder().ConfigureWebHost(webBuilder =>
        {
            webBuilder.UseTestServer();
            webBuilder.ConfigureServices(services =>
            {
                var controllers = services.AddHostControllers().AddApplicationPart(typeof(GameAdWebHookController).Assembly);
                services.AddHostSwaggerGen();
                services.AddScoped<GameSessionLogin>();
                if (database != null)
                {
                    controllers.AddControllersAsServices();
                    services.AddSingleton(WeChatMiniGameDeliveryTests.CallbackController(database));
                    services.AddSingleton(new PublicCallbackRouteResolver(database.MainDb));
                }
            });
            webBuilder.Configure(app =>
            {
                app.UseRouting();
                app.UseSwagger();
                if (database != null)
                {
                    app.UseMiddleware<PublicCallbackResolutionMiddleware>();
                }

                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapControllers();
                    GameSessionLogin.MapLogin(endpoints);
                });
            });
        }).StartAsync();
}
