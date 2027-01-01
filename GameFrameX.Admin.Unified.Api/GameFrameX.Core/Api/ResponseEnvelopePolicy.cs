using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Api;

/// <summary>三个宿主的运行时与 OpenAPI 共用的响应包装规则。</summary>
public static class ResponseEnvelopePolicy
{
    public static bool ShouldSkip(IEnumerable<object> metadata)
    {
        return metadata.Any(item => item is NonUnifyAttribute or NonActionAttribute);
    }

    /// <summary>显式协议结果、文件流以及已包装的返回类型由动作自行控制。</summary>
    public static bool HasExplicitResponse(Type returnType)
    {
        if (returnType.IsGenericType &&
            (returnType.GetGenericTypeDefinition() == typeof(Task<>) ||
             returnType.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        {
            returnType = returnType.GetGenericArguments()[0];
        }

        return IsEnvelope(returnType) || typeof(IResult).IsAssignableFrom(returnType) ||
               typeof(IActionResult).IsAssignableFrom(returnType) || typeof(Stream).IsAssignableFrom(returnType);
    }

    public static bool CanHaveSuccessBody(int statusCode)
    {
        return statusCode is >= 200 and < 300 and not 204 and not 205;
    }

    public static bool IsEnvelope(Type? responseType)
    {
        return typeof(IHttpJsonResult).IsAssignableFrom(responseType);
    }
}
