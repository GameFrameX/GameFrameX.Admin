using GameFrameX.Application.Platform.Job;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
using GameFrameX.Core.Serialization;

namespace GameFrameX.Application.NoticeCenter.GameMail;

/// <summary>
/// 游戏邮件服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameMailService
    : GenericCrudService<Entity.Business.Game.GameMailEntity,
        AddGameMailEntityRequest, UpdateGameMailEntityRequest,
        GameMailResponse, PageGameMailEntityRequest>
{
    private readonly SqlSugarRepository<Entity.Business.Game.GameAreaEntity> _gameAreaEntityRepository;
    private readonly HttpClient _httpClientFactory;

    /// <summary>
    ///
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="systemGameAreaEntity"></param>
    /// <param name="httpClientFactory"></param>
    public GameMailService(SqlSugarRepository<Entity.Business.Game.GameMailEntity> repository, SqlSugarRepository<Entity.Business.Game.GameAreaEntity> systemGameAreaEntity, HttpClient httpClientFactory)
        : base(repository)
    {
        _httpClientFactory = httpClientFactory;
        _gameAreaEntityRepository = systemGameAreaEntity;
    }

    /// <summary>
    /// 邮件详情与列表采用一致的有效区服归属约束：跨应用、无归属或父区服损坏的历史邮件统一返回不存在，
    /// 防止通过直查详情探测其他应用或遗留数据是否存在。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [DisplayName("获取游戏邮件详情")]
    public override async Task<GameMailResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameMail/detail", "GET");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Where(mail => mail.Id == input.Id && (mail.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == mail.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()))
            .Select<GameMailResponse>()
            .FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    protected override ISugarQueryable<GameMailResponse> BuildPageQuery(PageGameMailEntityRequest input)
    {
        return Repository.AsQueryable()
                         // 与详情保持同一有效区服归属口径，跨应用或损坏区服关联不计入分页与搜索总数。
                         .Where(u => u.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                             .Where(area => area.Id == u.AreaId && area.ApplicationId == u.ApplicationId && area.IsDeleted == false).Any())
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey), u =>
                                      u.Title.Contains(input.SearchKey.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Title), u => u.Title.Contains(input.Title.Trim()))
                         .WhereIF(input.IsAllPost.HasValue, u => u.IsAllPost == input.IsAllPost.Value)
                         .WhereIF(input.Status.HasValue, u => u.Status == input.Status.Value)
                         .WhereIF(input.MailType.HasValue, u => u.MailType == input.MailType.Value)
                         .Select<GameMailResponse>();
    }

    /// <summary>
    /// 新增前校验角色并解析附件道具。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameMailEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMail/add");
        await ValidateTargetsAsync(input, applicationId);
    }

    /// <summary>写入或发信前整批校验收件人与道具归属；未知或跨应用目标统一拒绝，不截取可发送子集。</summary>
    private async Task ValidateTargetsAsync(GameMailBaseRequest input, long applicationId)
    {
        if (!long.TryParse(input.AreaId, out var areaId))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        var area = await _gameAreaEntityRepository.GetFirstAsync(u => u.Id == areaId && u.IsDeleted == false)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (area.ApplicationId <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, area.ApplicationId);

        if (!input.IsAllPost)
        {
            var playerIds = JsonHelper.Deserialize<List<string>>(input.PlayerIdListJson).Distinct().ToList();
            var count = await Repository.AsSugarClient().Queryable<Entity.Business.Game.GameRoleEntity>()
                .Where(role => role.AreaId == area.Id && role.IsDeleted == false && playerIds.Contains(role.Id.ToString()))
                .CountAsync();
            if (count != playerIds.Count)
            {
                throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            }
        }

        if (!input.AttachmentsJson.IsNullOrEmpty())
        {
            var list = JsonHelper.Deserialize<List<GamePropItem>>(input.AttachmentsJson);
            input.AttachmentsJson = string.Empty;

            // 批量预加载所有商品，避免 N+1 查询
            var goodsIds = list.Select(p => p.Id).Distinct().ToList();
            var goodsDict = (await Repository.AsSugarClient()
                                             .Queryable<Entity.Business.Game.GameGoodsEntity>()
                                             .Where(m => goodsIds.Contains(m.Id) && m.ApplicationId == area.ApplicationId && m.IsDeleted == false)
                                             .ToListAsync())
                .ToDictionary(m => m.Id);
            if (goodsDict.Count != goodsIds.Count)
            {
                throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            }

            var newList = new List<GamePropItem>();
            foreach (var attachmentItem in list)
            {
                if (goodsDict.TryGetValue(attachmentItem.Id, out var gameGoodsEntity))
                {
                    attachmentItem.ItemId = gameGoodsEntity.ConfigId;
                    newList.Add(attachmentItem);
                }
            }

            input.AttachmentsJson = JsonHelper.Serialize(newList, JsonSerializerOptionsProvider.Embedded);
        }
    }

    /// <summary>
    /// 更新前校验记录存在。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameMailEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMail/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, existing.ApplicationId);
        if (existing.Status != GameMailStatus.Draft)
            { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }
        await ValidateTargetsAsync(input, applicationId);
    }

    /// <summary>
    /// 发送游戏邮件
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Send")]
    public async Task SendAsync(BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMail/send");
        var entity = await Repository.GetFirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
        // 发送前重新校验持久化收件人与附件，历史草稿和编辑后的草稿同样受应用边界约束。
        var gameAreaEntity = await _gameAreaEntityRepository.GetFirstAsync(u => u.Id == entity.AreaId && u.IsDeleted == false
            && u.ApplicationId == entity.ApplicationId && u.ApplicationId > 0)
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var validation = entity.Adapt<AddGameMailEntityRequest>();
        await ValidateTargetsAsync(validation, applicationId);
        entity.AttachmentsJson = validation.AttachmentsJson;
        if (entity.Status != GameMailStatus.Draft)
            { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }

        List<long> playerIdArray;

        // 如果不是全区发的获取角色列表
        if (entity.IsAllPost)
        {
            playerIdArray = Repository.AsSugarClient().Queryable<Entity.Business.Game.GameRoleEntity>().Where(u => entity.AreaId == u.AreaId).ToList(m => m.Id);
        }
        else
        {
            var playerIdList = JsonHelper.Deserialize<List<string>>(entity.PlayerIdListJson);
            playerIdArray = Repository.AsSugarClient().Queryable<Entity.Business.Game.GameRoleEntity>().Where(u => entity.AreaId == u.AreaId && playerIdList.Contains(u.Id.ToString())).ToList(m => m.Id);
        }

        //获取所有的符合要求的邮件
        var expirationTimestamp = entity.ExpirationTime;
        var reqPostMailRequest = new PostMailRequest
        {
            Roles = playerIdArray,
            Title = entity.Title,
            SubTitle = entity.SubTitle ?? "",
            Content = entity.Body,
            PostType = entity.IsAllPost,
            ExpirationTime = expirationTimestamp,
            MailType = entity.MailType,
            IsTranslate = entity.IsTranslate ?? false,
        };
        if (!entity.AttachmentsJson.IsNullOrEmpty())
        {
            // 发送邮件
            var items = JsonHelper.Deserialize<List<GamePropItem>>(entity.AttachmentsJson);
            reqPostMailRequest.Items = items;
            foreach (var gamePropItemEntity in reqPostMailRequest.Items)
            {
                gamePropItemEntity.Id = gamePropItemEntity.ItemId;
            }
        }

        if (!await GameMailDeliveryClaim.TryClaimAsync(Repository.Context, entity))
            { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }
        var content = await _httpClientFactory.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "post_mail"), reqPostMailRequest);
        var resultData = content.ToHttpJsonResult<PostMailResponse>();
        if (resultData.IsSuccess)
        {
            await GameMailDeliveryClaim.CompleteAsync(Repository.Context, entity);
            return;
        }

        throw BusinessError.Oh(MailCampaignErrorCode.ServerCallFailed, new { resultData.Message });
    }
}
#pragma warning restore CS8602, CS8604, CS8629