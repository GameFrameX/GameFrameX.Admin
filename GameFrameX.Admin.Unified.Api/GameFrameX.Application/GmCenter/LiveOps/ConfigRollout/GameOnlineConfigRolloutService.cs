// GameFrameX 组织下的以及组织衍生的项目的版权、商标和其他相关权利均受相应法律法规的保护。使用本项目应遵守相应法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯用户合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.ComponentModel;
using GameFrameX.Application.GmCenter.LiveOps.ConfigRollout.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.RolloutSemanticMap;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Entity.Business.Game.Online;

namespace GameFrameX.Application.GmCenter.LiveOps.ConfigRollout;

/// <summary>
/// 配置灰度发布（Rollout）版本行管理服务（来源 change C343 / vault:C8 S7.7-S7.8）。路由前缀 /api/gameOnlineConfigRollout（去后缀 + lowerCamelCase）。
/// <para>版本化铁律：版本行只由 publish / rollback 两个动作追加，历史行不可修改不可删除（无 add/update/delete action）；
/// <c>ConfigVersion</c> 按 ConfigKind + ConfigKey 维度递增分配（发布与回滚共用序列）；
/// 回滚 = 版本化新下发（新行 + TargetVersion 指向恢复目标，语义对照见 <c>OnlineRolloutSemanticMap</c>），
/// 生效/被替代由 Status 表达（Published=生效中，RolledBack=已被替代的历史版本）。</para>
/// <para>下发经 <see cref="IOnlineLiveOpsDispatchService"/> 单一入口（publishConfigRollout / rollbackConfigRollout 通道）；
/// Admin 只编排不解释（分群命中与百分比桶展开在 Online 侧）。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameOnlineConfigRolloutService : IAdminApiController
{
    private readonly SqlSugarRepository<GameOnlineConfigRolloutEntity> _repository;
    private readonly SqlSugarRepository<GameOnlinePlayerSegmentEntity> _segmentRepository;
    private readonly IOnlineLiveOpsDispatchService _dispatchService;
    private readonly CurrentUserContext _currentUserContext;

    /// <summary>已验证父对象归属并提交派发占位的灰度版本。</summary>
    private sealed record PreparedRolloutMutation(
        GameOnlineConfigRolloutEntity Entity,
        Entity.Business.Game.OperationsParentMutationEntity Operation);

    /// <summary>
    ///
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="segmentRepository"></param>
    /// <param name="dispatchService"></param>
    /// <param name="currentUserContext"></param>
    public GameOnlineConfigRolloutService(SqlSugarRepository<GameOnlineConfigRolloutEntity> repository,
        SqlSugarRepository<GameOnlinePlayerSegmentEntity> segmentRepository,
        IOnlineLiveOpsDispatchService dispatchService,
        CurrentUserContext currentUserContext)
    {
        _repository = repository;
        _segmentRepository = segmentRepository;
        _dispatchService = dispatchService;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 校验版本读取动作，先由有效父区服限定应用，再按版本条件筛选和分页计数。
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询灰度版本行")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<SqlSugarPagedList<GameOnlineConfigRolloutResponse>> PageAsync(PageGameOnlineConfigRolloutRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(_repository.Context, "api/gameOnlineConfigRollout/page");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(_repository.AsQueryable(), applicationId)
                         .WhereIF(input.ConfigKind.HasValue, u => u.ConfigKind == input.ConfigKind)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.ConfigKey), u => u.ConfigKey == input.ConfigKey.Trim())
                         .WhereIF(input.Status.HasValue, u => u.Status == input.Status)
                         .WhereIF(input.ServerId.HasValue, u => u.ServerId == input.ServerId)
                         .OrderByDescending(u => u.Id)
                         .Select<GameOnlineConfigRolloutResponse>()
                         .ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 灰度发布：校验（Percent 边界 / 来源存在 / 分群已同步）→ 分配 ConfigVersion → 落版本行 → 经单一入口下发 Online → 回写确认版本并替代旧生效行。
    /// <para>短事务保存已授权父链及下发占位；远端结果不明保留待核对状态，禁止删除记录后盲重试。</para>
    /// </summary>
    [HttpPost("publish")]
    [ApiDescriptionSettings(Name = "Publish")]
    [DisplayName("发布配置灰度版本")]
    public async Task<PublishConfigRolloutResponse> PublishAsync(PublishConfigRolloutRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(_repository.Context, "api/gameOnlineConfigRollout/publish");
        var prepared = await InTransactionAsync(async () =>
        {
        EnsurePublishPercent(input.Percent);
        var segment = await EnsureSegmentSyncedAsync(input.SegmentId, applicationId);

        var entity = new GameOnlineConfigRolloutEntity
        {
            ServerId = input.ServerId,
            ConfigKind = input.ConfigKind,
            ConfigKey = input.ConfigKey.Trim(),
            ConfigVersion = 0,
            SegmentId = segment.Id,
            Percent = input.Percent,
            Status = OnlineConfigRolloutStatus.Dispatching,
            TargetVersion = 0,
            Reason = input.Reason.Trim(),
            DispatchOperator = GetCurrentOperator(),
            PublishedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        await ParentApplicationMutation.ValidateAsync(_repository.Context, entity, applicationId);
        await RequireSourceAsync(entity.ConfigKind, entity.ConfigKey, applicationId);
        await RequirePublishedAsync(entity, applicationId, track: true);
        await EnsureConfigSourceAsync(input.ConfigKind, input.ConfigKey);
        entity.ConfigVersion = await AllocateConfigVersionAsync(entity.ConfigKind, entity.ConfigKey, applicationId);
        var operation = await OperationsParentMutation.ClaimAsync(_repository.Context, applicationId, long.Parse(entity.ConfigKey),
            "api/gameOnlineConfigRollout/publish", entity);
        await _repository.InsertWithDiffLogAsync(entity);
        return new PreparedRolloutMutation(entity, operation);
        });
        var entity = prepared.Entity;
        var result = await _dispatchService.PublishRolloutToOnlineAsync(entity);
        await ConfirmDispatchedAsync(entity, result.ConfirmVersion, prepared.Operation);

        return await GetRolloutResponseAsync<PublishConfigRolloutResponse>(entity.Id);
    }

    /// <summary>
    /// 灰度回滚：版本化新下发——目标版本语义（SegmentId/Percent）恢复到新行，新行 TargetVersion 指向目标，经单一入口 rollbackConfigRollout 通道生效。
    /// <para>目标版本必须存在于该配置的版本序列（无论当前是否生效——恢复任一历史版本行为均合法）；成功后旧生效行置 RolledBack。</para>
    /// </summary>
    [HttpPost("rollback")]
    [ApiDescriptionSettings(Name = "Rollback")]
    [DisplayName("回滚配置灰度版本")]
    public async Task<RollbackConfigRolloutResponse> RollbackAsync(RollbackConfigRolloutRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(_repository.Context, "api/gameOnlineConfigRollout/rollback");
        var prepared = await InTransactionAsync(async () =>
        {

        var configKey = input.ConfigKey.Trim();
        var target = await _repository.GetFirstAsync(u => u.ConfigKind == input.ConfigKind
                                                       && u.ConfigKey == configKey
                                                       && u.ConfigVersion == input.TargetVersion && u.IsDeleted == false
                                                       && SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == u.ServerId && area.ApplicationId == applicationId && area.IsDeleted == false).Any());
        if (target == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        target = await ParentApplicationMutation.RequireRowAsync<GameOnlineConfigRolloutEntity>(_repository.Context, target.Id);
        ParentSnapshots.Track(target);
        await ParentApplicationMutation.ValidateAsync(_repository.Context, target, applicationId);
        if (target.ConfigKind != input.ConfigKind || target.ConfigKey != configKey
            || target.ConfigVersion != input.TargetVersion)
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        if (target.Status == OnlineConfigRolloutStatus.Dispatching)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "目标版本结果待核对" }); }
        await EnsureSegmentSyncedAsync(target.SegmentId, applicationId);

        var entity = new GameOnlineConfigRolloutEntity
        {
            ServerId = input.ServerId,
            ConfigKind = input.ConfigKind,
            ConfigKey = configKey,
            ConfigVersion = 0,
            SegmentId = target.SegmentId,
            Percent = target.Percent,
            Status = OnlineConfigRolloutStatus.Dispatching,
            TargetVersion = input.TargetVersion,
            Reason = input.Reason.Trim(),
            DispatchOperator = GetCurrentOperator(),
            PublishedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        await ParentApplicationMutation.ValidateAsync(_repository.Context, entity, applicationId);
        await RequireSourceAsync(entity.ConfigKind, entity.ConfigKey, applicationId);
        await RequirePublishedAsync(entity, applicationId, track: true);
        await EnsureConfigSourceAsync(input.ConfigKind, input.ConfigKey);
        entity.ConfigVersion = await AllocateConfigVersionAsync(entity.ConfigKind, entity.ConfigKey, applicationId);
        var operation = await OperationsParentMutation.ClaimAsync(_repository.Context, applicationId, long.Parse(entity.ConfigKey),
            "api/gameOnlineConfigRollout/rollback", entity);
        await _repository.InsertWithDiffLogAsync(entity);
        return new PreparedRolloutMutation(entity, operation);
        });
        var entity = prepared.Entity;
        var result = await _dispatchService.RollbackRolloutToOnlineAsync(entity);
        await ConfirmDispatchedAsync(entity, result.ConfirmVersion, prepared.Operation);

        return await GetRolloutResponseAsync<RollbackConfigRolloutResponse>(entity.Id);
    }

    /// <summary>
    /// Percent 边界校验（边界常量唯一来源 <c>OnlineRolloutSemanticMap</c>；0=无意义拒绝、101=越界拒绝、1/100=合法收）。
    /// </summary>
    private static void EnsurePublishPercent(int percent)
    {
        if (percent < OnlineRolloutSemanticMap.PublishPercentMin || percent > OnlineRolloutSemanticMap.PublishPercentMax)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed,
                new
                {
                    percent,
                    min = OnlineRolloutSemanticMap.PublishPercentMin,
                    max = OnlineRolloutSemanticMap.PublishPercentMax,
                });
        }
    }

    /// <summary>
    /// 配置来源校验：ConfigKey 必须是来源实体 Id 数字串，且来源存在（校验收口在统一下发入口，此处转调）。
    /// </summary>
    private async Task EnsureConfigSourceAsync(OnlineConfigRolloutKind kind, string configKey)
    {
        if (!Enum.IsDefined(typeof(OnlineConfigRolloutKind), kind))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { kind, });
        }

        if (!long.TryParse(configKey.Trim(), out var businessKey) || businessKey <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed,
                new { configKey, message = "配置业务键必须是所辖配置域实体 Id（正整数）", });
        }

        await _dispatchService.EnsureSourceExistsAsync(MapToLiveOpsSource(kind), businessKey);
    }

    /// <summary>
    /// 分群校验：必须存在且已同步 Online（未同步分群 Online 无法解释命中）。
    /// </summary>
    private async Task<GameOnlinePlayerSegmentEntity> EnsureSegmentSyncedAsync(long segmentId, long applicationId)
    {
        var segment = await ParentApplicationMutation.RequireRowAsync<GameOnlinePlayerSegmentEntity>(_repository.Context, segmentId);
        ParentSnapshots.Track(segment);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, segment.ApplicationId);

        if (segment.SyncStatus != OnlinePlayerSegmentSyncStatus.Synced)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed,
                new { segmentId, syncStatus = segment.SyncStatus.ToString(), message = "分群未同步 Online，请先 syncOnline 再发布灰度", });
        }

        return segment;
    }

    /// <summary>分配应用内配置版本，发布与回滚共用序列；来源行快照在提交前的版本确认串行化同一配置的版本分配，冲突方回滚重试后重新分配。</summary>
    private async Task<int> AllocateConfigVersionAsync(OnlineConfigRolloutKind kind, string configKey, long applicationId)
    {
        var maxVersion = await _repository.AsQueryable()
            .Where(u => u.ConfigKind == kind && u.ConfigKey == configKey)
            .Where(u => SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == u.ServerId && area.ApplicationId == applicationId && area.IsDeleted == false).Any())
            .MaxAsync(u => u.ConfigVersion);
        return maxVersion + 1;
    }

    /// <summary>回执确认在短事务内重读原版本与父链并确认未被并发修改，原行未变化才写生效状态及替代历史版本。</summary>
    private async Task ConfirmDispatchedAsync(GameOnlineConfigRolloutEntity original, string? confirmVersion,
        Entity.Business.Game.OperationsParentMutationEntity operation)
    {
        await InTransactionAsync(async () =>
        {
            var entity = await ParentApplicationMutation.RequireRowAsync<GameOnlineConfigRolloutEntity>(_repository.Context, original.Id);
            await ParentApplicationMutation.ValidateAsync(_repository.Context, entity, operation.ApplicationId);
            if (entity.RowVersion != original.RowVersion || entity.ServerId != original.ServerId || entity.SegmentId != original.SegmentId
                || entity.ConfigKind != original.ConfigKind || entity.ConfigKey != original.ConfigKey || entity.Status != OnlineConfigRolloutStatus.Dispatching)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "下发结果待核对，原版本已变化" }); }
            await RequireSourceAsync(entity.ConfigKind, entity.ConfigKey, operation.ApplicationId);
            var previous = await RequirePublishedAsync(entity, operation.ApplicationId, track: false);
            foreach (var row in previous)
            {
                row.Status = OnlineConfigRolloutStatus.RolledBack;
                OperationsApplicationReferences.RequireSingleRow(await _repository.Context.Updateable(row)
                    .Where(value => value.Id == row.Id && value.IsDeleted == false && value.ServerId == entity.ServerId)
                    .UpdateColumns(value => new { value.Status }).ExecuteCommandWithOptLockAsync(true));
            }
            entity.OnlineConfirmVersion = confirmVersion;
            entity.Status = OnlineConfigRolloutStatus.Published;
            OperationsApplicationReferences.RequireSingleRow(await _repository.Context.Updateable(entity)
                .Where(row => row.Id == entity.Id && row.IsDeleted == false && row.ServerId == original.ServerId)
                .UpdateColumns(row => new { row.OnlineConfirmVersion, row.Status }).ExecuteCommandWithOptLockAsync(true));
            await OperationsParentMutation.CompleteAsync(_repository.Context, operation);
            return true;
        });
    }

    /// <summary>读取并校验所有将被替代的已生效版本（父链属本应用且仍为 Published），返回最新快照，在远端调用前及确认时使用。
    /// 仅校验不写入时（track）把快照登记到当前事务，提交前统一确认；确认事务内这些行各自以版本条件更新仲裁，不再登记。</summary>
    private async Task<List<GameOnlineConfigRolloutEntity>> RequirePublishedAsync(GameOnlineConfigRolloutEntity entity, long applicationId, bool track)
    {
        var rows = await _repository.AsQueryable().Where(row => row.ConfigKind == entity.ConfigKind
            && row.ConfigKey == entity.ConfigKey && row.ServerId == entity.ServerId && row.Status == OnlineConfigRolloutStatus.Published
            && row.Id != entity.Id && row.IsDeleted == false).OrderBy(row => row.Id).ToListAsync();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = await ParentApplicationMutation.RequireRowAsync<GameOnlineConfigRolloutEntity>(_repository.Context, rows[index].Id);
            await ParentApplicationMutation.ValidateAsync(_repository.Context, row, applicationId);
            if (row.ConfigKind != entity.ConfigKind || row.ConfigKey != entity.ConfigKey || row.ServerId != entity.ServerId
                || row.Status != OnlineConfigRolloutStatus.Published)
                { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
            if (track) { ParentSnapshots.Track(row); }
            rows[index] = row;
        }
        return rows;
    }

    /// <summary>读取来源实体快照并核验应用，快照登记到当前事务；来源行在提交前的版本确认同时串行化同一配置的版本分配。</summary>
    private async Task RequireSourceAsync(OnlineConfigRolloutKind kind, string key, long applicationId)
    {
        if (!long.TryParse(key, out var id) || id <= 0)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
        long actual;
        switch (kind)
        {
            case OnlineConfigRolloutKind.RemoteConfig:
                var remoteConfig = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.RemoteConfig.GameAppRemoteConfigEntity>(_repository.Context, id);
                ParentSnapshots.Track(remoteConfig);
                actual = remoteConfig.ApplicationId;
                break;
            case OnlineConfigRolloutKind.Announcement:
                var announcement = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.Announcement.GameAnnouncementEntity>(_repository.Context, id);
                ParentSnapshots.Track(announcement);
                actual = announcement.ApplicationId;
                break;
            case OnlineConfigRolloutKind.DeviceGroup:
                var deviceGroup = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Device.GameAppDeviceGroupEntity>(_repository.Context, id);
                ParentSnapshots.Track(deviceGroup);
                actual = deviceGroup.ApplicationId;
                break;
            case OnlineConfigRolloutKind.ScheduledTask:
                var scheduledTask = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameTimeJobEntity>(_repository.Context, id);
                ParentSnapshots.Track(scheduledTask);
                actual = scheduledTask.ApplicationId;
                break;
            default:
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, actual);
    }

    /// <summary>持久化操作必须独立提交，避免外层回滚抹掉远端已执行的事实。版本冲突时回滚后重试；提交前以版本条件确认本次依赖的父行与来源快照未被并发修改。</summary>
    private async Task<T> InTransactionAsync<T>(Func<Task<T>> action)
    {
        if (_repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("Rollout dispatch requires an independently committed operation."); }
        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            using var scope = ParentSnapshots.BeginScope();
            await _repository.Context.Ado.BeginTranAsync();
            try
            {
                var result = await action();
                await ParentSnapshots.ConfirmPendingAsync(_repository.Context);
                await _repository.Context.Ado.CommitTranAsync();
                return result;
            }
            catch
            {
                await _repository.Context.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);
    }

    /// <summary>
    /// 按主键回读版本行映射为响应。
    /// </summary>
    private async Task<TResponse> GetRolloutResponseAsync<TResponse>(long id) where TResponse : class
    {
        var response = await _repository.AsQueryable()
            .Where(u => u.Id == id)
            .Select<TResponse>()
            .FirstAsync();
        return response;
    }

    /// <summary>
    /// 配置族 → LiveOps 来源（OnlineConfigRolloutKind 与 LiveOpsSourceKind 的四类配置成员一一对应；邮件在两个枚举语义中均不参与灰度编排）。
    /// </summary>
    private static LiveOpsSourceKind MapToLiveOpsSource(OnlineConfigRolloutKind kind)
    {
        switch (kind)
        {
            case OnlineConfigRolloutKind.RemoteConfig:
                return LiveOpsSourceKind.RemoteConfig;
            case OnlineConfigRolloutKind.Announcement:
                return LiveOpsSourceKind.Announcement;
            case OnlineConfigRolloutKind.DeviceGroup:
                return LiveOpsSourceKind.DeviceGroup;
            case OnlineConfigRolloutKind.ScheduledTask:
                return LiveOpsSourceKind.ScheduledTask;
            default:
                throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { kind, });
        }
    }

    /// <summary>
    /// 当前操作人显示名（RealName 优先，回退 Account）。
    /// </summary>
    private string GetCurrentOperator()
    {
        var realName = _currentUserContext.RealName;
        if (!string.IsNullOrWhiteSpace(realName))
        {
            return realName;
        }

        return _currentUserContext.Account ?? $"user_{_currentUserContext.UserId}";
    }
}
