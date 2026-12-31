using GameFrameX.Foundation.Http.Normalization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace GameFrameX.Core.Bootstrap;

/// <summary>显式声明的 Foundation 信封与三个宿主的实际输出保持一致。</summary>
public sealed class ResponseEnvelopeSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (typeof(IHttpJsonResult).IsAssignableFrom(context.Type) && schema is OpenApiSchema envelope)
        {
            const string retiredField = "errorCode";
            envelope.Properties?.Remove(retiredField);
            envelope.Required?.Remove(retiredField);
        }
    }
}
