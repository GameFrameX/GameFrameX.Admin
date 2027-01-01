using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Asset.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.Asset;

public sealed class OnlineAssetTransactionQueryController : BaseController
{
    private readonly OnlineAssetTransactionQueryService _service;

    public OnlineAssetTransactionQueryController(OnlineAssetTransactionQueryService service)
    {
        _service = service;
    }

    /// <summary>交易详情查询：按 TransactionId 返回交易/Grant 全字段（变更来源完整可查的 Admin 展示半边）。</summary>
    [HttpGet]
    [DisplayName("资产交易详情查询")]
    [ApplicationReadAction]
    public Task<OnlineAssetTransactionDetailResponse> DetailAsync([FromQuery] OnlineAssetTransactionDetailRequest input)
    {
        return _service.DetailAsync(input);
    }
}
