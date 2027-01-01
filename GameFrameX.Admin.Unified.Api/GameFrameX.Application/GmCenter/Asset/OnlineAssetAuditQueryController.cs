using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Asset.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Asset;

public sealed class OnlineAssetAuditQueryController : BaseController
{
    private readonly OnlineAssetAuditQueryService _service;

    public OnlineAssetAuditQueryController(OnlineAssetAuditQueryService service)
    {
        _service = service;
    }

    /// <summary>资产审计分页查询：操作者 / 命令类型 / 目标玩家 / 时间窗过滤，游标翻页往返透传 Online。</summary>
    /// <param name="input">作用域（必填）+ 操作者/玩家/命令类型/时间窗过滤 + 游标。</param>
    [HttpPost]
    [DisplayName("资产审计分页查询")]
    [ApplicationReadAction]
    public Task<OnlineAssetAuditPageResponse> PageAsync([FromBody] PageOnlineAssetAuditRequest input)
    {
        return _service.PageAsync(input);
    }
}
