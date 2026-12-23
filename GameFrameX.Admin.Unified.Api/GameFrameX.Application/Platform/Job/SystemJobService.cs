using GameFrameX.Core.Authorization;
using System.Reflection;
using System.Text.RegularExpressions;
using GameFrameX.Application.Platform.Job.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.User;

namespace GameFrameX.Application.Platform.Job;

/// <summary>
/// 系统作业任务服务
/// </summary>
[ApiDescriptionSettings(Order = 320)]
public class SystemJobService : IAdminApiController
{
    private readonly SqlSugarRepository<SystemJobDetailEntity> _systemJobDetailRepository;
    private readonly SqlSugarRepository<SystemJobTriggerEntity> _systemJobTriggerRepository;
    private readonly SqlSugarRepository<SystemJobClusterEntity> _systemJobClusterRepository;
    private static readonly string JobAssemblyName = typeof(GameTimeJobDispatchJob).Assembly.GetName().Name!;
    private static readonly string TimeDispatcherTypeName = typeof(GameTimeJobDispatchJob).FullName!;
    private static readonly string HomeSamplerTypeName = typeof(GameHomeOnlineSampleJob).FullName!;
    private readonly ISchedulerFactory _schedulerFactory;

    public SystemJobService(SqlSugarRepository<SystemJobDetailEntity> systemJobDetailRepository,
        SqlSugarRepository<SystemJobTriggerEntity> systemJobTriggerRepository,
        SqlSugarRepository<SystemJobClusterEntity> systemJobClusterRepository,
        ISchedulerFactory schedulerFactory)
    {
        _systemJobDetailRepository = systemJobDetailRepository;
        _systemJobTriggerRepository = systemJobTriggerRepository;
        _systemJobClusterRepository = systemJobClusterRepository;
        _schedulerFactory = schedulerFactory;
    }

    /// <summary>
    /// 获取作业分页列表
    /// </summary>
    [DisplayName("获取作业分页列表")]
    [ApiDescriptionSettings(Name = "PageJobDetail")]
    public async Task<SqlSugarPagedList<JobResponse>> PageJobDetailAsync(PageJobRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_systemJobDetailRepository.Context, "api/systemJob/pageJobDetail");
        var jobId = input.JobId?.Trim() ?? string.Empty;
        var description = input.Description?.Trim() ?? string.Empty;
        var jobDetails = await _systemJobDetailRepository.AsQueryable()
                                                  .Where(job => job.JobScope == "Application" && job.ApplicationId == applicationId && job.IsDeleted == false)
                                                  .WhereIF(!string.IsNullOrWhiteSpace(jobId), u => u.JobId.Contains(jobId))
                                                  .WhereIF(!string.IsNullOrWhiteSpace(description), u => (u.Description ?? string.Empty).Contains(description))
                                                  .Select(d => new JobResponse
                                                  {
                                                      JobDetail = d,
                                                  }).ToPagedListAsync(input.Page, input.PageSize);
        await _systemJobDetailRepository.AsSugarClient().ThenMapperAsync(jobDetails.Items, async u =>
        {
            u.JobTriggers = await VisibleTriggers(applicationId).Where(trigger => trigger.JobId == u.JobDetail.JobId).ToListAsync();
        });

        // 提取中括号里面的参数值
        var rgx = new Regex(@"(?i)(?<=\[)(.*)(?=\])");
        foreach (var job in jobDetails.Items)
        {
            foreach (var jobTrigger in job.JobTriggers)
            {
                jobTrigger.Args = rgx.Match(jobTrigger.Args ?? "").Value;
            }
        }

