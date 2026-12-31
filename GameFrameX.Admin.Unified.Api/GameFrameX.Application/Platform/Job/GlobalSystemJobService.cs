using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application;
using GameFrameX.Application.Platform.Job.Dto;

namespace GameFrameX.Application.Platform.Job;

/// <summary>平台调度诊断与应用任务独立，只有显式 Platform 作业及同范围触发器可见。</summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 321)]
public sealed class GlobalSystemJobService : IAdminApiController
{
    private readonly ISqlSugarClient _database;

    public GlobalSystemJobService(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <summary>平台任务的检索和总数均在明确归属内计算。</summary>
    [DisplayName("查询平台作业")]
    [HttpPost("page")]
    [ApiDescriptionSettings(Name = "Page")]
    public async Task<SqlSugarPagedList<JobResponse>> PageAsync(PageJobRequest input)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalSystemJob/page");
        var page = await _database.Queryable<SystemJobDetailEntity>()
            .Where(job => job.JobScope == "Platform" && job.ApplicationId == null && job.IsDeleted == false)
            .WhereIF(!string.IsNullOrWhiteSpace(input.JobId), job => job.JobId.Contains(input.JobId!))
            .WhereIF(!string.IsNullOrWhiteSpace(input.Description), job => job.Description!.Contains(input.Description!))
            .Select(job => new JobResponse { JobDetail = job }).ToPagedListAsync(input.Page, input.PageSize);
        var ids = page.Items.Select(row => row.JobDetail.JobId).Distinct().ToArray();
        if (ids.Length == 0) return page;
        var triggers = await PlatformTriggers().Where(trigger => ids.Contains(trigger.JobId)).ToListAsync();
        var byJob = triggers.ToLookup(trigger => trigger.JobId);
        foreach (var row in page.Items) row.JobTriggers = byJob[row.JobDetail.JobId].ToList();
        return page;
    }

    /// <summary>平台触发器必须有同范围父任务，孤儿及未知归属记录不可读。</summary>
    [DisplayName("查询平台作业触发器")]
    [HttpGet("jobTriggerList")]
    [ApiDescriptionSettings(Name = "JobTriggerList")]
    public async Task<List<SystemJobTriggerResponse>> JobTriggerListAsync([FromQuery] JobDetailRequest input)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalSystemJob/jobTriggerList", "GET");
        return await PlatformTriggers()
            .WhereIF(!string.IsNullOrWhiteSpace(input.JobId), trigger => trigger.JobId == input.JobId)
            .Select<SystemJobTriggerResponse>().ToListAsync();
    }

    /// <summary>平台触发器继承明确的平台父作业。存在非平台同名父行时，其触发器归属不唯一。</summary>
    private ISugarQueryable<SystemJobTriggerEntity> PlatformTriggers()
    {
        return _database.Queryable<SystemJobTriggerEntity>().Where(trigger => trigger.IsDeleted == false
                                                                              && SqlFunc.Subqueryable<SystemJobDetailEntity>().Where(job => job.JobId == trigger.JobId
                                                                                                                                            && job.IsDeleted == false && job.JobScope == "Platform" && job.ApplicationId == null).Any()
                                                                              && !SqlFunc.Subqueryable<SystemJobDetailEntity>().Where(job => job.JobId == trigger.JobId && job.IsDeleted == false
                                                                                                                                                                        && (job.JobScope == null || job.JobScope != "Platform" || job.ApplicationId != null)).Any());
    }
}