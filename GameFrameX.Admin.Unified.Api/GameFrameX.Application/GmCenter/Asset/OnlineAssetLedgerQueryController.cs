using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Asset.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Asset;

public sealed class OnlineAssetLedgerQueryController : BaseController
{
    private readonly OnlineAssetLedgerQueryService _service;

    public OnlineAssetLedgerQueryController(OnlineAssetLedgerQueryService service)
    {
        _service = service;
    }

    /// <summary>资产流水分页查询：玩家 + 货币/道具类型 + 时间窗过滤，游标翻页往返透传 Online。</summary>
    /// <param name="input">作用域（必填）+ 目标玩家 + 资产维度/时间窗过滤 + 游标。</param>
    [HttpPost]
    [DisplayName("资产流水分页查询")]
    [ApplicationReadAction]
    public Task<OnlineAssetLedgerPageResponse> PageAsync([FromBody] PageOnlineAssetLedgerRequest input)
    {
        return _service.PageAsync(input);
    }
}
