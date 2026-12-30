using System.ComponentModel;
using GameFrameX.Application.GmCenter.Social;
using GameFrameX.Application.GmCenter.Social.Dto;
using GameFrameX.Application.PlayerCenter.GamePenalty.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.PlayerCenter.GamePenalty;

/// <summary>
/// 处罚事实源管理服务。路由前缀 /api/gamePenaltyEntity（历史框架 去后缀 + lowerCamelCase）。
/// <para>AddAsync：服务端强制 Status=Active、OperatorId=当前操作人，忽略请求体审计字段（防越权）。</para>
/// <para>RevokeAsync：撤销生效中处罚，写 RevokeOperatorId / RevokeReason / RevokeTime 审计。</para>
/// <para>SyncOnlineRuntimeAsync：把生效中处罚同步到 Online 运行时（经 OnlinePenaltyLinkCommandService 唯一联动入口，change C350）。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GamePenaltyService
    : GenericCrudService<Entity.Business.Game.GamePenaltyEntity,
        AddGamePenaltyEntityRequest, UpdateGamePenaltyEntityRequest,
        GamePenaltyResponse, PageGamePenaltyEntityRequest>
{
    private readonly CurrentUserContext _currentUserContext;
    private readonly OnlinePenaltyLinkCommandService _penaltyLinkCommandService;

    public GamePenaltyService(SqlSugarRepository<Entity.Business.Game.GamePenaltyEntity> repository,
        CurrentUserContext currentUserContext,
        OnlinePenaltyLinkCommandService penaltyLinkCommandService)
        : base(repository)
    {
        _currentUserContext = currentUserContext;
        _penaltyLinkCommandService = penaltyLinkCommandService;
    }

    /// <summary>
    /// 新增处罚。审计字段服务端强制。
    /// </summary>
    [DisplayName("新增玩家处罚")]
    public override async Task<GamePenaltyResponse> AddAsync(AddGamePenaltyEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePenalty/add");
        return await AddForApplicationAsync(input, applicationId);
    }

    /// <summary>已授权处置流复用处罚写入，不改用另一个 HTTP 动作的权限；关联仍全部重新校验。</summary>
    internal async Task<GamePenaltyResponse> AddForApplicationAsync(AddGamePenaltyEntityRequest input, long applicationId)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GamePenaltyEntity>(), applicationId);
        if (string.IsNullOrWhiteSpace(input.TargetId))
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.TargetRequired);
        }

        if (string.IsNullOrWhiteSpace(input.Reason))
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.PenaltyReasonRequired);
        }

        var entity = input.Adapt<Entity.Business.Game.GamePenaltyEntity>();
        entity.ApplicationId = applicationId;
        entity.Status = PenaltyStatusEnum.Active;
        entity.OperatorId = _currentUserContext.UserId;
        await Repository.InsertWithDiffLogAsync(entity);
        return entity.Adapt<GamePenaltyResponse>();
    }

    /// <summary>编辑处罚前校验对象、区服和来源举报均属于本应用。</summary>
    protected override async Task OnUpdatingAsync(UpdateGamePenaltyEntityRequest input, MutationContext context)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GamePenaltyEntity>(), context.RequiredApplicationId);
    }

    /// <summary>
    /// 分页查询：按 TargetType / TargetId / Status / ActionType 过滤。
    /// </summary>
    protected override ISugarQueryable<GamePenaltyResponse> BuildPageQuery(PageGamePenaltyEntityRequest input)
    {
        return Repository.AsQueryable()

                         .WhereIF(input.TargetType.HasValue, p => p.TargetType == input.TargetType.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.TargetId), p => p.TargetId == input.TargetId)
                         .WhereIF(input.Status.HasValue, p => p.Status == input.Status.Value)
                         .WhereIF(input.ActionType.HasValue, p => p.ActionType == input.ActionType.Value)
                         .Select<GamePenaltyResponse>();
    }

    /// <summary>
    /// 撤销生效中处罚。仅 Active 可撤销；写撤销审计三元组。Enforcement 直读库无缓存，撤销后即时生效。
    /// </summary>
    /// <param name="input"></param>
    [HttpPost("revoke")]
    [ApiDescriptionSettings(Name = "Revoke")]
    [DisplayName("撤销玩家处罚")]
    public async Task RevokeAsync(RevokeGamePenaltyEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePenalty/revoke");
        var entity = await Repository.GetFirstAsync(p => p.Id == input.Id && p.ApplicationId == applicationId && p.IsDeleted == false);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        if (entity.Status != PenaltyStatusEnum.Active)
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.RevocationRequiresActivePenalty);
        }

        entity.Status = PenaltyStatusEnum.Revoked;
        entity.RevokeOperatorId = _currentUserContext.UserId;
        entity.RevokeReason = input.Reason;
        entity.RevokeTime = TimerHelper.UnixTimeSeconds();
        GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                        .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId)
                        .UpdateColumns(p => new { p.Status, p.RevokeOperatorId, p.RevokeReason, p.RevokeTime, })
                        .ExecuteCommandAsync());
    }

    /// <summary>
    /// 把生效中处罚同步到 Online 运行时（手动补发联动；Add/Revoke 语义不变）。联动命令按 ActionType 服务端推导，
    /// 经 <see cref="OnlinePenaltyLinkCommandService"/> 唯一入口下发——事实源先行、联动可重试（同 IdempotencyKey 重试幂等）。
    /// </summary>
    /// <param name="input">处罚 Id（必须生效中）。</param>
    /// <returns>各联动目标区服的聚合执行结果。</returns>
    [HttpPost("syncOnlineRuntime")]
    [ApiDescriptionSettings(Name = "SyncOnlineRuntime")]
    [DisplayName("同步Online运行时")]
    public async Task<OnlinePenaltyLinkResponse> SyncOnlineRuntimeAsync(SyncOnlineRuntimeGamePenaltyRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePenalty/syncOnlineRuntime");
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.PenaltyAsync(Repository.Context, input.Id, applicationId);
        var command = await MapActionTypeToLinkCommand(input.Id);
        return await _penaltyLinkCommandService.ExecuteLinkAsync(input.Id, command);
    }

    /// <summary>
    /// 处罚动作 → 联动命令推导：Ban / RestrictLogin（登录阻断集合）→ Ban（吊销 Token）；Mute → Mute（禁言）。
    /// <para>调用前必经 ExecuteLinkAsync 的 ActionType 白名单校验——RestrictTrade / RestrictMatch 在那里抛
    /// PenaltyActionNotLinkable（纯落账动作无 Online 运行时对应物）；本方法取到的事实行经同一校验，不会返回未定义命令。</para>
    /// </summary>
    /// <param name="penaltyId">处罚 Id（取事实行 ActionType 用）。</param>
    /// <returns>联动命令（Ban / Mute）。</returns>
    private async Task<OnlinePenaltyCommandKind> MapActionTypeToLinkCommand(long penaltyId)
    {
        var entity = await Repository.GetFirstAsync(p => p.Id == penaltyId);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        return entity.ActionType == PenaltyActionTypeEnum.Ban || entity.ActionType == PenaltyActionTypeEnum.RestrictLogin
            ? OnlinePenaltyCommandKind.Ban
            : OnlinePenaltyCommandKind.Mute;
    }
}
#pragma warning restore CS8602, CS8604, CS8629