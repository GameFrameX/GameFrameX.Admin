using GameFrameX.Core.Service;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Export;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

public sealed class GamePlayerOrderController : BaseController
{
    private readonly GamePlayerOrderService _service;

    public GamePlayerOrderController(GamePlayerOrderService service)
    {
        _service = service;
    }

    /// <summary>按当前应用的订单查看权与独立导出权生成受控 Excel 导出文件并持久化文件记录（不提供静态直链）。</summary>
    [HttpPost]
    [DisplayName("导出玩家订单")]
    [NonUnify]
    public Task<IActionResult> ExportAsync([FromBody] DataExportRequest<GamePlayerOrderPageRequest> input)
    {
        return _service.ExportAsync(input);
    }

    /// <summary>详情与列表采用相同的有效区服归属，损坏父链、跨应用与不存在的订单统一隐藏。</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取玩家订单详情")]
    [ApplicationReadAction]
    public Task<GamePlayerOrderDetailResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>独立校验统计动作后，仅汇总当前应用有效区服的订单；区服筛选不扩大应用范围。</summary>
    [HttpPost]
    [DisplayName("独立校验统计动作后，仅汇总当前应用有效区服的订单；区服筛选不扩大应用范围。")]
    [ApplicationReadAction]
    public Task<GamePlayerOrderSummaryResponse> SummaryAsync([FromBody] GamePlayerOrderPageRequest input)
    {
        return _service.SummaryAsync(input);
    }

    /// <summary>
    /// 游戏支付订单人工补发（高风险）。在订单上新建一条独立的补偿意图并立即投递，必须带操作人（当前登录 Admin）：
    /// 独立幂等键 + OperatorId 落账，不改动订单状态、不重复累加角色累充。采购意图在途或重试耗尽时拒绝。
    /// </summary>
    [HttpPost]
    [DisplayName("游戏支付订单人工补发（高风险）。在订单上新建一条独立的补偿意图并立即投递，必须带操作人（当前登录 Admin）：\n独立幂等键 + OperatorId 落账，不改动订单状态、不重复累加角色累充。采购意图在途或重试耗尽时拒绝。")]
    public Task SendAsync([FromBody] GamePlayerOrderSendRequest input)
    {
        return _service.SendAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] GamePlayerOrderUpdateRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除</summary>
    [HttpPost]
    [DisplayName("删除")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GamePlayerOrderDetailResponse>> PageAsync([FromBody] GamePlayerOrderPageRequest input)
    {
        return _service.PageAsync(input);
    }
}
