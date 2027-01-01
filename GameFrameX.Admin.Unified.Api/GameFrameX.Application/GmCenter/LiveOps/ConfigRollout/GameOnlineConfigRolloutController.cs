using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.LiveOps.ConfigRollout.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.LiveOps.ConfigRollout;

public sealed class GameOnlineConfigRolloutController : BaseController
{
    private readonly GameOnlineConfigRolloutService _service;

    public GameOnlineConfigRolloutController(GameOnlineConfigRolloutService service)
    {
        _service = service;
    }

    /// <summary>校验版本读取动作，先由有效父区服限定应用，再按版本条件筛选和分页计数。</summary>
    [HttpPost]
    [DisplayName("分页查询灰度版本行")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameOnlineConfigRolloutResponse>> PageAsync([FromBody] PageGameOnlineConfigRolloutRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>
    /// 灰度发布：校验（Percent 边界 / 来源存在 / 分群已同步）→ 分配 ConfigVersion → 落版本行 → 经单一入口下发 Online → 回写确认版本并替代旧生效行。
    ///
    /// 短事务保存已授权父链及下发占位；远端结果不明保留待核对状态，禁止删除记录后盲重试。
    /// </summary>
    [HttpPost]
    [DisplayName("发布配置灰度版本")]
    public Task<PublishConfigRolloutResponse> PublishAsync([FromBody] PublishConfigRolloutRequest input)
    {
        return _service.PublishAsync(input);
    }

    /// <summary>
    /// 灰度回滚：版本化新下发——目标版本语义（SegmentId/Percent）恢复到新行，新行 TargetVersion 指向目标，经单一入口 rollbackConfigRollout 通道生效。
    ///
    /// 目标版本必须存在于该配置的版本序列（无论当前是否生效——恢复任一历史版本行为均合法）；成功后旧生效行置 RolledBack。
    /// </summary>
    [HttpPost]
    [DisplayName("回滚配置灰度版本")]
    public Task<RollbackConfigRolloutResponse> RollbackAsync([FromBody] RollbackConfigRolloutRequest input)
    {
        return _service.RollbackAsync(input);
    }
}
