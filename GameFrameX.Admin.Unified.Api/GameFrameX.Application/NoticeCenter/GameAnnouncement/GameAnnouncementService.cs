using System.ComponentModel;
using GameFrameX.Application.NoticeCenter.GameAnnouncement.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Entity.Game.Online;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.NoticeCenter.GameAnnouncement;

/// <summary>
/// 游戏公告服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameAnnouncementService : GenericCrudService<Entity.Business.Game.Announcement.GameAnnouncementEntity, AddGameAnnouncementEntityRequest, UpdateGameAnnouncementEntityRequest, GameAnnouncementResponse, PageGameAnnouncementEntityRequest>
{
    private const string DefaultLanguage = "default";
    private readonly IOnlineLiveOpsDispatchService _dispatchService;

    public GameAnnouncementService(
        SqlSugarRepository<Entity.Business.Game.Announcement.GameAnnouncementEntity> repository,
        IOnlineLiveOpsDispatchService dispatchService) : base(repository)
    {
        _dispatchService = dispatchService;
    }

    /// <summary>
    /// 构建分页查询条件（含日期范围过滤）
    /// </summary>
    protected override ISugarQueryable<GameAnnouncementResponse> BuildPageQuery(PageGameAnnouncementEntityRequest input)
    {
        var language = input.Language?.Trim();
        var hasLanguage = !string.IsNullOrWhiteSpace(language);
        var isDefaultLanguage = language == DefaultLanguage;
        var query = Repository.AsQueryable()
                              .WhereIF(hasLanguage && !isDefaultLanguage, u => u.Language == language)
                              .WhereIF(hasLanguage && isDefaultLanguage, u => u.Language == language || u.Language == null || u.Language == string.Empty)
                              .WhereIF(input.AreaId > 0, u => u.AreaId == input.AreaId)
                              .WhereIF(!string.IsNullOrWhiteSpace(input.Title), u => u.Title.Contains(input.Title.Trim()))
                              .Select<GameAnnouncementResponse>()
            ;

        query = ApplyDateRangeFilter(query, input.StartTimeRange, "u." + nameof(GameAnnouncementResponse.StartTime));
        query = ApplyDateRangeFilter(query, input.EndTimeRange, "u." + nameof(GameAnnouncementResponse.EndTime));

        return query;
    }

    /// <summary>
    /// 新增前标准化多语言字段。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAnnouncementEntityRequest input)
    {
        NormalizeInput(input);
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.Announcement.GameAnnouncementEntity>(), "api/gameAnnouncement/add");
    }

    /// <summary>
    /// 更新前校验记录存在并标准化多语言字段。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAnnouncementEntityRequest input)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.Announcement.GameAnnouncementEntity>(), "api/gameAnnouncement/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        NormalizeInput(input);
    }

    private static void NormalizeInput(IGameAnnouncementRequest input)
    {
        input.Language = string.IsNullOrWhiteSpace(input.Language)
                             ? DefaultLanguage
                             : input.Language.Trim();
        input.TitleLocalizationKey = input.TitleLocalizationKey?.Trim() ?? string.Empty;
        input.ContentLocalizationKey = input.ContentLocalizationKey?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// 经 Online 统一下发当前公告（来源 change C343 / vault:C8 S7.7）：转调 OnlineLiveOpsDispatchService 单一入口（pushAnnouncement 通道），
    /// 来源类型固定注入 Announcement，存在性 / 应用归属 / 作用域校验在单一入口完成。
    /// </summary>
    [HttpPost("dispatchOnline")]
    [ApiDescriptionSettings(Name = "DispatchOnline")]
    [DisplayName("经Online统一下发")]
    public Task<OnlineLiveOpsDispatchResponse> DispatchOnlineAsync(OnlineLiveOpsSourceDispatchRequest input)
    {
        return _dispatchService.DispatchAsync(new OnlineLiveOpsDispatchRequest
        {
            Source = LiveOpsSourceKind.Announcement,
            BusinessKey = input.BusinessKey,
            ServerId = input.ServerId,
            SegmentId = input.SegmentId,
            Reason = input.Reason,
        });
    }
}
#pragma warning restore CS8602, CS8604, CS8629