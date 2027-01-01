using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game;
using System.Net;
using System.Globalization;
using System.Threading;
using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.ServerCenter.GameAreaMerge;

/// <summary>合服计划、预演、双人复核及同步执行编排。</summary>
public class GameAreaMergeService : ITransientDependency
{
    // 本宿主串行预留区服，执行仍通过持久化状态比较防重复触发。
    private static readonly SemaphoreSlim PlanGate = new(1, 1);

    // ponytail: 300 秒宽限是固定值，当前上限为 300 秒；若执行链路需要更长缓冲，升级时应改为配置项并同步状态机与验收契约。
    private const int ExecutionReclaimGraceSeconds = 300;
    private readonly SqlSugarRepository<GameAreaMergePlanEntity> _repository;
    private readonly SqlSugarRepository<GameAreaEntity> _areaRepository;
    private readonly GameAreaMergeClient _client;
    private readonly CurrentUserContext _currentUser;

    public GameAreaMergeService(SqlSugarRepository<GameAreaMergePlanEntity> repository,
        SqlSugarRepository<GameAreaEntity> areaRepository, GameAreaMergeClient client, CurrentUserContext currentUser)
    {
        _repository = repository;
        _areaRepository = areaRepository;
        _client = client;
        _currentUser = currentUser;
    }

