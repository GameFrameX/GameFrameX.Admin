using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.LiveOps.PlayerSegment.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.GmCenter.LiveOps.PlayerSegment;

public sealed class GameOnlinePlayerSegmentController : BaseController
{
    private readonly GameOnlinePlayerSegmentService _service;

    public GameOnlinePlayerSegmentController(GameOnlinePlayerSegmentService service)
    {
        _service = service;
    }

    /// <summary>删除：已被灰度版本行引用（任一状态）的分群不可删除——版本行是不可变审计历史，引用悬空会破坏回溯。</summary>
    [HttpPost]
    [DisplayName("删除玩家分群")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>
    /// 分群同步 Online：定义快照经统一下发入口（syncPlayerSegment 通道）送达 Online，Online 分配分群标识回写本行。
    ///
    /// 成功置 Synced 并回写回执；失败（含 Online 非 0 协议码镜像异常）置 Failed 落库可见后原样抛出，可重试。
    /// </summary>
    [HttpPost]
    [DisplayName("同步分群到Online")]
    public Task<SyncPlayerSegmentOnlineResponse> SyncOnlineAsync([FromBody] SyncPlayerSegmentOnlineRequest input)
    {
        return _service.SyncOnlineAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameOnlinePlayerSegmentResponse> AddAsync([FromBody] AddGameOnlinePlayerSegmentRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameOnlinePlayerSegmentRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameOnlinePlayerSegmentResponse>> PageAsync([FromBody] PageGameOnlinePlayerSegmentRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameOnlinePlayerSegmentResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
