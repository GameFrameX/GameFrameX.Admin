// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相应法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任。

using System.ComponentModel;
using GameFrameX.Application.ServerCenter.Mail;
using GameFrameX.Application.NoticeCenter.GameMailCampaign.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Game.Mail;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Foundation.Json;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.NoticeCenter.GameMailCampaign;

/// <summary>
/// 运营邮件 Campaign 草稿/发布/撤回管理服务。路由前缀 /api/gameMailCampaignEntity（历史框架 去后缀 + lowerCamelCase）。
/// <para>Draft/明确拒绝的 Failed 可编辑发布；调用前持久化 Publishing/Revoking 占位，未知结果须核对游戏服记录，不自动重试；Published 仅可撤回，Revoked 不可逆。</para>
/// <para>与既有 <c>GameMailService</c>（直发 post_mail）是两套独立系统，不合并。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameMailCampaignService
    : GenericCrudService<GameMailCampaignEntity,
        AddGameMailCampaignEntityRequest, UpdateGameMailCampaignEntityRequest,
        GameMailCampaignResponse, PageGameMailCampaignEntityRequest>
{
    private readonly SqlSugarRepository<Entity.Business.Game.GameAreaEntity> _gameAreaRepository;
    private readonly IMailCampaignServerClient _serverClient;
    private readonly IOnlineLiveOpsDispatchService _dispatchService;
    private readonly CurrentUserContext _currentUserContext;

    /// <summary>
    ///
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="gameAreaRepository"></param>
    /// <param name="serverClient"></param>
    /// <param name="dispatchService"></param>
    /// <param name="currentUserContext"></param>
    public GameMailCampaignService(SqlSugarRepository<GameMailCampaignEntity> repository,
        SqlSugarRepository<Entity.Business.Game.GameAreaEntity> gameAreaRepository,
        IMailCampaignServerClient serverClient,
        IOnlineLiveOpsDispatchService dispatchService,
        CurrentUserContext currentUserContext)
        : base(repository)
    {
        _gameAreaRepository = gameAreaRepository;
        _serverClient = serverClient;
        _dispatchService = dispatchService;
        _currentUserContext = currentUserContext;
    }

    /// <summary>
    /// 运营邮件活动详情与列表共享有效区服归属判定，跨应用、无归属或父区服已跨应用/软删的记录均按不存在返回 404。
    /// </summary>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [DisplayName("获取运营邮件活动详情")]
    public override async Task<GameMailCampaignResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/detail", "GET");
        return await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Where(campaign => campaign.Id == input.Id && (campaign.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                .Where(area => area.Id == campaign.AreaId && area.ApplicationId == applicationId && area.IsDeleted == false).Any()))
            .Select<GameMailCampaignResponse>()
            .FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    /// <summary>
    /// 分页查询：按 Name / MailType / PublishStatus / TemplateId / ServerCampaignId / AreaId 过滤。
    /// </summary>
    protected override ISugarQueryable<GameMailCampaignResponse> BuildPageQuery(PageGameMailCampaignEntityRequest input)
    {
        return Repository.AsQueryable()
                         .Where(u => u.AreaId <= 0 || SqlFunc.Subqueryable<Entity.Business.Game.GameAreaEntity>()
                             .Where(area => area.Id == u.AreaId && area.ApplicationId == u.ApplicationId && area.IsDeleted == false).Any())
                         .WhereIF(input.AreaId.HasValue, u => u.AreaId == input.AreaId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .WhereIF(input.MailType.HasValue, u => u.MailType == input.MailType.Value)
                         .WhereIF(input.PublishStatus.HasValue, u => u.PublishStatus == input.PublishStatus.Value)
                         .WhereIF(input.TemplateId.HasValue, u => u.TemplateId == input.TemplateId.Value)
                         .WhereIF(input.ServerCampaignId.HasValue, u => u.ServerCampaignId == input.ServerCampaignId.Value)
                         .Select<GameMailCampaignResponse>();
    }

    /// <summary>
    /// 新增前校验内容（多语言标题至少 1 项、附件数量&gt;0）。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameMailCampaignEntityRequest input)
    {
        ValidateDraftContent(input.TitlesJson, input.AttachmentsJson);
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/add");
        await ValidateReferencesAsync(input.Adapt<GameMailCampaignEntity>(), applicationId);
    }

    /// <summary>
    /// 更新前：仅 Draft 可编辑（Published/Revoked 主体不可变）；AreaId 从既有实体回填不可变。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameMailCampaignEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/update");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, existing.ApplicationId);

        if (!IsEditableDraft(existing))
        {
            throw BusinessError.Oh(MailCampaignErrorCode.AlreadyPublishedOrRevoked);
        }

        input.AreaId = existing.AreaId;
        // 状态机字段回填：编辑只改内容，发布状态/最近服务端结果保持原值
        input.PublishStatus = existing.PublishStatus;
        input.LastServerCode = existing.LastServerCode;
        input.LastServerMessage = existing.LastServerMessage;
        ValidateDraftContent(input.TitlesJson, input.AttachmentsJson);
        await ValidateReferencesAsync(input.Adapt<GameMailCampaignEntity>(), applicationId);
    }

    /// <summary>
    /// 删除：仅 Draft/Failed 可删除（Published/Revoked 主体不可删）。
    /// </summary>
    [DisplayName("删除邮件活动")]
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/delete");
        var existing = await Repository.GetFirstAsync(u => u.Id == input.Id);
        if (existing == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, existing.ApplicationId);

        if (!IsEditableDraft(existing))
        {
            throw BusinessError.Oh(MailCampaignErrorCode.AlreadyPublishedOrRevoked);
        }

        await base.DeleteAsync(input);
    }

    /// <summary>
    /// 预览前校验当前应用、独立预览动作及全部收件关联；调用 Server preview，不落库、不改状态。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Preview")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<PreviewMailCampaignEntityResponse> PreviewAsync(PreviewMailCampaignEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/preview");
        var entity = await Repository.GetFirstAsync(u => u.Id == input.Id && u.ApplicationId == applicationId && u.IsDeleted == false)
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        // 收件目标预览也会读取关联对象；跨应用模板、渠道、区服与附件必须在远端请求前拒绝。
        await ValidateReferencesAsync(entity, applicationId);
        var gameArea = await ResolveAreaAsync(entity.AreaId);

        var request = BuildPreviewRequest(entity);
        var response = await _serverClient.PreviewAsync(gameArea, request);
        return new PreviewMailCampaignEntityResponse
        {
            Code = response.Code,
            EstimatedHitCount = response.EstimatedHitCount,
            Message = response.Message,
        };
    }

    /// <summary>
    /// 发布前原子占位；成功保留游戏服回执，明确参数拒绝可修正重试，网络或未知结果保留 Publishing 待核对。
    /// <para>仅 Draft/Failed 可发布；进程中断或本地回写失败不释放发送权。</para>
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Publish")]
    public async Task<PublishMailCampaignEntityResponse> PublishAsync(PublishMailCampaignEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/publish");
        var entity = await Repository.GetFirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
        await ValidateReferencesAsync(entity, applicationId);
        if (!IsEditableDraft(entity))
        {
            throw BusinessError.Oh(MailCampaignErrorCode.AlreadyPublishedOrRevoked);
        }

        var gameArea = await ResolveAreaAsync(entity.AreaId);
        var request = BuildPublishRequest(entity);
        request.Operator = GetCurrentOperator();
        await ClaimAsync(entity, MailCampaignPublishStatus.Publishing);
        PublishMailCampaignResponse response;
        try
        {
            response = await _serverClient.PublishAsync(gameArea, request);
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is InvalidOperationException || ex is TaskCanceledException)
        {
            // 请求可能已被远端执行；保留占位，禁止将网络异常当作可重试失败。
            entity.LastServerCode = MailCampaignServerCode.NetworkError;
            entity.LastServerMessage = "发布结果未知，请核对游戏服记录：" + ex.Message;
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                            .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId && p.RowVersion == entity.RowVersion && p.PublishStatus == MailCampaignPublishStatus.Publishing)
                            .UpdateColumns(p => new { p.PublishStatus, p.LastServerCode, p.LastServerMessage, })
                            .ExecuteCommandAsync());
            throw BusinessError.Oh(MailCampaignErrorCode.ServerCallFailed, new { Message = ex.Message, });
        }

        entity.LastServerCode = response.Code;
        entity.LastServerMessage = response.Message;

        if (response.Code == MailCampaignServerCode.Ok)
        {
            entity.ServerCampaignId = response.CampaignId;
            entity.PublishVersion = response.Version;
            entity.PublishedTime = response.PublishedTime;
            entity.PublishStatus = MailCampaignPublishStatus.Published;
            entity.PublishOperator = GetCurrentOperator();
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                            .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId && p.RowVersion == entity.RowVersion && p.PublishStatus == MailCampaignPublishStatus.Publishing)
                            .UpdateColumns(p => new
                            {
                                p.ServerCampaignId, p.PublishVersion, p.PublishedTime, p.PublishStatus,
                                p.PublishOperator, p.LastServerCode, p.LastServerMessage,
                            })
                            .ExecuteCommandAsync());
        }
        else
        {
            entity.PublishStatus = IsDefiniteRejection(response.Code) ? MailCampaignPublishStatus.Failed : MailCampaignPublishStatus.Publishing;
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                            .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId && p.RowVersion == entity.RowVersion && p.PublishStatus == MailCampaignPublishStatus.Publishing)
                            .UpdateColumns(p => new { p.PublishStatus, p.LastServerCode, p.LastServerMessage, })
                            .ExecuteCommandAsync());
            throw BusinessError.Oh(MapServerCodeToErrorCode(response.Code), new { response.Message, });
        }

        return new PublishMailCampaignEntityResponse
        {
            Code = response.Code,
            CampaignId = response.CampaignId,
            Version = response.Version,
            PublishedTime = response.PublishedTime,
            Message = response.Message,
        };
    }

    /// <summary>
    /// 撤回 Campaign：调用 Server revoke。仅 Published 可撤回（撤回不可逆，已发放资产不回滚）。Ok 时回写 RevokedTime/RevokeOperator 并置 Revoked。
    /// </summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Revoke")]
    public async Task<RevokeMailCampaignEntityResponse> RevokeAsync(RevokeMailCampaignEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMailCampaign/revoke");
        var entity = await Repository.GetFirstAsync(u => u.Id == input.Id) ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireSameApplication(applicationId, entity.ApplicationId);
        await ValidateReferencesAsync(entity, applicationId);
        if (entity.PublishStatus != MailCampaignPublishStatus.Published)
        {
            throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden);
        }

        var gameArea = await ResolveAreaAsync(entity.AreaId);
        var request = new RevokeMailCampaignRequest
        {
            CampaignId = entity.ServerCampaignId,
            Operator = GetCurrentOperator(),
        };
        await ClaimAsync(entity, MailCampaignPublishStatus.Revoking);
        var response = await _serverClient.RevokeAsync(gameArea, request);

        entity.LastServerCode = response.Code;
        entity.LastServerMessage = response.Message;

        if (response.Code == MailCampaignServerCode.Ok)
        {
            entity.RevokedTime = response.RevokedTime;
            entity.RevokeOperator = GetCurrentOperator();
            entity.PublishStatus = MailCampaignPublishStatus.Revoked;
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                            .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId && p.RowVersion == entity.RowVersion && p.PublishStatus == MailCampaignPublishStatus.Revoking)
                            .UpdateColumns(p => new { p.RevokedTime, p.RevokeOperator, p.PublishStatus, p.LastServerCode, p.LastServerMessage, })
                            .ExecuteCommandAsync());
        }
        else
        {
            entity.PublishStatus = IsDefiniteRejection(response.Code) ? MailCampaignPublishStatus.Published : MailCampaignPublishStatus.Revoking;
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(entity)
                .Where(p => p.Id == entity.Id && p.ApplicationId == applicationId && p.RowVersion == entity.RowVersion && p.PublishStatus == MailCampaignPublishStatus.Revoking)
                .UpdateColumns(p => new { p.PublishStatus, p.LastServerCode, p.LastServerMessage })
                .ExecuteCommandAsync());
            throw BusinessError.Oh(MapServerCodeToErrorCode(response.Code), new { response.Message, });
        }

        return new RevokeMailCampaignEntityResponse
        {
            Code = response.Code,
            CampaignId = response.CampaignId,
            RevokedTime = response.RevokedTime,
            Message = response.Message,
        };
    }

    /// <summary>
    /// 经 Online 统一下发当前 Campaign（来源 change / vault: .7，方案C）：转调 OnlineLiveOpsDispatchService 单一入口（publish_mail_campaign 通道）。
    /// <para>邮件不重复下发：单一入口只收 Published（同目标 ServerId==AreaId 合并返回首次发布回执）；Draft/Failed/Revoked 拒绝并指引走本服务 publish 链路。</para>
    /// </summary>
    [HttpPost("dispatchOnline")]
    [ApiDescriptionSettings(Name = "DispatchOnline")]
    [DisplayName("经Online统一下发")]
    public Task<OnlineLiveOpsDispatchResponse> DispatchOnlineAsync(OnlineLiveOpsSourceDispatchRequest input)
    {
        return _dispatchService.DispatchAsync(new OnlineLiveOpsDispatchRequest
        {
            Source = LiveOpsSourceKind.MailCampaign,
            BusinessKey = input.BusinessKey,
            ServerId = input.ServerId,
            SegmentId = input.SegmentId,
            Reason = input.Reason,
        });
    }

    /// <summary>以应用、对象、原状态和快照版本原子占位；未知结果不释放，不在远端调用期间持有事务。</summary>
    private async Task ClaimAsync(GameMailCampaignEntity entity, MailCampaignPublishStatus pending)
    {
        if (Repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("发布占位必须独立提交后才能调用游戏服。"); }
        var previous = entity.PublishStatus;
        // 旧库空版本首次写入视为零；部分 provider 将读取到的 NULL 映射为实体初始值 0。
        var expected = entity.RowVersion.GetValueOrDefault();
        var claimedVersion = checked(expected + 1);
        var rows = await Repository.Context.Updateable<GameMailCampaignEntity>()
            .SetColumns(p => p.PublishStatus == pending)
            .SetColumns(p => p.RowVersion == claimedVersion)
            .SetColumns(p => p.LastServerMessage == "操作中或结果未知；核对游戏服记录前禁止重试。")
            .Where(p => p.Id == entity.Id && p.ApplicationId == entity.ApplicationId && p.IsDeleted == false
                && p.PublishStatus == previous)
            .Where(p => p.RowVersion == expected || (expected == 0 && p.RowVersion == null))
            .ExecuteCommandAsync();
        if (rows != 1) { throw BusinessError.Oh(MailCampaignErrorCode.StateOperationForbidden); }
        entity.RowVersion = claimedVersion;
        entity.PublishStatus = pending;
    }

    /// <summary>历史 Failed 可能来源于网络异常；只有明确未发布的拒绝回执才允许编辑、删除或重试。</summary>
    private static bool IsEditableDraft(GameMailCampaignEntity entity) =>
        entity.PublishStatus == MailCampaignPublishStatus.Draft ||
        entity.PublishStatus == MailCampaignPublishStatus.Failed && IsDefiniteRejection(entity.LastServerCode);

    /// <summary>仅协议明确的参数校验拒绝可恢复原态；已存在、已撤回和未知码必须先核对。</summary>
    private static bool IsDefiniteRejection(MailCampaignServerCode code) => code is
        MailCampaignServerCode.InvalidCampaignParameter or MailCampaignServerCode.InvalidReward or MailCampaignServerCode.Unsupported;

    /// <summary>
    /// 解析目标区服（调用 Server 接口的目标地址由区服 HttpManageUrl + FulfillmentApiPrefix 承载，来源 change）。
    /// </summary>
    private async Task<Entity.Business.Game.GameAreaEntity> ResolveAreaAsync(long areaId)
    {
        var area = await _gameAreaRepository.GetFirstAsync(u => u.Id == areaId);
        if (area == null || string.IsNullOrWhiteSpace(area.HttpManageUrl))
        {
            throw BusinessError.Oh("区服不存在或未配置管理地址(HttpManageUrl)");
        }

        return area;
    }

    /// <summary>在任何状态写入和远程调用前完整校验模板、全部区服、渠道与道具；跨应用输入不产生部分发布。</summary>
    private async Task ValidateReferencesAsync(GameMailCampaignEntity entity, long applicationId)
    {
        var area = await _gameAreaRepository.GetFirstAsync(u => u.Id == entity.AreaId && u.ApplicationId == applicationId && u.IsDeleted == false)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        if (entity.TemplateId > 0 && !await Repository.Context.Queryable<Entity.Business.Game.GameMailTemplateEntity>()
            .AnyAsync(u => u.Id == entity.TemplateId && u.ApplicationId == applicationId && u.IsDeleted == false))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        var servers = DeserializeList<long>(entity.ServerIdsJson).Distinct().ToList();
        if (servers.Count > 0 && await _gameAreaRepository.AsQueryable()
            .CountAsync(u => servers.Contains(u.Id) && u.ApplicationId == applicationId && u.IsDeleted == false) != servers.Count)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        var channels = DeserializeList<long>(entity.ChannelIdsJson).Distinct().ToList();
        if (channels.Count > 0 && await Repository.Context.Queryable<Entity.Business.ChannelDefinitionEntity>()
            .CountAsync(u => channels.Contains(u.Id) && u.ApplicationId == applicationId && u.IsDeleted == false) != channels.Count)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
        var items = DeserializeList<MailCampaignAttachment>(entity.AttachmentsJson).Select(u => u.ItemId).Distinct().ToList();
        if (items.Count > 0 && await Repository.Context.Queryable<Entity.Business.Game.GameGoodsEntity>()
            .Where(u => items.Contains(u.ConfigId) && u.ApplicationId == applicationId && u.IsDeleted == false)
            .Select(u => u.ConfigId).Distinct().CountAsync() != items.Count)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

    /// <summary>
    /// 校验草稿内容：多语言标题至少 1 项；附件每项数量 &gt; 0（与 Server 校验对齐，提前在 Admin 拦截）。
    /// </summary>
    private static void ValidateDraftContent(string titlesJson, string attachmentsJson)
    {
        var titles = string.IsNullOrWhiteSpace(titlesJson)
                         ? new List<MailLocalizedContent>()
                         : JsonHelper.Deserialize<List<MailLocalizedContent>>(titlesJson);
        if (titles.Count == 0)
        {
            throw BusinessError.Oh("多语言标题至少需要1项");
        }

        if (!string.IsNullOrWhiteSpace(attachmentsJson))
        {
            var attachments = JsonHelper.Deserialize<List<MailCampaignAttachment>>(attachmentsJson);
            if (attachments.Any(a => a.Amount <= 0))
            {
                throw BusinessError.Oh("附件数量必须大于0");
            }
        }
    }

    private static PreviewMailCampaignRequest BuildPreviewRequest(GameMailCampaignEntity entity)
    {
        return new PreviewMailCampaignRequest
        {
            MailType = entity.MailType,
            Titles = DeserializeList<MailLocalizedContent>(entity.TitlesJson),
            Contents = DeserializeList<MailLocalizedContent>(entity.ContentsJson),
            Attachments = DeserializeList<MailCampaignAttachment>(entity.AttachmentsJson),
            ServerIds = DeserializeIntList(entity.ServerIdsJson),
            ChannelIds = DeserializeIntList(entity.ChannelIdsJson),
            MinLevel = entity.MinLevel,
            MaxLevel = entity.MaxLevel,
            ExpireAttachmentPolicy = entity.ExpireAttachmentPolicy,
            ExpireTime = entity.ExpireTime,
        };
    }

    private static PublishMailCampaignRequest BuildPublishRequest(GameMailCampaignEntity entity)
    {
        return new PublishMailCampaignRequest
        {
            CampaignId = entity.ServerCampaignId,
            TemplateId = entity.TemplateId,
            MailType = entity.MailType,
            Titles = DeserializeList<MailLocalizedContent>(entity.TitlesJson),
            Contents = DeserializeList<MailLocalizedContent>(entity.ContentsJson),
            SenderNames = DeserializeList<MailLocalizedContent>(entity.SenderNamesJson),
            Attachments = DeserializeList<MailCampaignAttachment>(entity.AttachmentsJson),
            ServerIds = DeserializeIntList(entity.ServerIdsJson),
            ChannelIds = DeserializeIntList(entity.ChannelIdsJson),
            MinLevel = entity.MinLevel,
            MaxLevel = entity.MaxLevel,
            ExpireAttachmentPolicy = entity.ExpireAttachmentPolicy,
            ExpireTime = entity.ExpireTime,
        };
    }

    private static List<T> DeserializeList<T>(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? new List<T>() : JsonHelper.Deserialize<List<T>>(json);
    }

    private static List<int> DeserializeIntList(string json)
    {
        return string.IsNullOrWhiteSpace(json) ? new List<int>() : JsonHelper.Deserialize<List<int>>(json);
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

    /// <summary>
    /// Server 业务码 → Admin ErrorCode映射。
    /// </summary>
    private static MailCampaignErrorCode MapServerCodeToErrorCode(MailCampaignServerCode code)
    {
        switch (code)
        {
            case MailCampaignServerCode.HasExist:
                return MailCampaignErrorCode.AlreadyPublishedOrRevoked;
            case MailCampaignServerCode.CampaignAlreadyRevoked:
                return MailCampaignErrorCode.AlreadyRevoked;
            case MailCampaignServerCode.CampaignNotFound:
                return MailCampaignErrorCode.CampaignNotFound;
            case MailCampaignServerCode.InvalidCampaignParameter:
            case MailCampaignServerCode.InvalidReward:
            case MailCampaignServerCode.Unsupported:
                return MailCampaignErrorCode.ParameterInvalid;
            case MailCampaignServerCode.Ok:
            default:
                return MailCampaignErrorCode.ServerCallFailed;
        }
    }
}
#pragma warning restore CS8602, CS8604, CS8629
