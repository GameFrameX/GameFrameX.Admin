using GameFrameX.Client.Api.GameArea.Dto;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Service;

namespace GameFrameX.Client.Api.GameArea;

/// <summary>
///     程序版本控制器
/// </summary>
public class GameAreaController : BaseController<GameAreaEntity>
{
    private readonly IClientApiOptionsProvider _optionsProvider;

    /// <summary>
    /// </summary>
    /// <param name="service"></param>
    /// <param name="optionsProvider"></param>
    public GameAreaController(SqlSugarRepository<GameAreaEntity> service, IClientApiOptionsProvider optionsProvider) : base(service)
    {
        _optionsProvider = optionsProvider;
    }

    /// <summary>
    /// 按大区分类获取已验签应用的游戏区服；提供包名时必须与凭证归属一致。
    /// </summary>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(List<GameAreaClassifyResponse>))]
    public async Task<HttpJsonResultData<List<GameAreaClassifyResponse>>> GetAreaList([FromBody] GameAreaGetAreaListRequest gameAreaGetAreaListRequest)
    {
        var applicationId = await new GameFrameX.Client.Api.Services.PackageVersion.GameAppPackageResolver(PRepository.AsSugarClient())
            .RequireApplicationAsync(HttpContext, gameAreaGetAreaListRequest.PackageName);
        var catList = await PRepository.AsSugarClient().Queryable<GameAreaClassifyEntity>()
            .Where(c => c.ApplicationId == applicationId).ToListAsync();
        var gameAreaCatEntityList = new List<GameAreaClassifyResponse>(catList.Count);
        var gameAreaEntities = await PRepository.GetListAsync(area => area.ApplicationId == applicationId && area.ServerStatus != GameFrameX.Entity.Enum.GameServerStatus.Merged);
        var areaPolicy = await _optionsProvider.GetAreaPolicyAsync();
        foreach (var gameAreaCatEntity in catList)
        {
            var gameAreaCatEntityDto = gameAreaCatEntity.Adapt<GameAreaClassifyResponse>();
            var gameAreaList = gameAreaEntities.Where(m => m.ClassifyId == gameAreaCatEntity.Id && m.IsEnabled.GetValueOrDefault()).OrderByDescending(m => m.CreatedTime).ThenBy(m => m.IsRecommend).ToList();

            gameAreaCatEntityDto.GameAreaList = new List<GameAreaResponse>(gameAreaList.Count);
            foreach (var gameAreaEntity in gameAreaList)
            {
                var gameAreaEntityDto = gameAreaEntity.Adapt<GameAreaResponse>();
                if (areaPolicy.EnableReturnHttpManager)
                {
                    gameAreaEntityDto.HttpManageUrl = gameAreaEntity.HttpManageUrl;
                }
                else
                {
                    gameAreaEntityDto.HttpManageUrl = string.Empty;
                }

                gameAreaCatEntityDto.GameAreaList.Add(gameAreaEntityDto);
            }

            gameAreaCatEntityList.Add(gameAreaCatEntityDto);
        }

        return HttpJsonResultData<List<GameAreaClassifyResponse>>.Success(gameAreaCatEntityList);
    }
}