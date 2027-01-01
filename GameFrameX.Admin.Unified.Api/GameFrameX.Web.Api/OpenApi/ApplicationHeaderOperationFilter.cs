using GameFrameX.Web.Api.Authorization;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace GameFrameX.Web.Api.OpenApi;

/// <summary>将目标应用声明为标准 OpenAPI 请求头参数，覆盖文件流等不包装响应的操作。</summary>
public sealed class ApplicationHeaderOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.ApiDescription.ActionDescriptor is not ControllerActionDescriptor action
            || context.ApiDescription.RelativePath?.StartsWith("api/", StringComparison.OrdinalIgnoreCase) != true)
        {
            return;
        }

        var requirement = AdminApiEndpointMetadata.GetAuthorization(action).ApplicationHeader;
        if (requirement == ApplicationHeaderRequirement.None)
        {
            return;
        }

        operation.Parameters ??= new List<IOpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = ApplicationAuthorizationService.ApplicationIdHeaderName,
            In = ParameterLocation.Header,
            Required = requirement == ApplicationHeaderRequirement.Required,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[1-9][0-9]*$" }
        });
    }
}