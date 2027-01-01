using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Social.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Social;

public sealed class OnlinePenaltyLinkCommandController : BaseController
{
    private readonly OnlinePenaltyLinkCommandService _service;

    public OnlinePenaltyLinkCommandController(OnlinePenaltyLinkCommandService service)
    {
        _service = service;
    }

    /// <summary>执行处罚联动命令（高危端点）：按处罚事实源行推导作用域并下发 Online 命令。</summary>
    /// <param name="input">处罚 Id + 联动命令（Kick / Ban / Mute 三值硬白名单）。</param>
    [HttpPost]
    [DisplayName("执行Online处罚联动命令")]
    public Task<OnlinePenaltyLinkResponse> ExecuteAsync([FromBody] OnlinePenaltyLinkRequest input)
    {
        return _service.ExecuteAsync(input);
    }
}
