using GameFrameX.Client.Api.GameAnnouncement.Dto;
using GameFrameX.Core.Const;
using GameFrameX.Entity.Business.Game.Announcement;

namespace GameFrameX.Client.Api.GameAnnouncement;

/// <summary>
/// 公告控制器
/// </summary>
/// <remarks>
/// 类名自 GameAnnouncementEntityServiceController 清理而来；调用方（游戏客户端）依赖既有路径，
/// 显式 [Route] 锁定旧 token 路由解析结果 api/GameAnnouncementService/[action]，确保路由零变化。
/// 不继承 BaseController&lt;T&gt;：其类级 token 路由 [controller] 会随类名解析为 api/GameAnnouncement 叠加出别名端点；
/// 本类直接继承 Controller 并自持仓储，路由仅显式声明一条。
/// </remarks>
[Route("api/GameAnnouncementService/[action]")]
[ApiController]
public class GameAnnouncementController : Controller
{
    private readonly SqlSugarRepository<GameAnnouncementEntity> _repository;

    /// <summary>
    ///
    /// </summary>
    /// <param name="repository"></param>
    public GameAnnouncementController(SqlSugarRepository<GameAnnouncementEntity> repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// 获取已验签应用内的全服公告；语言回退不能读取其他应用。
    /// </summary>
    /// <returns></returns>
    [HttpGet]
    [ProducesResponseType(200, Type = typeof(List<GameAnnouncementResponse>))]
    public async Task<HttpJsonResultData<List<GameAnnouncementResponse>>> List([FromQuery] GameAnnouncementListRequest input)
    {
        var applicationId = await new GameFrameX.Core.Middleware.ApplicationRuntimeResolver(_repository.AsSugarClient()).RequireAsync(HttpContext, areaId: input?.Id > 0 ? input.Id : null);
        var res = await GetActiveAnnouncements(applicationId, null, NormalizeLanguage(input?.Language));
        return HttpJsonResultData<List<GameAnnouncementResponse>>.Success(res);
    }

    /// <summary>
    /// 先验证区服与签名应用一致，再合并本区服和本应用全服公告。
    /// </summary>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(List<GameAnnouncementResponse>))]
    public async Task<HttpJsonResultData<List<GameAnnouncementResponse>>> ListByAreaId([FromQuery] GameAnnouncementListRequest input)
    {
        var language = NormalizeLanguage(input?.Language);
        var areaId = input?.Id > 0 ? input.Id : null;
        var applicationId = await new GameFrameX.Core.Middleware.ApplicationRuntimeResolver(_repository.AsSugarClient()).RequireAsync(HttpContext, areaId: areaId);
        var res = await GetActiveAnnouncements(applicationId, areaId, language);
        return HttpJsonResultData<List<GameAnnouncementResponse>>.Success(res);
    }

    private async Task<List<GameAnnouncementResponse>> GetActiveAnnouncements(long applicationId, long? areaId, string language)
    {
        var result = new List<GameAnnouncementResponse>();
        if (areaId.HasValue)
        {
            result.AddRange(await GetAnnouncementBucket(applicationId, areaId.Value, language));
        }

        result.AddRange(await GetAnnouncementBucket(applicationId, null, language));
        return result.OrderBy(u => u.AreaId.HasValue ? 0 : 1)
                     .ThenBy(u => u.Priority)
                     .ThenByDescending(u => u.CreatedTime)
                     .ToList();
    }

    private async Task<List<GameAnnouncementResponse>> GetAnnouncementBucket(long applicationId, long? areaId, string language)
    {
        if (!string.Equals(language, GameDimensionConst.LanguageDefault, StringComparison.OrdinalIgnoreCase))
        {
            var localized = await QueryActiveAnnouncements(applicationId, areaId, language, false);
            if (localized.Count > 0)
            {
                return localized;
            }
        }

        return await QueryActiveAnnouncements(applicationId, areaId, GameDimensionConst.LanguageDefault, true);
    }

    private Task<List<GameAnnouncementResponse>> QueryActiveAnnouncements(long applicationId, long? areaId, string language, bool includeEmptyLanguage)
    {
        var now = TimerHelper.UnixTimeSeconds();
#pragma warning disable CS8629 // WhereIF 条件守卫已确保 areaId.Value 仅在 HasValue=true 时进入表达式树
        var areaIdValue = areaId.GetValueOrDefault();
#pragma warning restore CS8629
        return _repository.AsQueryable()
                          // 全服公告仅表示本应用的全部区服，不能扩展为全库公告。
                          .Where(u => u.ApplicationId == applicationId)
                          .Where(u => u.IsActive && u.EndTime > now && u.StartTime < now)
                          .WhereIF(areaId.HasValue, u => u.AreaId == areaIdValue)
                          .WhereIF(!areaId.HasValue, u => u.AreaId == null)
                          .WhereIF(!includeEmptyLanguage, u => u.Language == language)
                          .WhereIF(includeEmptyLanguage, u => u.Language == language || u.Language == null || u.Language == string.Empty)
                          .OrderBy(u => u.Priority)
                          .Select<GameAnnouncementResponse>()
                          .ToListAsync();
    }

    private static string NormalizeLanguage(string? language)
    {
        return string.IsNullOrWhiteSpace(language) ? GameDimensionConst.LanguageDefault : language.Trim();
    }
}
