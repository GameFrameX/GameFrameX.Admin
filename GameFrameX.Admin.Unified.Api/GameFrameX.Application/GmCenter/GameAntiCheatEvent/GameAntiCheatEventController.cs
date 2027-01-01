using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.GameAntiCheatEvent.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.GameAntiCheatEvent;

public sealed class GameAntiCheatEventController : BaseController
{
    private readonly GameAntiCheatEventService _service;

    public GameAntiCheatEventController(GameAntiCheatEventService service)
    {
        _service = service;
    }

    /// <summary>逐次验证事件读取动作，在分页计数前限定当前应用与业务筛选条件。</summary>
    [HttpPost]
    [DisplayName("分页查询反作弊事件")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameAntiCheatEventResponse>> PageAsync([FromBody] PageGameAntiCheatEventRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>逐次验证详情动作；跨应用、未知归属与不存在的事件统一按不存在处理。</summary>
    [HttpGet]
    [DisplayName("查看反作弊事件详情")]
    [ApplicationReadAction]
    public Task<GameAntiCheatEventResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.DetailAsync(input);
    }

    /// <summary>
    /// 反作弊事件上报接入（幂等）。
    ///
    /// &lt;strong&gt;幂等策略&lt;/strong&gt;：统一走 Foundation 协调器 + 事件表即 Store（GameFrameX.Application.GmCenter.GameAntiCheatEvent.AntiCheatEventIdempotencyStore）——
    /// 占位即入账（本站点执行 == 持久化，无外部副作用），并发同键由 `ux_anticheat_idempotency` 唯一索引仲裁，
    /// 输家按 Replay 口径返回既有事件（不重复入账、不抛错）；ManualReviewState 固定为 Pending。
    /// &lt;strong&gt;建议不自动生效&lt;/strong&gt;：SuggestedAction 仅落字段，本方法不创建任何处罚记录；
    /// 处罚创建/撤销属 -C职责，复核通过后的映射由 -D-followup 承接。
    /// </summary>
    [HttpPost]
    [DisplayName("提交反作弊事件")]
    public Task<GameAntiCheatEventResponse> SubmitAsync([FromBody] AddGameAntiCheatEventRequest input)
    {
        return _service.SubmitAsync(input);
    }

    /// <summary>
    /// 人工复核动作。
    ///
    /// &lt;strong&gt;合法状态迁移&lt;/strong&gt;：仅 Pending → Approved/Rejected/Escalated；非 Pending 拒绝重审，目标状态非法拒绝。
    /// &lt;strong&gt;不写处罚表&lt;/strong&gt;：本方法只更新事件自身的复核状态与审计字段；是否据此创建处罚属 -C与 -D-followup。
    /// </summary>
    [HttpPost]
    [DisplayName("审核反作弊事件")]
    public Task ReviewAsync([FromBody] UpdateGameAntiCheatEventReviewRequest input)
    {
        return _service.ReviewAsync(input);
    }
}
