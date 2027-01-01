using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Console.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Console;

public sealed class OnlineControlledCommandController : BaseController
{
    private readonly OnlineControlledCommandService _service;

    public OnlineControlledCommandController(OnlineControlledCommandService service)
    {
        _service = service;
    }

    /// <summary>
    /// 执行受控操作命令（高危端点）：四值命令路由 + 目标/方向校验 + 双人复核字段必填。
    ///
    /// 幂等语义（vault: / vault: .5）：每次调用按
    /// M:GameFrameX.Application.GmCenter.Console.OnlineControlledCommandService.BuildIdempotencyKey(System.String,System.Nullable{GameFrameX.Application.GmCenter.Console.Dto.ControlledCommandDirection},System.String,System.Int64) 规则派生 Online IdempotencyKey 下发——同一（命令, 方向, 目标, 区服）
    /// 组合的重复调用携带相同幂等键，Online 侧按契约返回首次执行结果，不产生第二次副作用；
    /// 因此网络重试 / 运营重复点击天然安全，失败可直接重试。
    /// </summary>
    /// <param name="input">作用域（必填）+ 命令（严格四值）+ 目标标识 + 方向（开关型命令）+ 原因 + 复核人（均必填项见 DTO 注释）。</param>
    [HttpPost]
    [DisplayName("执行Online受控操作命令")]
    public Task<OnlineControlledCommandAckResponse> ExecuteAsync([FromBody] OnlineControlledCommandRequest input)
    {
        return _service.ExecuteAsync(input);
    }
}
