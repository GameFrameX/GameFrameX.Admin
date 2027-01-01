using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Api;

/// <summary>管理端运行时与 OpenAPI 共用的响应包装规则。</summary>
public static class ResponseEnvelopePolicy
{
    public static bool ShouldSkip(IEnumerable<object> metadata)
    {
        return metadata.Any(item => item is NonUnifyAttribute or NonActionAttribute);
    }

    public static bool IsEnvelope(Type? responseType)
    {
        return typeof(IHttpJsonResult).IsAssignableFrom(responseType);
    }
}
