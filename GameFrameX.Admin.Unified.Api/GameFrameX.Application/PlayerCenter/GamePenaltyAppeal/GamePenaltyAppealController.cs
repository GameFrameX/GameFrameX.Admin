using GameFrameX.Core.Service;
using GameFrameX.Application.PlayerCenter.GamePenaltyAppeal.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.PlayerCenter.GamePenaltyAppeal;

public sealed class GamePenaltyAppealController : BaseController
{
    private readonly GamePenaltyAppealService _service;

    public GamePenaltyAppealController(GamePenaltyAppealService service)
    {
        _service = service;
    }

    /// <summary>提交申诉：在已授权应用的处罚父链快照确认内校验生效状态和待审重复（并发新增同一处罚的申诉在提交时冲突重试，重试后复查到重复即拒绝）；Status 服务端强制为 Pending。</summary>
    [HttpPost]
    [DisplayName("新增处罚申诉")]
    public Task<GamePenaltyAppealResponse> AddAsync([FromBody] AddGamePenaltyAppealEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>同事务读取原申诉与已授权应用的处罚父链，以版本条件确认未被并发修改后审核；仅 Pending 可审核。通过时同步撤销关联处罚并写 SourceAppealId，驳回时写 Rejected；审核人和时间取服务端。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("审核处罚申诉")]
    public Task ReviewAsync([FromBody] ReviewGamePenaltyAppealEntityRequest input)
    {
        return _service.ReviewAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGamePenaltyAppealEntityRequest input)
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
    public Task<SqlSugarPagedList<GamePenaltyAppealResponse>> PageAsync([FromBody] PageGamePenaltyAppealEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GamePenaltyAppealResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
