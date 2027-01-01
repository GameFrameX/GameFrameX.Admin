using System.ComponentModel.DataAnnotations;
using GameFrameX.Client.Api.Filter;
using GameFrameX.Core.Api;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>用于验证不同宿主的成功、错误与透传响应。</summary>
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

    [HttpPost("bind")]
    public BaseOperationAckResponse Bind([FromBody] BaseOperationAckResponse input) => input;

    [HttpPost("plain")]
    public BaseOperationAckResponse Plain() => new();

    [HttpPost("empty")]
    public Task EmptyAsync() => Task.CompletedTask;

    [NonUnify]
    [HttpPost("raw")]
    public BaseOperationAckResponse Raw() => new();

    [HttpPost("callback")]
    public IActionResult Callback() => Content("success", "text/plain");

    [HttpPost("file")]
    public FileResult Download() => File(new byte[] { 1, 2, 3 }, "application/octet-stream");

    [HttpPost("session")]
    public IResult Session() => Results.Json(new BaseOperationAckResponse(), statusCode: 202);

    [HttpPost("blocked")]
    public BaseOperationAckResponse Blocked() => throw new PenaltyLoginBlockedException(AccountErrorCode.AccountDisabled);

    [HttpPost("business")]
    public BaseOperationAckResponse Business() => throw BusinessError.Oh(AuthErrorCode.TokenExpired).StatusCode(401);

    [HttpPost("conflict")]
    public BaseOperationAckResponse ConflictVersion() => throw new VersionExceptions("stale");

    [HttpPost("forbidden")]
    public BaseOperationAckResponse Forbidden() => throw new BadHttpRequestException("private", 403);

    [HttpPost("missing")]
    public BaseOperationAckResponse Missing() => throw new BadHttpRequestException("private", 404);
}
