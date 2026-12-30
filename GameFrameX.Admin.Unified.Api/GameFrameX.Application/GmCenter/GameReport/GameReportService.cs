using GameFrameX.Application.GmCenter.GameReport.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Enum;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.GmCenter.GameReport;

/// <summary>
/// 举报事实源管理服务。路由前缀 /api/gameReportEntity。
/// <para>AddAsync：服务端强制 Status=Pending、HandlerId=null。</para>
/// <para>LinkPenaltyAsync：仅 Confirmed 举报可关联已存在处罚；写 ResultPenaltyId + HandlerId，不自动创建处罚。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameReportService
    : GenericCrudService<Entity.Business.Game.GameReportEntity,
        AddGameReportEntityRequest, UpdateGameReportEntityRequest,
        GameReportResponse, PageGameReportEntityRequest>
{
    private readonly CurrentUserContext _currentUserContext;
    private readonly SqlSugarRepository<Entity.Business.Game.GamePenaltyEntity> _penaltyRepository;

    public GameReportService(SqlSugarRepository<Entity.Business.Game.GameReportEntity> repository,
        SqlSugarRepository<Entity.Business.Game.GamePenaltyEntity> penaltyRepository,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _currentUserContext = currentUserContext;
        _penaltyRepository = penaltyRepository;
    }

    /// <summary>
    /// 录入举报：Status/HandlerId 服务端强制。
    /// </summary>
    [DisplayName("新增举报")]
    public override async Task<GameReportResponse> AddAsync(AddGameReportEntityRequest input)
    {
        var applicationId = await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameReportEntity>(), "api/gameReport/add");
        if (string.IsNullOrWhiteSpace(input.TargetId))
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.ReportTargetRequired);
        }

        if (string.IsNullOrWhiteSpace(input.EvidenceJson))
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.EvidenceRequired);
        }

        var entity = input.Adapt<Entity.Business.Game.GameReportEntity>();
        entity.ApplicationId = applicationId;
        entity.Status = ReportStatusEnum.Pending;
        entity.HandlerId = null;
        await Repository.InsertWithDiffLogAsync(entity);
        return entity.Adapt<GameReportResponse>();
    }

    /// <summary>编辑举报前校验举报人、目标对象和处罚关联均在同一应用。</summary>
    protected override async Task OnUpdatingAsync(UpdateGameReportEntityRequest input, MutationContext context)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameReportEntity>(), context.RequiredApplicationId);
    }

    /// <summary>
    /// 分页查询：按 TargetType / TargetId / ReportType / Status 过滤。
    /// </summary>
    protected override ISugarQueryable<GameReportResponse> BuildPageQuery(PageGameReportEntityRequest input)
    {
        return Repository.AsQueryable()

                         .WhereIF(input.TargetType.HasValue, r => r.TargetType == input.TargetType.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.TargetId), r => r.TargetId == input.TargetId)
                         .WhereIF(input.ReportType.HasValue, r => r.ReportType == input.ReportType.Value)
                         .WhereIF(input.Status.HasValue, r => r.Status == input.Status.Value)
                         .Select<GameReportResponse>();
    }

    /// <summary>
    /// 关联处罚：仅 Confirmed 举报可关联；处罚必须存在；写 ResultPenaltyId + HandlerId，不自动创建处罚。
    /// </summary>
    /// <param name="input"></param>
    [HttpPost("linkPenalty")]
    [ApiDescriptionSettings(Name = "LinkPenalty")]
    [DisplayName("关联举报处罚")]
    public async Task LinkPenaltyAsync(LinkPenaltyGameReportEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameReport/linkPenalty");
        var report = await Repository.GetFirstAsync(r => r.Id == input.Id && r.ApplicationId == applicationId && r.IsDeleted == false);
        if (report == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        if (report.Status != ReportStatusEnum.Confirmed)
        {
            throw BusinessError.Oh(OnlineModerationErrorCode.ReportUnconfirmed);
        }

        var penalty = await _penaltyRepository.GetFirstAsync(p => p.Id == input.PenaltyId && p.ApplicationId == applicationId && p.IsDeleted == false);
        if (penalty == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        report.ResultPenaltyId = input.PenaltyId;
        report.HandlerId = _currentUserContext.UserId;
        OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(report)
                        .Where(r => r.Id == report.Id && r.ApplicationId == applicationId)
                        .UpdateColumns(r => new { r.ResultPenaltyId, r.HandlerId, })
                        .ExecuteCommandAsync());
    }
}
#pragma warning restore CS8602, CS8604, CS8629