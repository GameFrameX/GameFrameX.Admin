using GameFrameX.Core.Service;
using GameFrameX.Application.Dashboard.GameHome.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Dashboard.GameHome;

public sealed class GameHomeController : BaseController
{
    private readonly GameHomeService _service;

    public GameHomeController(GameHomeService service)
    {
        _service = service;
    }

    /// <summary>获取在线玩家信息</summary>
    [HttpPost]
    [DisplayName("获取在线玩家信息")]
    [ApplicationReadAction]
    public Task<HttpJsonResultData<GameHomeOnlineResponse>> GetOnlineAsync()
    {
        return _service.GetOnlineAsync();
    }

    /// <summary>首页运营驾驶舱仅读取当前应用，各订单、玩家与区服卡片分别检查来源模块读取权限。</summary>
    [HttpPost]
    [DisplayName("首页运营驾驶舱聚合读数")]
    [ApplicationReadAction]
    public Task<HttpJsonResultData<GameHomeOverviewResponse>> OverviewAsync()
    {
        return _service.OverviewAsync();
    }

    /// <summary>首页 24h 在线人数时序：最近 24 个整点桶回读采样表，桶内取最后一次采样，缺桶为 null</summary>
    [HttpPost]
    [DisplayName("首页 24h 在线人数时序")]
    [ApplicationReadAction]
    public Task<HttpJsonResultData<GameHomeOnlineTrendResponse>> OnlineTrendAsync()
    {
        return _service.OnlineTrendAsync();
    }
}
