using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Job.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Job;

[PlatformScoped]
public sealed class GlobalSystemJobController : BaseController
{
    private readonly GlobalSystemJobService _service;

    public GlobalSystemJobController(GlobalSystemJobService service)
    {
        _service = service;
    }

    /// <summary>平台任务的检索和总数均在明确归属内计算。</summary>
    [HttpPost]
    [DisplayName("查询平台作业")]
    public Task<SqlSugarPagedList<JobResponse>> PageAsync([FromBody] PageJobRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>平台触发器必须有同范围父任务，孤儿及未知归属记录不可读。</summary>
    [HttpGet]
    [DisplayName("查询平台作业触发器")]
    public Task<List<SystemJobTriggerResponse>> JobTriggerListAsync([FromQuery] JobDetailRequest input)
    {
        return _service.JobTriggerListAsync(input);
    }
}
