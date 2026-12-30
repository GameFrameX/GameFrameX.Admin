using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Business;
using GameFrameX.Hub.Api.Middleware;
using Microsoft.AspNetCore.Authorization;
using SqlSugar;

namespace GameFrameX.Hub.Api.Controllers;

/// <summary>机器打包上报由 <see cref="GameAppOpenAccessAuthMiddleware"/> 验签，使用已验证的应用身份。</summary>
[AllowAnonymous]
public class PackageBuildReportController : BaseController
{
    private readonly ApplicationRuntimeResolver _resolver;
    private readonly PackageBuildReportService _reports;

    public PackageBuildReportController(ApplicationRuntimeResolver resolver, PackageBuildReportService reports)
    {
        _resolver = resolver;
        _reports = reports;
    }

    /// <summary>打包上报（资源包 / 整包）。</summary>
    [HttpPost]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> Report([FromBody] PackageBuildReportRequest input)
    {
        var applicationId = await _resolver.RequireAsync(HttpContext);
        try
        {
            return await _reports.ReportAsync(applicationId, input)
                ? HttpJsonResultData<BaseOperationAckResponse>.Success()
                : HttpJsonResultData<BaseOperationAckResponse>.Error((int)ProtocolErrorCode.ReportTypeInvalid, ErrorLocalizer.Localize(ProtocolErrorCode.ReportTypeInvalid));
        }
        catch (Exception exception) when (exception is not VersionExceptions and not BadHttpRequestException)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<PackageBuildReportController>>().LogError(exception, "打包上报失败");
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
        }
    }
}
