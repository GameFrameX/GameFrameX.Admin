using GameFrameX.Core.Middleware;
using Microsoft.AspNetCore.Http;
using GameFrameX.Client.Api.Filter;
using GameFrameX.Web.Api.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Text.Json;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Enum.Errors;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>通过真实 MVC 管道验证三种宿主配置的响应契约。</summary>
public sealed class ClientApiEnvelopeResponseTests
{
    private static readonly string[] EnvelopeFields = { "code", "data", "extras", "message", "time", "trackId", "type" };

    [Fact]
    public async Task InvalidModelState_ReturnsBadRequestEnvelopeAsync()
    {
        using (var host = await StartHostAsync())
        using (var client = host.GetTestClient())
        using (var response = await client.PostAsync("/api/envelope-probe/validate", null))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            {
                Assert.Equal(EnvelopeFields, document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
                Assert.Equal((int)CommonErrorCode.ParameterValidationFailed, document.RootElement.GetProperty("code").GetInt32());
                Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("data").ValueKind);
                // 字段级错误放在 extras；ProblemDetails 的 errors / traceId 键不得出现
                Assert.Contains("name", document.RootElement.GetProperty("extras").EnumerateObject().Select(property => property.Name));
                Assert.False(document.RootElement.TryGetProperty("errors", out _));
                Assert.False(document.RootElement.TryGetProperty("traceId", out _));
            }
        }
    }

    [Fact]
    public async Task UnhandledException_ReturnsInternalServerErrorEnvelopeWithoutDetailAsync()
    {
        using (var host = await StartHostAsync())
        using (var client = host.GetTestClient())
        using (var response = await client.PostAsync("/api/envelope-probe/crash", null))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            using (var document = JsonDocument.Parse(body))
            {
                Assert.Equal(EnvelopeFields, document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
                Assert.Equal((int)SystemErrorCode.InnerError, document.RootElement.GetProperty("code").GetInt32());
            }

            // 非 Development 环境不回传异常原文
            Assert.DoesNotContain("probe-secret-detail", body);
        }
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("Hub")]
    public async Task SharedFiltersPreserveWireContracts(string hostName)
    {
        using (var host = await StartHostAsync(hostName))
        using (var client = host.GetTestClient())
        {
            await AssertEnvelopeAsync(client, "plain", 200, 0, JsonValueKind.Object);
            await AssertEnvelopeAsync(client, "empty", 200, 0, JsonValueKind.Null);
            await AssertEnvelopeAsync(client, "validate?name=valid", 200, 0, JsonValueKind.Null);
            await AssertEnvelopeAsync(client, "business", 401, (int)AuthErrorCode.TokenExpired);
            await AssertEnvelopeAsync(client, "conflict", 409, (int)CommonErrorCode.ConcurrencyConflict);
            await AssertEnvelopeAsync(client, "forbidden", 403, (int)AuthErrorCode.Unauthorized);
            await AssertEnvelopeAsync(client, "missing", 404, (int)CommonErrorCode.NotFound);
            await AssertEnvelopeAsync(client, "crash", 500, (int)SystemErrorCode.InnerError);
            if (hostName == "Client")
            {
                await AssertEnvelopeAsync(client, "blocked", 200, (int)AccountErrorCode.AccountDisabled);
            }
            if (hostName != "Web")
            {
                await AssertEnvelopeAsync(client, "validate", 400, (int)CommonErrorCode.ParameterValidationFailed);
            }

            using (var raw = await client.PostAsync("/api/envelope-probe/raw", null))
            using (var callback = await client.PostAsync("/api/envelope-probe/callback", null))
            using (var session = await client.PostAsync("/api/envelope-probe/session", null))
            using (var file = await client.PostAsync("/api/envelope-probe/file", null))
            {
                Assert.Equal("{}", await raw.Content.ReadAsStringAsync());
                Assert.Equal("success", await callback.Content.ReadAsStringAsync());
                Assert.Equal(HttpStatusCode.Accepted, session.StatusCode);
                Assert.Equal("{}", await session.Content.ReadAsStringAsync());
                Assert.Equal(new byte[] { 1, 2, 3 }, await file.Content.ReadAsByteArrayAsync());
            }
        }
    }

    [Theory]
    [InlineData("Web")]
    [InlineData("Client")]
    [InlineData("Hub")]
    public async Task MalformedJsonHasOneValidationEnvelope(string hostName)
    {
        using (var host = await StartHostAsync(hostName))
        using (var client = host.GetTestClient())
        using (var body = new StringContent("{", global::System.Text.Encoding.UTF8, "application/json"))
        using (var response = await client.PostAsync("/api/envelope-probe/bind", body))
        using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal((int)CommonErrorCode.ParameterValidationFailed, document.RootElement.GetProperty("code").GetInt32());
            Assert.Equal(hostName == "Web" ? JsonValueKind.Null : JsonValueKind.Object,
                document.RootElement.GetProperty("extras").ValueKind);
        }
    }

    [Fact]
    public async Task MiddlewareDiscardsPartialBodyAndHidesExceptionDetails()
    {
        using (var body = new MemoryStream())
        {
            var context = new DefaultHttpContext();
            context.Response.Body = body;
            var middleware = new UnhandledExceptionMiddleware(request =>
            {
                request.Response.ContentLength = 1;
                request.Response.Body.WriteByte(1);
                throw new InvalidOperationException("private-diagnostic");
            });
            await middleware.InvokeAsync(context);
            Assert.Equal(500, context.Response.StatusCode);
            Assert.Null(context.Response.ContentLength);
            using (var document = JsonDocument.Parse(body.ToArray()))
            {
                Assert.Equal((int)SystemErrorCode.InnerError, document.RootElement.GetProperty("code").GetInt32());
                Assert.DoesNotContain("private-diagnostic", document.RootElement.GetRawText());
            }
        }
    }

    [Fact]
    public async Task SwaggerDescribesPlainAndExplicitResponsesWithoutDoubleWrapping()
    {
        using (var host = await StartHostAsync())
        using (var client = host.GetTestClient())
        using (var document = JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json")))
        {
            JsonElement Schema(string action)
            {
                return document.RootElement.GetProperty("paths").GetProperty("/api/envelope-probe/" + action)
                    .GetProperty("post").GetProperty("responses").GetProperty("200")
                    .GetProperty("content").GetProperty("application/json").GetProperty("schema");
            }

            var properties = Schema("plain").GetProperty("properties");
            Assert.Equal(EnvelopeFields, properties.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
            Assert.Equal(Schema("raw").GetProperty("$ref").GetString(), properties.GetProperty("data").GetProperty("$ref").GetString());
            Assert.True(Schema("validate").TryGetProperty("$ref", out _));
        }
    }

    private static async Task AssertEnvelopeAsync(HttpClient client, string path, int statusCode, int code,
        JsonValueKind dataKind = JsonValueKind.Null)
    {
        using (var response = await client.PostAsync("/api/envelope-probe/" + path, null))
        using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            var root = document.RootElement;
            Assert.Equal(statusCode, (int)response.StatusCode);
            Assert.Equal(EnvelopeFields, root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
            Assert.Equal(code, root.GetProperty("code").GetInt32());
            Assert.Equal(dataKind, root.GetProperty("data").ValueKind);
            Assert.DoesNotContain("private", root.GetRawText());
        }
    }

    private static Task<IHost> StartHostAsync(string hostName = "Client")
    {
        return new HostBuilder().ConfigureWebHost(webBuilder =>
        {
            webBuilder.UseEnvironment(Environments.Production);
            webBuilder.UseTestServer();
            webBuilder.ConfigureServices(services =>
            {
                var controllers = hostName switch
                {
                    "Web" => services.AddAdminControllers(),
                    "Client" => services.AddHostControllers(options => options.Filters.Add<PenaltyLoginBlockedExceptionFilter>()),
                    "Hub" => services.AddHostControllers(),
                    _ => throw new ArgumentOutOfRangeException(nameof(hostName))
                };
                controllers.AddApplicationPart(typeof(ClientApiEnvelopeProbeController).Assembly);
                services.AddHostSwaggerGen(options => options.DocInclusionPredicate((_, description) =>
                    description.RelativePath?.StartsWith("api/envelope-probe/", StringComparison.Ordinal) == true));
            });
            webBuilder.Configure(app =>
            {
                app.UseMiddleware<UnhandledExceptionMiddleware>();
                app.UseHostSwaggerUi();
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
            });
        }).StartAsync();
    }
}
