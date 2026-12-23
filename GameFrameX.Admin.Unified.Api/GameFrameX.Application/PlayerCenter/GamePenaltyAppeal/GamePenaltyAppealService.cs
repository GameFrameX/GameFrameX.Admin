using GameFrameX.Application.PlayerCenter.GamePenaltyAppeal.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.PlayerCenter.GamePenaltyAppeal;

/// <summary>
/// 申诉事实源管理服务。路由前缀 /api/gamePenaltyAppealEntity。
/// <para>AddAsync：校验关联处罚生效中 + 同一处罚不存在待审申诉；服务端强制 Status=Pending。</para>
/// <para>ReviewAsync：通过→同步撤销关联处罚（写 RevokeAsync* + SourceAppealId 审计链）；驳回→写 Rejected。同一申诉不可重复 ReviewAsync。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GamePenaltyAppealService
    : GenericCrudService<Entity.Business.Game.GamePenaltyAppealEntity,
        AddGamePenaltyAppealEntityRequest, UpdateGamePenaltyAppealEntityRequest,
        GamePenaltyAppealResponse, PageGamePenaltyAppealEntityRequest>
{
    private readonly CurrentUserContext _currentUserContext;
    private readonly SqlSugarRepository<Entity.Business.Game.GamePenaltyEntity> _penaltyRepository;

    public GamePenaltyAppealService(SqlSugarRepository<Entity.Business.Game.GamePenaltyAppealEntity> repository,
        SqlSugarRepository<Entity.Business.Game.GamePenaltyEntity> penaltyRepository,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _currentUserContext = currentUserContext;
        _penaltyRepository = penaltyRepository;
    }

    /// <summary>
    /// 提交申诉：在已授权应用的处罚父链锁内校验生效状态和待审重复；Status 服务端强制为 Pending。
    /// </summary>
    [DisplayName("新增处罚申诉")]
    public override async Task<GamePenaltyAppealResponse> AddAsync(AddGamePenaltyAppealEntityRequest input)
    {
        var applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Add);
        return await InMutationTransactionAsync(async () =>
        {
        await ParentApplicationMutation.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GamePenaltyAppealEntity>(), applicationId!.Value);
        var penalty = await _penaltyRepository.GetFirstAsync(p => p.Id == input.PenaltyId);
        if (penalty == null)
        {
            throw BusinessError.Oh("关联处罚不存在");
        }

        if (penalty.Status != PenaltyStatusEnum.Active)
        {
            throw BusinessError.Oh("关联处罚不是生效状态，无法申诉");
        }


        var pendingExists = await Repository.IsAnyAsync(a => a.PenaltyId == input.PenaltyId
                                                             && a.Status == AppealStatusEnum.Pending);
        if (pendingExists)
        {
            throw BusinessError.Oh("该处罚已存在待审核申诉，请勿重复提交");
        }

        if (string.IsNullOrWhiteSpace(input.Reason))
        {
            throw BusinessError.Oh("申诉理由不能为空");
        }

        var entity = input.Adapt<Entity.Business.Game.GamePenaltyAppealEntity>();
        entity.Status = AppealStatusEnum.Pending;
        entity.RowVersion ??= 0;
        await Repository.InsertWithDiffLogAsync(entity);
        return entity.Adapt<GamePenaltyAppealResponse>();
        });
    }


    /// <summary>
    /// 分页查询：按 PenaltyId / Status 过滤。
    /// </summary>
    protected override ISugarQueryable<GamePenaltyAppealResponse> BuildPageQuery(PageGamePenaltyAppealEntityRequest input)
    {
        return Repository.AsQueryable()

                         .WhereIF(input.PenaltyId.HasValue, a => a.PenaltyId == input.PenaltyId.Value)
                         .WhereIF(input.Status.HasValue, a => a.Status == input.Status.Value)
                         .Select<GamePenaltyAppealResponse>();
    }

    /// <summary>
    /// 同事务锁定原申诉与已授权应用的处罚父链后审核；仅 Pending 可审核。通过时同步撤销关联处罚并写 SourceAppealId，驳回时写 Rejected；审核人和时间取服务端。
    /// </summary>
    /// <param name="input"></param>
    [HttpPost("review")]
    [ApiDescriptionSettings(Name = "Review")]
    [DisplayName("审核处罚申诉")]
    public async Task ReviewAsync(ReviewGamePenaltyAppealEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gamePenaltyAppeal/review");
        var reviewerId = _currentUserContext.UserId;
        var reviewTime = TimerHelper.UnixTimeSeconds();
        var approvedStatus = input.Approve ? AppealStatusEnum.Approved : AppealStatusEnum.Rejected;

        await Repository.Context.Ado.BeginTranAsync();
        try
        {
            var appeal = await ParentApplicationMutation.LockAsync<Entity.Business.Game.GamePenaltyAppealEntity>(Repository.Context, input.Id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, appeal, applicationId);
            if (appeal.Status != AppealStatusEnum.Pending)
                { throw BusinessError.Oh("申诉已审核，不可重复审核"); }
            appeal.Status = approvedStatus;
            appeal.ReviewerId = reviewerId;
            appeal.ReviewRemark = input.Remark;
            appeal.ReviewTime = reviewTime;
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(appeal)
                .Where(a => a.Id == input.Id && a.PenaltyId == appeal.PenaltyId && a.IsDeleted == false
                    && a.Status == AppealStatusEnum.Pending
                    && SqlFunc.Subqueryable<Entity.Business.Game.GamePenaltyEntity>()
                        .Where(p => p.Id == a.PenaltyId && p.ApplicationId == applicationId && p.IsDeleted == false).Any())
                .UpdateColumns(a => new { a.Status, a.ReviewerId, a.ReviewRemark, a.ReviewTime, })
                .ExecuteCommandAsync());
            if (input.Approve)
            {
                var penalty = await _penaltyRepository.GetFirstAsync(p => p.Id == appeal.PenaltyId && p.ApplicationId == applicationId && p.IsDeleted == false)
                              ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
                if (penalty.Status == PenaltyStatusEnum.Active)
                {
                    penalty.Status = PenaltyStatusEnum.Revoked;
                    penalty.RevokeOperatorId = reviewerId;
                    penalty.RevokeReason = "申诉通过";
                    penalty.RevokeTime = reviewTime;
                    penalty.SourceAppealId = appeal.Id;
                    GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(penalty)
                        .Where(p => p.Id == appeal.PenaltyId && p.ApplicationId == applicationId && p.IsDeleted == false
                            && p.Status == PenaltyStatusEnum.Active)
                        .UpdateColumns(p => new { p.Status, p.RevokeOperatorId, p.RevokeReason, p.RevokeTime, p.SourceAppealId, })
                        .ExecuteCommandAsync());
                }
            }
            await Repository.Context.Ado.CommitTranAsync();
        }
        catch
        {
            await Repository.Context.Ado.RollbackTranAsync();
            throw;
        }
    }
}
#pragma warning restore CS8602, CS8604, CS8629