        return jobDetails;
    }

    /// <summary>
    /// 添加作业
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "AddJobDetail")]
    [HttpPost]
    [DisplayName("添加作业")]
    [MixedScoped]
    public async Task AddJobDetailAsync(AddJobDetailRequest input)
    {
        RequirePlatformScheduler();
        if (input.CreateType != JobCreateTypeEnum.BuiltIn || !string.IsNullOrWhiteSpace(input.ScriptCode))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        var jobType = PlatformJobTypes.Resolve(input.JobType, input.AssemblyName)
                      ?? throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        if (await _systemJobDetailRepository.IsAnyAsync(u => u.JobId == input.JobId && u.Id != input.Id))
            { throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists); }

        var detail = input.Adapt<SystemJobDetailEntity>();
        detail.JobScope = "Platform";
        detail.ApplicationId = null;
        await _systemJobDetailRepository.InsertAsync(detail);
        _schedulerFactory.AddJob(JobBuilder.Create(jobType).LoadFrom(detail).SetJobType(jobType));

        // 延迟一下等待持久化写入，再执行其他字段的更新
        await Task.Delay(500);
        await _systemJobDetailRepository.AsUpdateable()
                                 .SetColumns(u => new SystemJobDetailEntity { CreateType = input.CreateType, ScriptCode = input.ScriptCode, })
                                 .Where(u => u.JobId == input.JobId).ExecuteCommandAsync();
    }

    /// <summary>
    /// 更新作业
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "UpdateJobDetail")]
    [HttpPost]
    [DisplayName("更新作业")]
    [MixedScoped]
    public async Task UpdateJobDetailAsync(UpdateJobDetailRequest input)
    {
        var authorizedJob = await RequireJobMutationAsync(input.JobId, "updateJobDetail");
        if (authorizedJob.Id != input.Id)
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        if (authorizedJob.JobScope == "Application")
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        if (input.CreateType != JobCreateTypeEnum.BuiltIn || !string.IsNullOrWhiteSpace(input.ScriptCode))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        var jobType = PlatformJobTypes.Resolve(input.JobType, input.AssemblyName)
                      ?? throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        var scheduler = _schedulerFactory.GetJob(authorizedJob.JobId);
        input.Adapt(authorizedJob);
        authorizedJob.JobScope = "Platform";
        authorizedJob.ApplicationId = null;
        if (scheduler != null)
            { await scheduler.UpdateDetailAsync(JobBuilder.Create(jobType).LoadFrom(authorizedJob).SetJobType(jobType)); }
        await _systemJobDetailRepository.UpdateAsync(authorizedJob);
    }

    /// <summary>
    /// 删除作业
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "DeleteJobDetail")]
    [HttpPost]
    [DisplayName("删除作业")]
    [MixedScoped]
    public async Task DeleteJobDetailAsync(DeleteJobDetailRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "deleteJobDetail");
        _schedulerFactory.RemoveJob(input.JobId);

        // 如果 _schedulerFactory 中不存在 JodId，则无法触发持久化，下面的代码确保作业和触发器能被删除
        await _systemJobDetailRepository.DeleteAsync(u => u.JobId == input.JobId);
        await _systemJobTriggerRepository.DeleteAsync(u => u.JobId == input.JobId);
    }

    /// <summary>
    /// 获取触发器列表
    /// </summary>
    [DisplayName("获取触发器列表")]
    [ApiDescriptionSettings(Name = "GetJobTriggerList")]
    public async Task<List<SystemJobTriggerResponse>> GetJobTriggerListAsync([FromQuery] JobDetailRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_systemJobDetailRepository.Context, "api/systemJob/jobTriggerList", "GET");
        return await VisibleTriggers(applicationId)
                                         .WhereIF(!string.IsNullOrWhiteSpace(input.JobId), u => u.JobId == input.JobId)
                                         .Select<SystemJobTriggerResponse>()
                                         .ToListAsync();
    }

    /// <summary>
    /// 添加触发器
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "AddJobTrigger")]
    [HttpPost]
    [DisplayName("添加触发器")]
    [MixedScoped]
    public async Task AddJobTriggerAsync(AddJobTriggerRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "addJobTrigger");
        var isExist = await _systemJobTriggerRepository.IsAnyAsync(u => u.JobId == input.JobId && u.TriggerId == input.TriggerId);
        if (isExist)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }

        var jobTrigger = input.Adapt<SystemJobTriggerEntity>();
        jobTrigger.Id = 0;
        jobTrigger.Args = "[" + jobTrigger.Args + "]";

        var scheduler = _schedulerFactory.GetJob(input.JobId);
        if (scheduler != null)
        {
            await scheduler.AddTriggerAsync(Triggers.Create(input.AssemblyName, input.TriggerType).LoadFrom(jobTrigger));
        }
    }

    /// <summary>
    /// 更新触发器
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "UpdateJobTrigger")]
    [HttpPost]
    [DisplayName("更新触发器")]
    [MixedScoped]
    public async Task UpdateJobTriggerAsync(UpdateJobTriggerRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "updateJobTrigger");
        if (!await _systemJobTriggerRepository.IsAnyAsync(row => row.Id == input.Id && row.JobId == input.JobId && row.TriggerId == input.TriggerId))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var isExist = await _systemJobTriggerRepository.IsAnyAsync(u => u.JobId == input.JobId && u.TriggerId == input.TriggerId && u.Id != input.Id);
        if (isExist)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordAlreadyExists);
        }

        var jobTrigger = input.Adapt<SystemJobTriggerEntity>();
        jobTrigger.Args = "[" + jobTrigger.Args + "]";

        var scheduler = _schedulerFactory.GetJob(input.JobId);
        if (scheduler != null)
        {
            await scheduler.UpdateTriggerAsync(Triggers.Create(input.AssemblyName, input.TriggerType).LoadFrom(jobTrigger));
        }
    }

    /// <summary>
    /// 删除触发器
    /// </summary>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "DeleteJobTrigger")]
    [HttpPost]
    [DisplayName("删除触发器")]
    [MixedScoped]
    public async Task DeleteJobTriggerAsync(DeleteJobTriggerRequest input)
    {
        await RequireTriggerMutationAsync(input.JobId, input.TriggerId, "deleteJobTrigger");
        var scheduler = _schedulerFactory.GetJob(input.JobId);
        if (scheduler != null)
        {
            await scheduler.RemoveTriggerAsync(input.TriggerId);
        }

        // 如果 _schedulerFactory 中不存在 JodId，则无法触发持久化，下行代码确保触发器能被删除
        await _systemJobTriggerRepository.DeleteAsync(u => u.JobId == input.JobId && u.TriggerId == input.TriggerId);
    }

    /// <summary>
    /// 暂停所有作业
    /// </summary>
    /// <returns></returns>
    [DisplayName("暂停所有作业")]
    [ApiDescriptionSettings(Name = "PauseAllJob")]
    [MixedScoped]
    public async Task PauseAllJobAsync()
    {
        var jobs = await RequireScopedJobsAsync("pauseAllJob");
        foreach (var job in jobs) { _schedulerFactory.GetJob(job.JobId)?.Pause(); }
    }

    /// <summary>
    /// 启动所有作业
    /// </summary>
    /// <returns></returns>
    [DisplayName("启动所有作业")]
    [ApiDescriptionSettings(Name = "StartAllJob")]
    [MixedScoped]
    public async Task StartAllJobAsync()
    {
        var jobs = await RequireScopedJobsAsync("startAllJob");
        foreach (var job in jobs) { _schedulerFactory.GetJob(job.JobId)?.Start(); }
    }

    /// <summary>
    /// 暂停作业
    /// </summary>
    [DisplayName("暂停作业")]
    [ApiDescriptionSettings(Name = "PauseJob")]
    [MixedScoped]
    public async Task PauseJobAsync(JobDetailRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "pauseJob");
        var scheduler = _schedulerFactory.GetJob(input.JobId);
        scheduler?.Pause();
    }

    /// <summary>
    /// 启动作业
    /// </summary>
    [DisplayName("启动作业")]
    [ApiDescriptionSettings(Name = "StartJob")]
    [MixedScoped]
    public async Task StartJobAsync(JobDetailRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "startJob");
        var scheduler = _schedulerFactory.GetJob(input.JobId);
        scheduler?.Start();
    }

    /// <summary>
    /// 执行作业
    /// </summary>
    /// <param name="input"></param>
    [DisplayName("执行作业")]
    [ApiDescriptionSettings(Name = "RunJob")]
    [MixedScoped]
    public async Task RunJobAsync(JobDetailRequest input)
    {
        await RequireJobMutationAsync(input.JobId, "runJob");
        if (await _schedulerFactory.TryRunJobAsync(input.JobId) != ScheduleResult.Succeed)
        {
            throw BusinessError.Oh(JobErrorCode.JobExecutionFailed);
        }
    }

    /// <summary>
    /// 暂停触发器
    /// </summary>
    [DisplayName("暂停触发器")]
    [ApiDescriptionSettings(Name = "PauseTrigger")]
    [MixedScoped]
    public async Task PauseTriggerAsync(JobTriggerRequest input)
    {
        await RequireTriggerMutationAsync(input.JobId, input.TriggerId, "pauseTrigger");
        var scheduler = _schedulerFactory.GetJob(input.JobId);
        scheduler?.PauseTrigger(input.TriggerId);
    }

    /// <summary>
    /// 启动触发器
    /// </summary>
    [DisplayName("启动触发器")]
    [ApiDescriptionSettings(Name = "StartTrigger")]
    [MixedScoped]
    public async Task StartTriggerAsync(JobTriggerRequest input)
    {
        await RequireTriggerMutationAsync(input.JobId, input.TriggerId, "startTrigger");
        var scheduler = _schedulerFactory.GetJob(input.JobId);
        scheduler?.StartTrigger(input.TriggerId);
    }

    /// <summary>
    /// 强制唤醒作业调度器
    /// </summary>
    [PlatformScoped]
    [DisplayName("强制唤醒作业调度器")]
    public void CancelSleep()
    {
        _schedulerFactory.CancelSleep();
    }

    /// <summary>
    /// 强制触发所有作业持久化
    /// </summary>
    [DisplayName("强制触发所有作业持久化")]
    [PlatformScoped]
    public void PersistAll()
    {
        _schedulerFactory.PersistAll();
    }

    /// <summary>
    /// 获取集群列表
    /// </summary>
    [DisplayName("获取集群列表")]
    [ApiDescriptionSettings(Name = "GetJobClusterList")]
    [PlatformScoped]
    public async Task<List<SystemJobClusterResponse>> GetJobClusterListAsync()
    {
        return await _systemJobClusterRepository.AsQueryable()
                                         .Select<SystemJobClusterResponse>()
                                         .ToListAsync();
    }
    /// <summary>任意代码与 HTTP 脚本属于平台管理，应用成员不能借调度器获得进程级能力。</summary>
    private static void RequirePlatformScheduler()
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context == null || context.User.Identity?.IsAuthenticated != true
            || !new CurrentUserContext(new HttpContextAccessor()).SuperAdmin)
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        context.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.PlatformActionKey] = true;
        context.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.AuthorizedApplicationKey);
        context.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.SourceModuleKey);
    }

    /// <summary>触发器通过 JobId 继承父作业的应用；同名父作业归属不一致时隐藏其触发器。</summary>
    private ISugarQueryable<SystemJobTriggerEntity> VisibleTriggers(long applicationId)
    {
        return _systemJobTriggerRepository.AsQueryable().Where(trigger => trigger.IsDeleted == false
            && SqlFunc.Subqueryable<SystemJobDetailEntity>().Where(job => job.JobId == trigger.JobId
                && job.IsDeleted == false && job.JobScope == "Application" && job.ApplicationId == applicationId).Any()
            && !SqlFunc.Subqueryable<SystemJobDetailEntity>().Where(job => job.JobId == trigger.JobId && job.IsDeleted == false
                && (job.JobScope == null || job.JobScope != "Application" || job.ApplicationId == null || job.ApplicationId != applicationId)).Any());
    }

    /// <summary>触发器操作先验证作业权限，再核对持久化父子关系；外应用触发器不能作为本作业目标。</summary>
    private async Task RequireTriggerMutationAsync(string jobId, string triggerId, string action)
    {
        await RequireJobMutationAsync(jobId, action);
        if (!await _systemJobTriggerRepository.IsAnyAsync(row => row.JobId == jobId && row.TriggerId == triggerId))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
    }

    /// <summary>按持久化 JobScope 判定平台或应用，不从选择头推断作业范围。</summary>
    private async Task<SystemJobDetailEntity> RequireJobMutationAsync(string jobId, string action)
    {
        var job = await _systemJobDetailRepository.GetFirstAsync(row => row.JobId == jobId)
                  ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var systemDispatcher = IsSystemDispatcher(job);
        if (job.JobScope == "Platform" && job.ApplicationId == null || systemDispatcher)
        {
            if (systemDispatcher && job.ApplicationId != null)
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
            RequirePlatformScheduler();
            if (action is not ("pauseJob" or "pauseTrigger" or "deleteJobDetail" or "deleteJobTrigger")
                && PlatformJobTypes.Resolve(job) == null)
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
            return job;
        }
        var applicationId = await ApplicationMutationGuard.RequireAsync(_systemJobDetailRepository.Context, $"api/systemJob/{action}");
        ApplicationMutationGuard.RequireSameApplication(applicationId, job.ApplicationId);
        if (job.JobScope != "Application")
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        return job;
    }

    /// <summary>扫描所有应用的内置作业属于系统基础设施；存量单应用标签不能授予跨应用启停权。</summary>
    private static bool IsSystemDispatcher(SystemJobDetailEntity job)
    {
        return job.AssemblyName == JobAssemblyName
            && (job.JobId == "job_gameTimeJobDispatch" && job.JobType == TimeDispatcherTypeName
                || job.JobId == "job_homeOnlineSample" && job.JobType == HomeSamplerTypeName);
    }

    /// <summary>批量启停只操作当前已授权应用的作业，未选应用时仅平台管理员操作平台作业。</summary>
    private async Task<List<SystemJobDetailEntity>> RequireScopedJobsAsync(string action)
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context != null && context.Request.Headers.ContainsKey(ApplicationAuthorizationService.ApplicationIdHeaderName))
        {
            var applicationId = await ApplicationMutationGuard.RequireAsync(_systemJobDetailRepository.Context, $"api/systemJob/{action}");
            return await _systemJobDetailRepository.AsQueryable()
                .Where(row => row.JobScope == "Application" && row.ApplicationId == applicationId
                    && row.JobId != "job_gameTimeJobDispatch" && row.JobId != "job_homeOnlineSample").ToListAsync();
        }
        RequirePlatformScheduler();
        var assembly = JobAssemblyName;
        var dispatcher = TimeDispatcherTypeName;
        var sampler = HomeSamplerTypeName;
        var jobs = await _systemJobDetailRepository.AsQueryable()
            .Where(row => row.ApplicationId == null && (row.JobScope == "Platform"
                || row.AssemblyName == assembly && (row.JobId == "job_gameTimeJobDispatch" && row.JobType == dispatcher
                    || row.JobId == "job_homeOnlineSample" && row.JobType == sampler))).ToListAsync();
        if (action == "startAllJob") { jobs.RemoveAll(job => PlatformJobTypes.Resolve(job) == null); }
        return jobs;
    }
}