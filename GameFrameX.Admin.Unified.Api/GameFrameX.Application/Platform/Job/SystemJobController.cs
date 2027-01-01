using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Job.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Job;

public sealed class SystemJobController : BaseController
{
    private readonly SystemJobService _service;

    public SystemJobController(SystemJobService service)
    {
        _service = service;
    }

    /// <summary>获取作业分页列表</summary>
    [HttpPost]
    [DisplayName("获取作业分页列表")]
    public Task<SqlSugarPagedList<JobResponse>> PageJobDetailAsync([FromBody] PageJobRequest input)
    {
        return _service.PageJobDetailAsync(input);
    }

    /// <summary>添加作业</summary>
    [HttpPost]
    [DisplayName("添加作业")]
    [MixedScoped]
    public Task AddJobDetailAsync([FromBody] AddJobDetailRequest input)
    {
        return _service.AddJobDetailAsync(input);
    }

    /// <summary>更新作业</summary>
    [HttpPost]
    [DisplayName("更新作业")]
    [MixedScoped]
    public Task UpdateJobDetailAsync([FromBody] UpdateJobDetailRequest input)
    {
        return _service.UpdateJobDetailAsync(input);
    }

    /// <summary>删除作业</summary>
    [HttpPost]
    [DisplayName("删除作业")]
    [MixedScoped]
    public Task DeleteJobDetailAsync([FromBody] DeleteJobDetailRequest input)
    {
        return _service.DeleteJobDetailAsync(input);
    }

    /// <summary>获取触发器列表</summary>
    [ActionName("jobTriggerList")]
    [HttpGet]
    [DisplayName("获取触发器列表")]
    public Task<List<SystemJobTriggerResponse>> GetJobTriggerListAsync([FromQuery] JobDetailRequest input)
    {
        return _service.GetJobTriggerListAsync(input);
    }

    /// <summary>添加触发器</summary>
    [HttpPost]
    [DisplayName("添加触发器")]
    [MixedScoped]
    public Task AddJobTriggerAsync([FromBody] AddJobTriggerRequest input)
    {
        return _service.AddJobTriggerAsync(input);
    }

    /// <summary>更新触发器</summary>
    [HttpPost]
    [DisplayName("更新触发器")]
    [MixedScoped]
    public Task UpdateJobTriggerAsync([FromBody] UpdateJobTriggerRequest input)
    {
        return _service.UpdateJobTriggerAsync(input);
    }

    /// <summary>删除触发器</summary>
    [HttpPost]
    [DisplayName("删除触发器")]
    [MixedScoped]
    public Task DeleteJobTriggerAsync([FromBody] DeleteJobTriggerRequest input)
    {
        return _service.DeleteJobTriggerAsync(input);
    }

    /// <summary>暂停所有作业</summary>
    [HttpPost]
    [DisplayName("暂停所有作业")]
    [MixedScoped]
    public Task PauseAllJobAsync()
    {
        return _service.PauseAllJobAsync();
    }

    /// <summary>启动所有作业</summary>
    [HttpPost]
    [DisplayName("启动所有作业")]
    [MixedScoped]
    public Task StartAllJobAsync()
    {
        return _service.StartAllJobAsync();
    }

    /// <summary>暂停作业</summary>
    [HttpPost]
    [DisplayName("暂停作业")]
    [MixedScoped]
    public Task PauseJobAsync([FromBody] JobDetailRequest input)
    {
        return _service.PauseJobAsync(input);
    }

    /// <summary>启动作业</summary>
    [HttpPost]
    [DisplayName("启动作业")]
    [MixedScoped]
    public Task StartJobAsync([FromBody] JobDetailRequest input)
    {
        return _service.StartJobAsync(input);
    }

    /// <summary>执行作业</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("执行作业")]
    [MixedScoped]
    public Task RunJobAsync([FromBody] JobDetailRequest input)
    {
        return _service.RunJobAsync(input);
    }

    /// <summary>暂停触发器</summary>
    [HttpPost]
    [DisplayName("暂停触发器")]
    [MixedScoped]
    public Task PauseTriggerAsync([FromBody] JobTriggerRequest input)
    {
        return _service.PauseTriggerAsync(input);
    }

    /// <summary>启动触发器</summary>
    [HttpPost]
    [DisplayName("启动触发器")]
    [MixedScoped]
    public Task StartTriggerAsync([FromBody] JobTriggerRequest input)
    {
        return _service.StartTriggerAsync(input);
    }

    /// <summary>强制唤醒作业调度器</summary>
    [HttpPost]
    [DisplayName("强制唤醒作业调度器")]
    [PlatformScoped]
    public void CancelSleep()
    {
        _service.CancelSleep();
    }

    /// <summary>强制触发所有作业持久化</summary>
    [HttpPost]
    [DisplayName("强制触发所有作业持久化")]
    [PlatformScoped]
    public void PersistAll()
    {
        _service.PersistAll();
    }

    /// <summary>获取集群列表</summary>
    [ActionName("jobClusterList")]
    [HttpGet]
    [DisplayName("获取集群列表")]
    [PlatformScoped]
    public Task<List<SystemJobClusterResponse>> GetJobClusterListAsync()
    {
        return _service.GetJobClusterListAsync();
    }
}