    /// <summary>查询合服计划，最新计划优先。</summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<SqlSugarPagedList<GameAreaMergePlanResponse>> PageAsync(BasePageRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_repository.Context, "api/gameAreaMerge/page");
        var page = await ApplicationReadQuery.Apply(_repository.AsQueryable(), applicationId).OrderByDescending(plan => plan.Id)
            .ToPagedListAsync(input.Page, input.PageSize);
        return new SqlSugarPagedList<GameAreaMergePlanResponse>
        {
            Page = page.Page,
            PageSize = page.PageSize,
            Total = page.Total,
            TotalPages = page.TotalPages,
            Items = page.Items.Select(ToResponse).ToList(),
            HasPrevPage = page.HasPrevPage,
            HasNextPage = page.HasNextPage
        };
    }

    /// <summary>读取计划与两个阶段的完整报告快照。</summary>
    public async Task<GameAreaMergePlanResponse> DetailAsync(BaseIdRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_repository.Context, "api/gameAreaMerge/detail", "GET");
        var plan = await ApplicationReadQuery.Apply(_repository.AsQueryable(), applicationId).FirstAsync(row => row.Id == input.Id)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        return ToResponse(plan);
    }

    /// <summary>取消尚未进入执行阶段的合服计划，释放参与区服。</summary>
    public async Task<GameAreaMergePlanResponse> CancelAsync(CancelGameAreaMergePlanRequest input)
    {
        RequireOperator();
        RequireReason(input.Reason);
        return await MutateAsync(input.Id, "cancel", async (entity, _) =>
        {
            var canCancelStatus = entity.Status == GameAreaMergePlanStatus.Draft
                                  || entity.Status == GameAreaMergePlanStatus.DryRunCompleted
                                  || entity.Status == GameAreaMergePlanStatus.Approved
                                  || entity.Status == GameAreaMergePlanStatus.Failed;
            if (!canCancelStatus || entity.ExecutionStartedTime != null || IsPending(entity))
            {
                throw BusinessError.Oh(AreaMergeErrorCode.CancellationNotAllowed);
            }

            entity.Status = GameAreaMergePlanStatus.Cancelled;
            entity.CancelledByOperatorId = _currentUser.UserId;
            entity.CancelledTime = Now();
            entity.CancellationReason = input.Reason.Trim();
            await PersistAsync(entity);
            return ToResponse(entity);
        });
    }

    /// <summary>验证区服及占用关系，在目标服生成合服计划。</summary>
    public async Task<GameAreaMergePlanResponse> AddAsync(CreateGameAreaMergePlanRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(_repository.Context, "api/gameAreaMerge/add");
        if (input.SourceServerIds == null || input.SourceServerIds.Count == 0 || input.SourceServerIds.Count > 100
            || input.TargetServerId <= 0 || input.SourceServerIds.Any(source => source <= 0 || source == input.TargetServerId)
            || input.SourceServerIds.Distinct().Count() != input.SourceServerIds.Count)
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidServers);
        }

        RequireOperator();
        RequireReason(input.Reason);
        await PlanGate.WaitAsync();
        try
        {
            var entity = await TransactionAsync(async () =>
            {
                var plan = new GameAreaMergePlanEntity
                {
                    TargetServerId = input.TargetServerId,
                    SourceServerIds = string.Join(",", input.SourceServerIds.OrderBy(identifier => identifier)),
                    ApplicantOperatorId = _currentUser.UserId,
                    Reason = input.Reason.Trim(),
                    Status = GameAreaMergePlanStatus.Draft,
                    FailureMessage = PendingResult,
                    CreatedTime = Now(), IsDeleted = false, RowVersion = 0
                };
                await ParentApplicationMutation.ValidateAsync(_repository.Context, plan, applicationId);
                await RequireAvailableParticipantsAsync(plan, applicationId);
                await _repository.InsertWithDiffLogAsync(plan);
                return plan;
            });
            // 已校验计划先持久化；远端明确失败时落 Failed 以便释放或取消，结果未知/超时保留占用待核对。
            GameAreaMergeReportResponse report;
            try
            {
                report = await _client.DispatchAsync("plan_server_merge", entity.TargetServerId, entity.SourceServerIds);
                ValidateReport(entity, report, false);
            }
            catch (Exception ex) when (!IsUnknownRemoteOutcome(ex))
            {
                await FailAsync(entity, "add");
                throw;
            }

            return await MutateAsync(entity.Id, "add", async (current, _) =>
            {
                RequireSnapshot(current, entity);
                current.PlanId = report.PlanId;
                current.FailureMessage = null;
                await PersistAsync(current);
                return ToResponse(current);
            });
        }
        finally
        {
            PlanGate.Release();
        }
    }

    /// <summary>在参与区服快照确认的短事务中检查状态与其他计划占用（并发计划在提交时冲突重试，重试后复查到占用即拒绝）。明确失败释放占用，重演须重新取得占用。</summary>
    private async Task RequireAvailableParticipantsAsync(GameAreaMergePlanEntity plan, long applicationId)
    {
        var participants = Sources(plan).Append(plan.TargetServerId).ToArray();
        var areas = await _areaRepository.AsQueryable().ClearFilter()
            .Where(area => participants.Contains(area.Id)).ToListAsync();
        if (areas.Any(area => area.ServerStatus == GameServerStatus.Merged || area.IsEnabled != true))
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidServers);
        }

        var active = await _repository.AsQueryable().ClearFilter().Where(row => SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == row.TargetServerId && area.ApplicationId == applicationId).Any()
                                                                                && row.IsDeleted == false && row.Id != plan.Id
                                                                                && (row.Status != GameAreaMergePlanStatus.Failed || row.FailureMessage == PendingResult)
                                                                                && row.Status != GameAreaMergePlanStatus.Completed && row.Status != GameAreaMergePlanStatus.Cancelled)
            .Select(row => new GameAreaMergePlanEntity { Id = row.Id, SourceServerIds = row.SourceServerIds, TargetServerId = row.TargetServerId })
            .ToListAsync();
        if (active.Any(row => Sources(row).Append(row.TargetServerId).Intersect(participants).Any()))
        {
            throw BusinessError.Oh(AreaMergeErrorCode.SourceReserved);
        }
    }

    /// <summary>仅草稿或失败计划可重新预演；保存报告供复核。</summary>
    public async Task<GameAreaMergePlanResponse> DryRunAsync(BaseIdRequest input)
    {
        await PlanGate.WaitAsync();
        try
        {
            var entity = await MutateAsync(input.Id, "dryRun", async (plan, applicationId) =>
            {
                EnsureState(plan, GameAreaMergePlanStatus.Draft, GameAreaMergePlanStatus.Failed);
                if (IsPending(plan) || string.IsNullOrWhiteSpace(plan.PlanId))
                {
                    throw BusinessError.Oh(AreaMergeErrorCode.InvalidState);
                }

                if (plan.Status == GameAreaMergePlanStatus.Failed)
                {
                    await RequireAvailableParticipantsAsync(plan, applicationId);
                }

                plan.FailureMessage = PendingResult;
                await PersistAsync(plan);
                return plan;
            });
            GameAreaMergeReportResponse report;
            try
            {
                report = await _client.DispatchAsync("dry_run_server_merge", entity.TargetServerId, entity.SourceServerIds);
                ValidateReport(entity, report, true);
                if (!report.DryRun)
                {
                    throw BusinessError.Oh(AreaMergeErrorCode.InvalidReport);
                }
            }
            catch (Exception)
            {
                await FailAsync(entity, "dryRun");
                throw;
            }

            return await MutateAsync(input.Id, "dryRun", async (plan, applicationId) =>
            {
                RequireSnapshot(plan, entity);
                plan.DryRunReportSnapshot = JsonHelper.Serialize(report, JsonSerializerOptions.Default);
                plan.Status = GameAreaMergePlanStatus.DryRunCompleted;
                plan.DryRunTime = Now();
                plan.ReviewerOperatorId = null;
                plan.ApprovedTime = null;
                plan.BackupConfirmed = false;
                plan.BackupIdentifier = null;
                plan.FailureMessage = null;
                await PersistAsync(plan);
                return ToResponse(plan);
            });
        }
        finally
        {
            PlanGate.Release();
        }
    }

    /// <summary>当前登录复核人确认零全局域写入；申请人不得自批。</summary>
    public async Task<GameAreaMergePlanResponse> ApproveAsync(ApproveGameAreaMergePlanRequest input)
    {
        await PlanGate.WaitAsync();
        try
        {
            return await MutateAsync(input.Id, "approve", async (entity, _) =>
            {
                EnsureState(entity, GameAreaMergePlanStatus.DryRunCompleted);
                RequireReason(input.Reason);
                if (input.ReviewerOperatorId <= 0 || input.ReviewerOperatorId == entity.ApplicantOperatorId
                                                  || input.ReviewerOperatorId != _currentUser.UserId)
                {
                    throw BusinessError.Oh(AreaMergeErrorCode.ReviewRequired);
                }

                var report = JsonHelper.Deserialize<GameAreaMergeReportResponse>(entity.DryRunReportSnapshot ?? "null", JsonSerializerOptions.Default);
                if (report == null || !report.DryRun)
                {
                    throw BusinessError.Oh(AreaMergeErrorCode.InvalidReport);
                }

                ValidateReport(entity, report, true);
                if (report.GlobalDomainRowsTouched != 0)
                {
                    throw BusinessError.Oh(AreaMergeErrorCode.GlobalDomainTouched);
                }

                entity.ReviewerOperatorId = input.ReviewerOperatorId;
                entity.Reason = input.Reason.Trim();
                entity.ApprovedTime = Now();
                entity.Status = GameAreaMergePlanStatus.Approved;
                await PersistAsync(entity);
                return ToResponse(entity);
            });
        }
        finally
        {
            PlanGate.Release();
        }
    }

    /// <summary>备份确认后同步执行；成功或幂等回放时原子完成计划与源服退场。</summary>
    public async Task<GameAreaMergePlanResponse> ExecuteAsync(ExecuteGameAreaMergePlanRequest input)
    {
        var entity = await MutateAsync(input.Id, "execute", async (plan, _) =>
        {
            if (plan.Status == GameAreaMergePlanStatus.Completed)
            {
                return plan;
            }

            if (plan.Status != GameAreaMergePlanStatus.Approved && !IsExecutionReclaimable(plan))
            {
                throw BusinessError.Oh(AreaMergeErrorCode.InvalidState);
            }

            if (!input.BackupConfirmed || string.IsNullOrWhiteSpace(input.BackupIdentifier))
            {
                throw BusinessError.Oh(AreaMergeErrorCode.BackupRequired);
            }

            plan.BackupIdentifier = input.BackupIdentifier.Trim();
            plan.BackupConfirmed = true;
            plan.ExecutionStartedTime = Now();
            plan.Status = GameAreaMergePlanStatus.Executing;
            plan.FailureMessage = PendingResult;
            await PersistAsync(plan);
            return plan;
        });
        if (entity.Status == GameAreaMergePlanStatus.Completed)
        {
            return ToResponse(entity);
        }

        // Server 合服协议支持 AlreadyExecuted 回放；超时或网关/服务不可用等结果未知场景保留 Executing，
        // 仅明确派发失败可释放占用；无法证明结果的报告保留执行占位，以供核对。
        GameAreaMergeReportResponse report;
        try
        {
            report = await _client.DispatchAsync("execute_server_merge", entity.TargetServerId, entity.SourceServerIds);
        }
        catch (Exception ex) when (!IsUnknownRemoteOutcome(ex))
        {
            await FailAsync(entity, "execute");
            throw;
        }

        ValidateReport(entity, report, true);
        if (report.DryRun || report.GlobalDomainRowsTouched != 0)
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidReport);
        }

        return await MutateAsync(entity.Id, "execute", async (plan, applicationId) =>
        {
            RequireSnapshot(plan, entity);
            EnsureState(plan, GameAreaMergePlanStatus.Executing);
            var sources = Sources(plan);
            var rows = await _repository.Context.Updateable<GameAreaEntity>().SetColumns(area => new GameAreaEntity
                {
                    ServerStatus = GameServerStatus.Merged,
                    MergedIntoServerId = plan.TargetServerId,
                    IsEnabled = false
                }).Where(area => sources.Contains(area.Id) && area.ApplicationId == applicationId && area.IsDeleted == false)
                .ExecuteCommandAsync();
            if (rows != sources.Length)
            {
                throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            }

            plan.ExecutionReportSnapshot = JsonHelper.Serialize(report, JsonSerializerOptions.Default);
            plan.Status = GameAreaMergePlanStatus.Completed;
            plan.CompletedTime = Now();
            plan.FailureMessage = null;
            await PersistAsync(plan);
            return ToResponse(plan);
        });
    }

    /// <summary>持久化远端占位标记；结果核对前禁止普通重试或取消，不能随界面文案调整该值。</summary>
    private const string PendingResult = "远端操作结果待核对";

    /// <summary>短事务内读取原计划与全部权威区服的快照，提交前以版本条件确认；远端请求必须在事务提交之后执行。</summary>
    private Task<T> MutateAsync<T>(long identifier, string action, Func<GameAreaMergePlanEntity, long, Task<T>> mutation)
    {
        return TransactionAsync(async () =>
        {
            var applicationId = await ApplicationMutationGuard.RequireAsync(_repository.Context, "api/gameAreaMerge/" + action);
            var plan = await ParentApplicationMutation.RequireRowAsync<GameAreaMergePlanEntity>(_repository.Context, identifier);
            await ParentApplicationMutation.ValidateAsync(_repository.Context, plan, applicationId);
            return await mutation(plan, applicationId);
        });
    }

    private async Task<T> TransactionAsync<T>(Func<Task<T>> mutation)
    {
        // 外层事务会将占位回滚并跨远端请求持有未提交写入，必须由本服务完成提交。
        if (_repository.Context.Ado.Transaction != null)
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidState);
        }

        // 版本冲突时回滚后重试，由重新读取到的计划状态决定结果；提交前确认本次依赖的父行快照未被并发修改。
        return await SqlSugarTransactionRunner.ExecuteMainAsync(_repository.Context, mutation, OptimisticRetry.IsVersionConflict);
    }

    private static bool IsPending(GameAreaMergePlanEntity entity)
    {
        return entity.FailureMessage == PendingResult;
    }

    private static void RequireSnapshot(GameAreaMergePlanEntity current, GameAreaMergePlanEntity snapshot)
    {
        if (current.RowVersion != snapshot.RowVersion || current.TargetServerId != snapshot.TargetServerId
                                                      || current.SourceServerIds != snapshot.SourceServerIds || current.PlanId != snapshot.PlanId)
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidState);
        }
    }

    /// <summary>
    /// 判断远端合服异常是否属于结果未知场景（超时、408/502/503/504 网关不可用或残缺传输信封）；
    /// 结果未知时不能落普通失败，须保留占位状态待核对或超时回收。
    /// </summary>
    private static bool IsUnknownRemoteOutcome(Exception exception)
    {
        if (exception is OperationCanceledException or TimeoutException or InvalidOperationException or JsonException
            || exception is HttpRequestException { HttpRequestError: HttpRequestError.ResponseEnded or HttpRequestError.InvalidResponse or HttpRequestError.HttpProtocolError })
        {
            return true;
        }

        return exception is HttpRequestException
        {
            StatusCode: HttpStatusCode.RequestTimeout
            or HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout
        };
    }

    /// <summary>在短事务内重锁原计划并验证父链归属与乐观锁快照，确认无并发变更后落 Failed 并清除占位标记。</summary>
    private async Task FailAsync(GameAreaMergePlanEntity snapshot, string action)
    {
        await MutateAsync(snapshot.Id, action, async (plan, _) =>
        {
            RequireSnapshot(plan, snapshot);
            // ExecutionStartedTime 只记录是否曾进入执行，落 Failed 不得清除，否则已进入执行的计划会被错误恢复为可取消。
            plan.Status = GameAreaMergePlanStatus.Failed;
            plan.FailedTime = Now();
            // 不将含 URL/凭证的底层异常保存为可见报告。
            plan.FailureMessage = ((int)AreaMergeErrorCode.DispatchFailed).ToString(CultureInfo.InvariantCulture);
            await PersistAsync(plan);
            return true;
        });
    }

    /// <summary>保留父链与乐观版本条件，必须位于已校验父链的事务中。</summary>
    private async Task PersistAsync(GameAreaMergePlanEntity entity)
    {
        var rows = await _repository.Context.Updateable(entity)
            .Where(row => row.Id == entity.Id && row.IsDeleted == false
                                              && row.TargetServerId == entity.TargetServerId && row.SourceServerIds == entity.SourceServerIds)
            .ExecuteCommandWithOptLockAsync(true);
        if (rows != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

    private void RequireOperator()
    {
        if (_currentUser.UserId <= 0)
        {
            throw BusinessError.Oh(AreaMergeErrorCode.ReviewRequired);
        }
    }

    private static void RequireReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw BusinessError.Oh(AreaMergeErrorCode.ReviewRequired);
        }
    }

    private static long Now()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    private bool IsExecutionReclaimable(GameAreaMergePlanEntity entity)
    {
        if (entity.Status != GameAreaMergePlanStatus.Executing || !entity.ExecutionStartedTime.HasValue)
        {
            return false;
        }

        var reclaimCutoff = Now() - _client.ExecutionTimeoutSeconds - ExecutionReclaimGraceSeconds;
        return entity.ExecutionStartedTime.Value <= reclaimCutoff;
    }

    private GameAreaMergePlanResponse ToResponse(GameAreaMergePlanEntity entity)
    {
        var response = entity.Adapt<GameAreaMergePlanResponse>();
        response.Cancellable = !IsPending(entity) && entity.ExecutionStartedTime == null
                                                  && (entity.Status == GameAreaMergePlanStatus.Draft
                                                      || entity.Status == GameAreaMergePlanStatus.DryRunCompleted
                                                      || entity.Status == GameAreaMergePlanStatus.Approved
                                                      || entity.Status == GameAreaMergePlanStatus.Failed);
        response.ExecutionReclaimable = IsExecutionReclaimable(entity);
        return response;
    }

    /// <summary>只解析当前应用计划。来源损坏时指出需核对的计划，并保留其区服占用。</summary>
    private static long[] Sources(GameAreaMergePlanEntity entity)
    {
        var values = (entity.SourceServerIds ?? string.Empty).Split(',');
        var ids = new long[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            if (!long.TryParse(values[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out ids[index]) || ids[index] <= 0)
            {
                throw BusinessError.Oh(AreaMergeErrorCode.InvalidServers);
            }
        }

        return ids;
    }

    private static void EnsureState(GameAreaMergePlanEntity entity, params GameAreaMergePlanStatus[] allowed)
    {
        if (!allowed.Contains(entity.Status))
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidState);
        }
    }

    private static void ValidateReport(GameAreaMergePlanEntity entity, GameAreaMergeReportResponse report, bool requirePlan)
    {
        if (string.IsNullOrWhiteSpace(report.PlanId) || report.TargetServerId != entity.TargetServerId
                                                     || report.SourceServerIds == null || !report.SourceServerIds.OrderBy(identifier => identifier).SequenceEqual(Sources(entity))
                                                     || (requirePlan && report.PlanId != entity.PlanId))
        {
            throw BusinessError.Oh(AreaMergeErrorCode.InvalidReport);
        }
    }
}