using SqlSugar;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Client.Api.GameLoginTicketKey.Dto;
using GameFrameX.Application.ClientDelivery.AppScope;
using GameFrameX.Client.Api.GameRole.Dto;
using GameFrameX.Client.Api.Middleware;
using GameFrameX.Client.Api.Services;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;

namespace GameFrameX.Client.Api.GameRole;

/// <summary>
/// 游戏角色控制器
/// </summary>
/// <remarks>角色经区服归属应用；读写前校验本人、应用与历史档案状态，禁止借更新迁移账号或区服。</remarks>
public class GameRoleController : BaseController<GameRoleEntity>
{
    private readonly HttpClient _httpClientFactory;
    private readonly ClientApiTokenIssuer _clientApiTokenIssuer;
    private readonly GameLoginTicketIssuer _gameLoginTicketIssuer;
    private readonly Repository<GameAreaEntity> _areaService;

    /// <summary>
    /// </summary>
    /// <param name="service"></param>
    /// <param name="httpClientFactory"></param>
    /// <param name="clientApiTokenIssuer"></param>
    /// <param name="gameLoginTicketIssuer"></param>
    /// <param name="areaService"></param>
    public GameRoleController(HttpClient httpClientFactory,
        SqlSugarRepository<GameRoleEntity> service,
        Repository<GameAreaEntity> areaService,
        ClientApiTokenIssuer clientApiTokenIssuer,
        GameLoginTicketIssuer gameLoginTicketIssuer) : base(service)
    {
        _httpClientFactory = httpClientFactory;
        _clientApiTokenIssuer = clientApiTokenIssuer;
        _gameLoginTicketIssuer = gameLoginTicketIssuer;
        _areaService = areaService;
    }

