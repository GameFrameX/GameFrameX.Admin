using GameFrameX.Core.Localization.Errors;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Core.Filter;

/// <summary>统一模型校验错误码与本地化文案，Client 与 Hub 附带字段错误。</summary>
public static class ModelStateErrorResponseFactory
{
    public static IActionResult Create(ActionContext context, bool includeFieldErrors)
    {
        var message = ErrorLocalizer.Localize(CommonErrorCode.ParameterValidationFailed);
        var result = HttpJsonResultData<object>.Error((int)CommonErrorCode.ParameterValidationFailed, message);
        if (!includeFieldErrors)
        {
            return new JsonResult(result) { StatusCode = StatusCodes.Status400BadRequest };
        }

        result.Extras = context.ModelState
            .Where(item => item.Value?.Errors.Count > 0)
            .ToDictionary(item => item.Key, item => Enumerable.Repeat(message, item.Value!.Errors.Count).ToArray());
        return new ObjectResult(result) { StatusCode = StatusCodes.Status400BadRequest };
    }
}
