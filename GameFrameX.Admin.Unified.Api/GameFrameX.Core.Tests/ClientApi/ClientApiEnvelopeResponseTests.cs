using GameFrameX.Core.Middleware;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Text.Json;
using GameFrameX.Client.Api;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// Client.Api 非业务路径也写统一信封：模型校验 400 与未处理异常 500 不再回 ProblemDetails / 空响应。
/// </summary>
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

    private static Task<IHost> StartHostAsync()
    {
        return new HostBuilder().ConfigureWebHost(webBuilder =>
        {
            webBuilder.UseEnvironment(Environments.Production);
            webBuilder.UseTestServer();
            webBuilder.ConfigureServices(services =>
            {
                services.AddHostControllers().AddApplicationPart(typeof(ClientApiEnvelopeProbeController).Assembly);
                services.AddClientApiEnvelopeResponses();
            });
            webBuilder.Configure(app =>
            {
                app.UseMiddleware<UnhandledExceptionMiddleware>();
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapControllers());
            });
        }).StartAsync();
    }
}

/// <summary>只用于验证非业务路径信封的探针控制器。</summary>
[ApiController]
[Route("api/envelope-probe")]
public sealed class ClientApiEnvelopeProbeController : ControllerBase
{
    [HttpPost("validate")]
    public Task<HttpJsonResultData<BaseOperationAckResponse>> ValidateAsync([FromQuery] [Required] [MinLength(2)] string name)
    {
        return Task.FromResult(HttpJsonResultData<BaseOperationAckResponse>.Success());
    }

    [HttpPost("crash")]
    public Task<HttpJsonResultData<BaseOperationAckResponse>> CrashAsync()
    {
        throw new InvalidOperationException("probe-secret-detail");
    }
}