    /// <summary>
    /// 修改角色名称
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(PlayerChangeNameResponse))]
    public async Task<HttpJsonResultData<PlayerChangeNameResponse>> ChangePlayerName([FromBody] GamePlayerChangeNameRequest input)
    {
        if (input.Name.IsNullOrEmptyOrWhiteSpace())
        {
            return GameApiResult.Error<PlayerChangeNameResponse>(GameRoleErrorCode.RoleNameNotEmpty, "角色名称不能为空");
        }

        var gameRoleEntity = await PRepository.GetFirstAsync(u => u.Id == input.PlayerId);
        if (gameRoleEntity == null)
        {
            return GameApiResult.Error<PlayerChangeNameResponse>(GameRoleErrorCode.RoleNotFound, "角色不存在");
        }

        if (gameRoleEntity.AreaId != input.AreaId)
        {
            return HttpJsonResultData<PlayerChangeNameResponse>.NotFound();
        }
        await PlayerBusinessScope.RequireAsync(this, gameRoleEntity.UserId, input.AreaId);

        var gameAreaEntity = await _areaService.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).FirstAsync(u => u.Id == input.AreaId);
        if (gameAreaEntity == null)
        {
            return GameApiResult.Error<PlayerChangeNameResponse>(AreaErrorCode.AreaNotFound, "区服不存在");
        }

        var content = await _httpClientFactory.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.ClientDispatch, "req_player_change_name"), new PlayerChangeNameRequest { PlayerId = input.PlayerId, Name = input.Name, });
        if (content == null)
        {
            return GameApiResult.Error<PlayerChangeNameResponse>(SystemErrorCode.InnerError, "游戏服务器响应错误");
        }

        var httpJsonResultData = content.ToHttpJsonResult<PlayerChangeNameResponse>();
        if (!httpJsonResultData.IsSuccess)
        {
            return HttpJsonResultData<PlayerChangeNameResponse>.Error(httpJsonResultData.Code, "修改角色名称失败");
        }

        gameRoleEntity.Name = input.Name;
        var updateRows = await PRepository.Context.UpdateWithOptimisticLockAsync(gameRoleEntity);
        if (updateRows > 0)
        {
            return HttpJsonResultData<PlayerChangeNameResponse>.Success(httpJsonResultData.Data);
        }

        return GameApiResult.Error<PlayerChangeNameResponse>(SystemErrorCode.InnerError, "修改角色名称失败");
    }

    /// <summary>
    /// 增加游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameRoleResponse))]
    public async Task<HttpJsonResultData<GameRoleResponse>> Add([FromBody] AddGameRoleEntityRequest input)
    {
        await PlayerBusinessScope.RequireAsync(this, input.UserId, input.AreaId);
        var user = await PRepository.AsSugarClient().Queryable<GameUserEntity>().Where(u => u.Id == input.UserId).FirstAsync();
        if (user == null)
        {
            return GameApiResult.Error<GameRoleResponse>(AccountErrorCode.AccountExists, "账号不存在");
        }

        var gameAreaEntity = await PRepository.AsSugarClient().Queryable<GameAreaEntity>().Filter(null, true).Where(u => u.IsDeleted == false).Where(u => u.Id == input.AreaId).FirstAsync();
        if (gameAreaEntity == null)
        {
            return GameApiResult.Error<GameRoleResponse>(AreaErrorCode.AreaNotFound, "区服不存在");
        }

        if (gameAreaEntity.ServerStatus != GameServerStatus.Online)
        {
            return GameApiResult.Error<GameRoleResponse>(AreaErrorCode.AreaCannotRegister, "当前状态不能注册");
        }

        if (gameAreaEntity.ServerStatus == GameServerStatus.Full)
        {
            return GameApiResult.Error<GameRoleResponse>(AreaErrorCode.AreaHasFull, "当前区服已满员");
        }

        var content = await _httpClientFactory.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.ClientDispatch, "req_player_create"),
                                                                     new GamePlayerRegisterRequest
                                                                     {
                                                                         UserId = input.UserId,
                                                                         Name = input.Name,
                                                                         HairstyleConfigId = input.HairstyleConfigId,
                                                                         HeroConfigId = input.HeroConfigId,
                                                                     });
        if (content == null)
        {
            return GameApiResult.Error<GameRoleResponse>(SystemErrorCode.InnerError, "游戏服务器响应错误");
        }

        var respPlayerCreate = content.ToHttpJsonResult<PlayerCreateResponse>();
        if (respPlayerCreate.IsSuccess)
        {
            var entity = input.Adapt<GameRoleEntity>();
            entity.Id = respPlayerCreate.Data.PlayerInfo.Id;
            entity.Level = (int)respPlayerCreate.Data.PlayerInfo.Level;
            entity.CreatedTime = TimerHelper.UnixTimeSeconds();
            // entity.LastLoginTime = DateTime.Now;
            var res = await PRepository.InsertAsync(entity);
            if (res)
            {
                var result = entity.Adapt<GameRoleResponse>();
                result.HairstyleConfigId = input.HairstyleConfigId;
                result.HeroConfigId = input.HeroConfigId;
                return HttpJsonResultData<GameRoleResponse>.Success(result);
            }
        }

        return HttpJsonResultData<GameRoleResponse>.Error(respPlayerCreate.Code, "创建角色失败");
    }

    /// <summary>
    ///     删除游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> Delete([FromBody] DeleteGameRoleEntityRequest input)
    {
        var entity = await PRepository.GetFirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.NotFound();
        }

        await PlayerBusinessScope.RequireAsync(this, entity.UserId, entity.AreaId);

        await PRepository.FakeDeleteAsync(entity); //假删除
        // ponytail: 删除成败原本序列化 bool 进 data（"true"/"false"），C227 起 data 恒 null 由 code==0 表达成功；若未来需要区分软删失败，升级为携带状态的 Output
        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    /// <summary>
    ///     更新游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameRoleResponse))]
    public async Task<HttpJsonResultData<GameRoleResponse>> Update([FromBody] UpdateGameRoleEntityRequest input)
    {
        var entity = await PRepository.GetFirstAsync(x => x.Id == input.Id);
        if (entity == null)
        {
            return HttpJsonResultData<GameRoleResponse>.NotFound();
        }

        // 更新不能把已有角色迁移到另一个账号或区服。
        if (entity.UserId != input.UserId || entity.AreaId != input.AreaId)
        {
            return HttpJsonResultData<GameRoleResponse>.NotFound();
        }
        await PlayerBusinessScope.RequireAsync(this, entity.UserId, entity.AreaId);

        entity.Name = input.Name;
        await PRepository.Context.UpdateWithOptimisticLockAsync(entity);
        var result = entity.Adapt<GameRoleResponse>();
        return HttpJsonResultData<GameRoleResponse>.Success(result);
    }


    /// <summary>
    /// 获取账号角色列表
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(List<GameRoleResponse>))]
    public async Task<HttpJsonResultData<List<GameRoleResponse>>> GetList([FromBody] GetListGameRoleEntityRequest input)
    {
        var applicationId = await PlayerBusinessScope.RequireAsync(this, input.UserId);
        var gameRoleEntities = await PRepository.GetListAsync(role => role.UserId == input.UserId &&
            SqlFunc.Subqueryable<GameAreaEntity>().Where(area => area.Id == role.AreaId &&
                area.ApplicationId == applicationId && area.IsDeleted == false).Any());
        var result = new List<GameRoleResponse>(gameRoleEntities.Count);
        foreach (var entity in gameRoleEntities)
        {
            result.Add(entity.Adapt<GameRoleResponse>());
        }

        return HttpJsonResultData<List<GameRoleResponse>>.Success(result);
    }

    /// <summary>
    /// 登录当前应用及区服内的本人角色；应用档案或本应用处罚阻断时不签发票据。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameLoginTicketResponse))]
    public async Task<HttpJsonResultData<GameLoginTicketResponse>> Login([FromBody] GamePlayerLoginRequest input)
    {
        var tokenValidation = await _clientApiTokenIssuer.ValidateAsync(input.AccessToken);
        if (!tokenValidation.IsValid || (tokenValidation.SessionKeyId?.StartsWith("u2-session-", StringComparison.Ordinal) == true &&
            (!HttpContext.Items.TryGetValue(GameFrameX.Core.Middleware.ApplicationRuntimeResolver.VerifiedSignatureKeyItem, out var proof) ||
             proof is not GameFrameX.Core.Middleware.VerifiedSignatureKey { IsPlayerSession: true } session ||
             session.Kid != tokenValidation.SessionKeyId || session.ApplicationId != tokenValidation.ApplicationId)))
        {
            return GameApiResult.Error<GameLoginTicketResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }

        var user = await PRepository.AsSugarClient().Queryable<GameUserEntity>().Where(u => u.Id == tokenValidation.UserId).FirstAsync();
        if (user == null)
        {
            _gameLoginTicketIssuer.AuditRejected(tokenValidation.UserId, input.PlayerId, input.AreaId, "account_not_found");
            return GameApiResult.Error<GameLoginTicketResponse>(AccountErrorCode.AccountNotFound, "账号不存在");
        }

        if (user.Status == GameUserStatus.Deleted)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "account_deleted");
            return GameApiResult.Error<GameLoginTicketResponse>(AccountErrorCode.AccountDeleting, "账号处于注销状态");
        }

        if (user.Status != GameUserStatus.Active)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "account_disabled");
            return GameApiResult.Error<GameLoginTicketResponse>(AccountErrorCode.AccountDisabled, "账号已被禁用");
        }


        //区服状态判断
        var gameAreaEntity = await PRepository.AsSugarClient().Queryable<GameAreaEntity>().Filter(null, true).Where(u => u.IsDeleted == false).Where(u => u.Id == input.AreaId).FirstAsync();
        if (gameAreaEntity == null)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "area_not_found");
            return GameApiResult.Error<GameLoginTicketResponse>(AreaErrorCode.AreaNotFound, "区服不存在");
        }

        //不能登录
        if (gameAreaEntity.ServerStatus == GameServerStatus.Maintenance ||
            gameAreaEntity.ServerStatus == GameServerStatus.Offline ||
            gameAreaEntity.ServerStatus == GameServerStatus.Full)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "area_cannot_login");
            return GameApiResult.Error<GameLoginTicketResponse>(AreaErrorCode.AreaCannotLogin, "当前区服不能登录");
        }

        var entity = await PRepository.GetSingleAsync(a => a.Id == input.PlayerId && a.AreaId == input.AreaId);
        if (entity == null)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "role_not_found");
            return GameApiResult.Error<GameLoginTicketResponse>(GameRoleErrorCode.RoleNotFound, "角色不存在");
        }

        if (entity.UserId != user.Id)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "role_not_owned");
            return GameApiResult.Error<GameLoginTicketResponse>(AuthErrorCode.AuthorizeInvalid, "授权无效");
        }
        var applicationId = await PlayerBusinessScope.RequireAsync(this, user.Id, input.AreaId, input.AccessToken, tokenValidation);

        // 角色处罚同时限定应用和区服；遗留的错误归属处罚不能阻断其他应用。
        var now = TimerHelper.UnixTimeSeconds();
        var roleId = entity.Id.ToString();
        var roleBlocking = await PRepository.AsSugarClient().Queryable<GamePenaltyEntity>()
            .Where(p => p.ApplicationId == applicationId && p.TargetType == PenaltyTargetTypeEnum.Role && p.TargetId == roleId)
            .Where(p => p.Status == PenaltyStatusEnum.Active && (p.ExpireTime == null || p.ExpireTime > now))
            .Where(p => p.ActionType == PenaltyActionTypeEnum.Ban || p.ActionType == PenaltyActionTypeEnum.RestrictLogin)
            .Where(p => p.AreaId == null || p.AreaId == input.AreaId)
            .OrderBy(p => p.Id).FirstAsync();
        if (roleBlocking != null)
        {
            _gameLoginTicketIssuer.AuditRejected(user.Id, input.PlayerId, input.AreaId, "role_banned");
            return GameApiResult.Error<GameLoginTicketResponse>(GameRoleErrorCode.RoleBanned, $"角色已被封禁：{roleBlocking.Reason}");
        }

        var result = entity.Adapt<GameRoleResponse>();
        await TryRefreshPlayerInfo(entity, gameAreaEntity);

        var routeTarget = BuildRouteTarget(gameAreaEntity);
        if (tokenValidation.PurchaseEnvironment != null)
        {
            var policy = await PRepository.AsSugarClient().Queryable<GamePurchaseOrderPolicyEntity>()
                .Where(row => row.ApplicationId == applicationId && (row.AreaId == input.AreaId || row.AreaId == 0))
                .OrderByDescending(row => row.AreaId).FirstAsync();
            if (policy?.Environment != tokenValidation.PurchaseEnvironment)
                return GameApiResult.Error<GameLoginTicketResponse>(AuthErrorCode.AuthorizeInvalid, "订单会话与目标不匹配");
        }
        var ticket = await _gameLoginTicketIssuer.IssueAsync(new GameLoginTicketIssueContext(user.Id, entity.Id, input.AreaId, routeTarget,
            tokenValidation.ApplicationId, tokenValidation.PurchasePackageId, tokenValidation.PurchaseEnvironment));
        var output = new GameLoginTicketResponse
        {
            Player = result,
            GameLoginTicket = ticket.Ticket,
            TicketExpireTime = ticket.ExpireTime,
            TargetGameServerId = input.AreaId <= int.MaxValue ? (int)input.AreaId : null,
            TargetGameServerInstanceId = input.AreaId,
            TargetGameOuterHost = TryGetHost(gameAreaEntity.WebSocketUrl) ?? TryGetHost(gameAreaEntity.TcpSocketUrl),
            TargetGameOuterPort = TryGetPort(gameAreaEntity.WebSocketUrl) ?? TryGetPort(gameAreaEntity.TcpSocketUrl),
            RouteTarget = routeTarget,
        };

        return HttpJsonResultData<GameLoginTicketResponse>.Success(output);
    }

    private async Task TryRefreshPlayerInfo(GameRoleEntity entity, GameAreaEntity gameAreaEntity)
    {
        var areaAddress = GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.ClientDispatch, "req_player_get_info");
        var request = new PlayerGetInfoRequest
        {
            PlayerId = entity.Id,
        };

        try
        {
            var content = await _httpClientFactory.PostJsonToStringAsync(areaAddress, request);
            var response = content.ToHttpJsonResult<PlayerGetInfoResponse>();
            if (response.IsSuccess)
            {
                entity.Avatar = response.Data.PlayerInfo.Avatar;
                entity.State = response.Data.PlayerInfo.State;
                entity.AvatarFrame = response.Data.PlayerInfo.AvatarFrame;
                entity.CurrentLevelConfigId = response.Data.PlayerInfo.CurrentLevelConfigId;
                entity.LastLoginTime = TimerHelper.UnixTimeSeconds();
                entity.OnlineTime = response.Data.OnlineTime / 60;

                await PRepository.Context.UpdateWithOptimisticLockAsync(entity);
            }
        }
        catch (Exception ex)
        {
            LogHelper.Warning($"刷新玩家信息失败，不阻断 Game 登录票据签发。playerId={entity.Id} areaId={entity.AreaId} message={ex.Message}");
        }
    }


    private static string BuildRouteTarget(GameAreaEntity area)
    {
        if (area.WebSocketUrl.IsNotNullOrEmpty())
        {
            return area.WebSocketUrl;
        }

        if (area.TcpSocketUrl.IsNotNullOrEmpty())
        {
            return area.TcpSocketUrl;
        }

        return area.Id.ToString();
    }

    private static string TryGetHost(string value)
    {
#pragma warning disable CS8603 // 私有 helper：Uri 解析失败时返回 null，调用方用 ?? 链式回退，跨 DTO 非空属性是 ORM 既有约定
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri.Host : null;
#pragma warning restore CS8603
    }

    private static uint? TryGetPort(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Port > 0 ? (uint)uri.Port : null;
    }

    /// <summary>
    /// 获取账号角色详情
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameRoleResponse))]
    public async Task<HttpJsonResultData<GameRoleResponse>> Get([FromBody] GetGameRoleEntityRequest input)
    {
        await PlayerBusinessScope.RequireAsync(this, input.UserId, input.AreaId);
        var entity = await PRepository.GetSingleAsync(a => a.UserId == input.UserId && a.AreaId == input.AreaId);
        var result = entity.Adapt<GameRoleResponse>();
        return HttpJsonResultData<GameRoleResponse>.Success(result);
    }

    /// <summary>
    /// 根据角色id获取账号角色详情
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameRoleResponse))]
    public async Task<HttpJsonResultData<GameRoleResponse>> GetById([FromBody] GetByIdGameRoleEntityRequest input)
    {
        if (long.TryParse(input.Id, out var id))
        {
            var entity = await PRepository.GetFirstAsync(a => a.Id == id);
            if (entity == null)
            {
                return HttpJsonResultData<GameRoleResponse>.NotFound();
            }

            await PlayerBusinessScope.RequireAsync(this, entity.UserId, entity.AreaId);
            var result = entity.Adapt<GameRoleResponse>();
            var gameAreaEntity = await _areaService.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).FirstAsync(g => g.Id == entity.AreaId);
            if (gameAreaEntity.IsNotNull())
            {
                result.ServerName = gameAreaEntity.Name;
            }

            return HttpJsonResultData<GameRoleResponse>.Success(result);
        }

        return GameApiResult.Error<GameRoleResponse>(GameRoleErrorCode.RoleNotFound, "角色不存在");
    }
}
