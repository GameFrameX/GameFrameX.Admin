using System.Text.Json;
using GameFrameX.Core.Localization.Errors;

namespace GameFrameX.Client.Api.Services;

/// <summary>
/// Client.Api 最小 API 的统一信封出口。登录、角色和玩家订单入口独立于 MVC（避免请求/响应正文审计记录凭证），
/// 在此显式写出 Foundation <see cref="HttpJsonResultData{T}"/>，与 MVC action 的线缆形态一致：
/// { code, message, data, trackId, errorCode, type, time, extras }。
/// </summary>
internal static class ClientApiEnvelope
{
    /// <summary>
    /// 写出已有信封，HTTP 200。业务失败（code != 0）同样经此返回，由调用方按 code 判断。
    /// </summary>
    public static IResult Json<T>(HttpJsonResultData<T> result)
    {
        return Results.Json(result, JsonSerializerOptions.Default);
    }

    /// <summary>
    /// 成功信封：code = 0，data 为业务载荷。
    /// </summary>
    public static IResult Success<T>(T data)
    {
        return Json(HttpJsonResultData<T>.Success(data));
    }

    /// <summary>
    /// 失败信封：保留入口原有的 HTTP 状态码，code 取模块错误码枚举，message 按请求语言本地化，data 为 null。
    /// </summary>
    public static IResult Rejected(int statusCode, global::System.Enum code)
    {
        return Results.Json(HttpJsonResultData<BaseOperationAckResponse>.Error(Convert.ToInt32(code, global::System.Globalization.CultureInfo.InvariantCulture), ErrorLocalizer.Localize(code)),
            JsonSerializerOptions.Default, statusCode: statusCode);
    }

    /// <summary>
    /// 400：请求参数不满足契约。
    /// </summary>
    public static IResult BadRequest()
    {
        return Rejected(StatusCodes.Status400BadRequest, CommonErrorCode.ParameterValidationFailed);
    }

    /// <summary>
    /// 401：凭证或会话无法通过认证。
    /// </summary>
    public static IResult Unauthorized()
    {
        return Rejected(StatusCodes.Status401Unauthorized, AuthErrorCode.Unauthorized);
    }

    /// <summary>
    /// 403：身份与目标应用、渠道、角色或支付会话不匹配。
    /// </summary>
    public static IResult Forbidden()
    {
        return Rejected(StatusCodes.Status403Forbidden, AuthErrorCode.AuthorizeInvalid);
    }

    /// <summary>
    /// 404：目标记录不存在或对调用方不可见。
    /// </summary>
    public static IResult NotFound()
    {
        return Rejected(StatusCodes.Status404NotFound, CommonErrorCode.NotFound);
    }

    /// <summary>
    /// 503：依赖未配置、不可用或上游异常；不回传异常原文。
    /// </summary>
    public static IResult Unavailable()
    {
        return Rejected(StatusCodes.Status503ServiceUnavailable, SystemErrorCode.InnerError);
    }
}
