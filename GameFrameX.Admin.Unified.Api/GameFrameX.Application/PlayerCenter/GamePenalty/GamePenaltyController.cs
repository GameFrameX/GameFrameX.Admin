using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.Social.Dto;
using GameFrameX.Application.PlayerCenter.GamePenalty.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.PlayerCenter.GamePenalty;

public sealed class GamePenaltyController : BaseController
{
    private readonly GamePenaltyService _service;

    public GamePenaltyController(GamePenaltyService service)
    {
        _service = service;
    }

    /// <summary>新增处罚。审计字段服务端强制。</summary>
    [HttpPost]
    [DisplayName("新增玩家处罚")]
    public Task<GamePenaltyResponse> AddAsync([FromBody] AddGamePenaltyEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>撤销生效中处罚。仅 Active 可撤销；写撤销审计三元组。Enforcement 直读库无缓存，撤销后即时生效。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("撤销玩家处罚")]
    public Task RevokeAsync([FromBody] RevokeGamePenaltyEntityRequest input)
    {
        return _service.RevokeAsync(input);
    }

    /// <summary>
    /// 把生效中处罚同步到 Online 运行时（手动补发联动；Add/Revoke 语义不变）。联动命令按 ActionType 服务端推导，
    /// 经 GameFrameX.Application.GmCenter.Social.OnlinePenaltyLinkCommandService 唯一入口下发——事实源先行、联动可重试（同 IdempotencyKey 重试幂等）。
    /// </summary>
    /// <param name="input">处罚 Id（必须生效中）。</param>
    [HttpPost]
    [DisplayName("同步Online运行时")]
    public Task<OnlinePenaltyLinkResponse> SyncOnlineRuntimeAsync([FromBody] SyncOnlineRuntimeGamePenaltyRequest input)
    {
        return _service.SyncOnlineRuntimeAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGamePenaltyEntityRequest input)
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
    public Task<SqlSugarPagedList<GamePenaltyResponse>> PageAsync([FromBody] PageGamePenaltyEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GamePenaltyResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
