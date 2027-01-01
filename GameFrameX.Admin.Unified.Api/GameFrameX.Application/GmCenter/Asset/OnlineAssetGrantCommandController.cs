using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Asset.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Asset;

public sealed class OnlineAssetGrantCommandController : BaseController
{
    private readonly OnlineAssetGrantCommandService _service;

    public OnlineAssetGrantCommandController(OnlineAssetGrantCommandService service)
    {
        _service = service;
    }

    /// <summary>人工发放资产（高危端点）：明细 + 必填理由经 Online Grant API 执行，响应透传 Online 首次结果。</summary>
    /// <param name="input">作用域（必填）+ 目标玩家 + 发放明细 + 理由（必填）+ 可选业务单号。</param>
    [HttpPost]
    [DisplayName("Online资产人工发放")]
    public Task<OnlineAssetGrantAckResponse> GrantAsync([FromBody] OnlineAssetGrantRequest input)
    {
        return _service.GrantAsync(input);
    }

    /// <summary>人工撤销资产（高危端点）：按目标交易 Id 撤销已生效变更，经 Online Grant/Transaction API 执行。</summary>
    /// <param name="input">作用域（必填）+ 目标玩家 + 被撤销交易 Id + 理由（必填）+ 可选业务单号。</param>
    [HttpPost]
    [DisplayName("Online资产人工撤销")]
    public Task<OnlineAssetGrantAckResponse> RevokeAsync([FromBody] OnlineAssetRevokeRequest input)
    {
        return _service.RevokeAsync(input);
    }
}
