using GameFrameX.Core.Localization.Errors;
using System.Text.Json;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Filter;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Core.Tests.Provider;

/// <summary>
/// Admin 统一错误响应数字码契约最小测试（立项； / 切换统一数字错误码出站）。
/// </summary>
public class AdminResultProviderErrorCodeTests
{
    [Fact]
    public void BusinessException_EnumConstructor_ExposesNumericCode()
    {
        var exception = BusinessError.Oh(SystemUserErrorCode.NotLoggedIn).StatusCode(401);

        Assert.Equal(401, exception.HttpStatusCode);
        Assert.Equal(30000006, exception.Code);
        Assert.Equal(SystemUserErrorCode.NotLoggedIn, exception.ErrorCode);
    }

    [Fact]
    public void BusinessErrors_RequireEnumAndCannotOverrideMessage()
    {
        var method = Assert.Single(typeof(BusinessError).GetMethods(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.Static));
        Assert.Equal(nameof(BusinessError.Oh), method.Name);
        Assert.Equal(typeof(global::System.Enum), Assert.Single(method.GetParameters()).ParameterType);
        var constructor = Assert.Single(typeof(BusinessException).GetConstructors());
        Assert.Equal(typeof(global::System.Enum), constructor.GetParameters()[0].ParameterType);
        Assert.DoesNotContain(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(string));
    }

    [Theory]
    [InlineData(400, (int)CommonErrorCode.RecordNotFound)]
    [InlineData(401, (int)AuthErrorCode.TokenExpired)]
    [InlineData(500, (int)SystemErrorCode.InnerError)]
    public async Task ExceptionFilter_SeparatesStatusAndCode_AndHidesDiagnostics(int status, int code)
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var context = new ExceptionContext(action, new List<IFilterMetadata>())
        {
            Exception = status switch
            {
                400 => BusinessError.Oh(CommonErrorCode.RecordNotFound),
                401 => BusinessError.Oh(AuthErrorCode.TokenExpired).StatusCode(401),
                _ => new InvalidOperationException("private diagnostic")
            }
        };
        await new ResponseExceptionFilter().OnExceptionAsync(context);
        var json = Assert.IsType<JsonResult>(context.Result);
        Assert.Equal(status, json.StatusCode);
        var result = Assert.IsType<HttpJsonResultData<object>>(json.Value);
        Assert.Equal(code, result.Code);
        Assert.Equal(ErrorLocalizer.Localize(code), result.Message);
        Assert.Null(result.ErrorCode);
        Assert.True(context.ExceptionHandled);
    }

    [Fact]
    public void HttpJsonResultData_ErrorCode_SerializesAsCamelCaseField()
    {
        var result = new HttpJsonResultData<object>
        {
            Code = 409,
            Message = "版本冲突",
            ErrorCode = "CONCURRENCY.CONFLICT",
            Data = null!
        };

        var json = JsonSerializer.Serialize(result);

        Assert.Contains("\"errorCode\":\"CONCURRENCY.CONFLICT\"", json);
        Assert.Contains("\"code\":409", json);

        var roundTripped = JsonSerializer.Deserialize<HttpJsonResultData<object>>(json);
        Assert.NotNull(roundTripped);
        Assert.Equal("CONCURRENCY.CONFLICT", roundTripped!.ErrorCode);
        Assert.Equal(409, roundTripped.Code);
    }

    [Fact]
    public void Foundation_ProducesSuccessEnvelopeWithZeroCode()
    {
        var result = HttpJsonResultData<object>.Success(new SampleResponse { Name = "ok" });

        Assert.Equal(0, result.Code);
        Assert.Equal(string.Empty, result.Message);
        Assert.IsType<SampleResponse>(result.Data);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task OnActionExecutionAsync_WrappedObjectResult_UpdatesDeclaredType()
    {
        var filter = new ResponseEnvelopeFilter();
        var objectResult = new ObjectResult(new SampleResponse { Name = "ok" })
        {
            DeclaredType = typeof(SampleResponse)
        };
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var filters = new List<IFilterMetadata>();
        var executingContext = new ActionExecutingContext(actionContext, filters, new Dictionary<string, object?>(), new object());
        ActionExecutionDelegate next = () => Task.FromResult(new ActionExecutedContext(actionContext, filters, new object())
        {
            Result = objectResult
        });

        await filter.OnActionExecutionAsync(executingContext, next);

        var value = Assert.IsType<HttpJsonResultData<object>>(objectResult.Value);
        Assert.Equal(typeof(HttpJsonResultData<object>), objectResult.DeclaredType);
        Assert.Equal(StatusCodes.Status200OK, objectResult.StatusCode);
        Assert.Equal(0, value.Code);
        Assert.IsType<SampleResponse>(value.Data);
    }

    /// <summary>
    /// action 已显式返回统一信封时必须透传，防止双重包装（双重信封根因的回归防护）。
    /// </summary>
    [Fact]
    public async Task OnActionExecutionAsync_ExplicitHttpJsonResult_PassesThroughWithoutWrapping()
    {
        var filter = new ResponseEnvelopeFilter();
        var envelope = HttpJsonResultData<SampleResponse>.Success(new SampleResponse { Name = "ok" });
        var objectResult = new ObjectResult(envelope)
        {
            DeclaredType = typeof(HttpJsonResultData<SampleResponse>)
        };
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var filters = new List<IFilterMetadata>();
        var executingContext = new ActionExecutingContext(actionContext, filters, new Dictionary<string, object?>(), new object());
        ActionExecutionDelegate next = () => Task.FromResult(new ActionExecutedContext(actionContext, filters, new object())
        {
            Result = objectResult
        });

        await filter.OnActionExecutionAsync(executingContext, next);

        Assert.Same(envelope, objectResult.Value);
        Assert.Equal(typeof(HttpJsonResultData<SampleResponse>), objectResult.DeclaredType);
    }

    private sealed class SampleResponse
    {
        public string Name { get; set; } = string.Empty;
    }
}