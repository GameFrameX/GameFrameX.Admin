using GameFrameX.Core.Service;
using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ServerCenter.GameAreaMerge;

public sealed class GameAreaMergeController : BaseController
{
    private readonly GameAreaMergeService _service;

    public GameAreaMergeController(GameAreaMergeService service)
    {
        _service = service;
    }

    /// <summary>查询合服计划，最新计划优先。</summary>
    [HttpPost]
    [DisplayName("查询合服计划")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameAreaMergePlanResponse>> PageAsync([FromBody] BasePageRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>读取计划与两个阶段的完整报告快照。</summary>
    [HttpGet]
    [DisplayName("合服计划详情")]
    public Task<GameAreaMergePlanResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.DetailAsync(input);
    }

    /// <summary>取消尚未进入执行阶段的合服计划，释放参与区服。</summary>
    [HttpPost]
    [DisplayName("取消合服计划")]
    public Task<GameAreaMergePlanResponse> CancelAsync([FromBody] CancelGameAreaMergePlanRequest input)
    {
        return _service.CancelAsync(input);
    }

    /// <summary>验证区服及占用关系，在目标服生成合服计划。</summary>
    [HttpPost]
    [DisplayName("新建合服计划")]
    public Task<GameAreaMergePlanResponse> AddAsync([FromBody] CreateGameAreaMergePlanRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>仅草稿或失败计划可重新预演；保存报告供复核。</summary>
    [HttpPost]
    [DisplayName("预演合服计划")]
    public Task<GameAreaMergePlanResponse> DryRunAsync([FromBody] BaseIdRequest input)
    {
        return _service.DryRunAsync(input);
    }

    /// <summary>当前登录复核人确认零全局域写入；申请人不得自批。</summary>
    [HttpPost]
    [DisplayName("批准合服计划")]
    public Task<GameAreaMergePlanResponse> ApproveAsync([FromBody] ApproveGameAreaMergePlanRequest input)
    {
        return _service.ApproveAsync(input);
    }

    /// <summary>备份确认后同步执行；成功或幂等回放时原子完成计划与源服退场。</summary>
    [HttpPost]
    [DisplayName("执行合服计划")]
    public Task<GameAreaMergePlanResponse> ExecuteAsync([FromBody] ExecuteGameAreaMergePlanRequest input)
    {
        return _service.ExecuteAsync(input);
    }
}
