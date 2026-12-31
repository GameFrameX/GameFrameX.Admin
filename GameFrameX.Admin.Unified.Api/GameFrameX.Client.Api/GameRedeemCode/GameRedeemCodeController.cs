using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Client.Api.GameRedeemCode.Dto;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Client.Api.GameRedeemCode;

/// <summary>
/// 兑换码控制器
/// </summary>
public class GameRedeemCodeController : BaseController<GameRedeemCodeEntity>
{
    private readonly SqlSugarRepository<GameRedeemCodeUseRecordEntity> _recordService;
    private readonly SqlSugarRepository<GameRedeemCodeChannelEntity> _channelRepository;
    private readonly SqlSugarRepository<GameRedeemCodeChannelRoleUsageEntity> _channelRoleUsageRepository;
    private readonly HttpClient _httpClientFactory;
    private readonly SqlSugarRepository<GameAreaEntity> _areaRepository;

    /// <summary>
    /// </summary>
    /// <param name="service"></param>
    /// <param name="recordService"></param>
    /// <param name="channelRepository"></param>
    /// <param name="channelRoleUsageRepository"></param>
    /// <param name="areaService"></param>
    /// <param name="httpClientFactory"></param>
    public GameRedeemCodeController(
        SqlSugarRepository<GameRedeemCodeEntity> service,
        SqlSugarRepository<GameRedeemCodeUseRecordEntity> recordService,
        SqlSugarRepository<GameRedeemCodeChannelEntity> channelRepository,
        SqlSugarRepository<GameRedeemCodeChannelRoleUsageEntity> channelRoleUsageRepository,
        SqlSugarRepository<GameAreaEntity> areaService,
        HttpClient httpClientFactory) : base(service)
    {
        _recordService = recordService;
        _channelRepository = channelRepository;
        _channelRoleUsageRepository = channelRoleUsageRepository;
        _httpClientFactory = httpClientFactory;
        _areaRepository = areaService;
    }

    /// <summary>
    /// 消费兑换码
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(typeof(BaseOperationAckResponse), 200)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> Consume([FromBody] GameRedeemCodeConsumeRequest input)
    {
        var database = PRepository.AsSugarClient();
        // 包身份入口：分包只取签名覆盖的请求体，必须属于已验签应用并落在请求区服的应用内。
        var packageOwner = await PaymentPackageScope.RequireApplicationAsync(database, HttpContext, input.PackageId, input.AreaId);
        if (packageOwner == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var applicationId = packageOwner.Value;
        var role = await database.Queryable<GameRoleEntity>().FirstAsync(x => x.Id == input.RoleId && x.AreaId == input.AreaId && x.IsDeleted == false);
        if (role == null)
            { return HttpJsonResultData<BaseOperationAckResponse>.Error((int)GameRoleErrorCode.RoleNotFound, ErrorLocalizer.Localize(GameRoleErrorCode.RoleNotFound)); }
        await PlayerBusinessScope.RequireAsync(this, role.UserId, input.AreaId);
        var gameRedeemCodeEntity = await PRepository.GetAsync(m => m.Code == input.Code && m.ApplicationId == applicationId);
        if (gameRedeemCodeEntity == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeNotFound, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeNotFound));
        }
        if (gameRedeemCodeEntity.AreaId > 0 && gameRedeemCodeEntity.AreaId != input.AreaId)
            { return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AreaErrorCode.AreaNotFound, ErrorLocalizer.Localize(AreaErrorCode.AreaNotFound)); }

        if (!gameRedeemCodeEntity.IsActive)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeNotActive, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeNotActive));
        }

        if (gameRedeemCodeEntity.UsageLimit > 0 && gameRedeemCodeEntity.UsageLimit <= gameRedeemCodeEntity.UsedCount)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeLimit, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeLimit));
        }

        if (!(gameRedeemCodeEntity.StartTime < TimerHelper.UnixTimeSeconds() && gameRedeemCodeEntity.EndTime > TimerHelper.UnixTimeSeconds()))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeExpired, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeExpired));
        }

        GameAreaEntity gameAreaEntity;
        // 如果兑换码没有指定区服，则使用默认区服
        if (gameRedeemCodeEntity.AreaId <= 0)
        {
            // 未绑定单一区服的兑换码只允许在其所属应用内核销。
            gameAreaEntity = await _areaRepository.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).SingleAsync(m => m.Id == input.AreaId && m.ApplicationId == applicationId);
            if (gameAreaEntity == null)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AreaErrorCode.AreaNotFound, ErrorLocalizer.Localize(AreaErrorCode.AreaNotFound));
            }
        }
        else
        {
            // 获取兑换码的指定区服信息
            gameAreaEntity = await _areaRepository.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).SingleAsync(m => m.Id == gameRedeemCodeEntity.AreaId);
            if (gameAreaEntity == null)
            {
                return HttpJsonResultData<BaseOperationAckResponse>.Error((int)AreaErrorCode.AreaNotFound, ErrorLocalizer.Localize(AreaErrorCode.AreaNotFound));
            }
        }

        // 查询消费记录
        var hasExits = await _recordService.AsQueryable().AnyAsync(entity => entity.Code == gameRedeemCodeEntity.Code && entity.PlayerId == input.RoleId);

        if (hasExits)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeUsed, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeUsed));
        }

        // 组级角色次数预检：兑换码归属渠道/分组时，按 (ChannelId, RoleId) 维度校验每角色可用次数。
        // 客户端请求体不传 ChannelId，服务端从兑换码反推，禁止已删除渠道兑换。
        var channelContext = await ResolveChannelRoleUsageAsync(gameRedeemCodeEntity, input.RoleId);
        if (channelContext.Rejected)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeNotFound, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeNotFound));
        }

        if (channelContext.LimitReached)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeChannelRoleLimit, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeChannelRoleLimit));
        }

        var propItems = JsonHelper.Deserialize<List<PropertyItemResponse>>(gameRedeemCodeEntity.Contents);
        foreach (var propertyItem in propItems)
        {
            propertyItem.Id = propertyItem.ItemId;
        }

        var reqGamePlayerOrderSendItemRequest = new GamePlayerOrderSendItemRequest
        {
            PlayerId = input.RoleId,
            Items = propItems,
        };

        // 和游戏服务器交互发送奖励
        var content = await _httpClientFactory.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.Fulfillment, "req_player_send_item"), reqGamePlayerOrderSendItemRequest);
        LogHelper.Info($"兑换码消费返回:{content}");
        var respPlayerSendItem = content.ToHttpJsonResult<PlayerSendItemResponse>();
        if (respPlayerSendItem.IsSuccess)
        {
            // 更新兑换码信息
            gameRedeemCodeEntity.UsedCount++;
            // 更新兑换码使用记录
            var gameRedeemCodeUseRecord = new GameRedeemCodeUseRecordEntity
            {
                AreaId = gameAreaEntity.Id,
                PlayerId = input.RoleId,
                Code = gameRedeemCodeEntity.Code,
            };
            var isSuccess = await _recordService.InsertAsync(gameRedeemCodeUseRecord);
            if (isSuccess)
            {
                await PRepository.UpdateWithOptimisticLockAsync(gameRedeemCodeEntity);

                // 组级角色次数累计：发奖成功后递增渠道角色使用累计，与使用记录/兑换码 UsedCount 同一成功路径写入。
                await AccumulateChannelRoleUsageAsync(channelContext, gameRedeemCodeEntity, input.RoleId);
            }

            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        // 兑换失败
        return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeInvokeError, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeInvokeError));
    }

    /// <summary>
    /// 解析兑换码归属渠道/分组并预检组级角色次数。客户端不传 ChannelId，服务端从兑换码反推。
    /// <para>无 ChannelId / 渠道未配置限制时返回 Neutral；渠道不存在返回 Rejected；次数达上限返回 LimitReached。</para>
    /// </summary>
    private async Task<ChannelRoleUsageContext> ResolveChannelRoleUsageAsync(GameRedeemCodeEntity code, long roleId)
    {
        if (!code.ChannelId.HasValue || code.ChannelId.Value <= 0)
        {
            return ChannelRoleUsageContext.Neutral();
        }

        var channel = await _channelRepository.GetSingleAsync(c => c.Id == code.ChannelId.Value);
        // 渠道不存在：按配置异常安全拒绝（不向客户端泄露具体原因）
        if (channel == null || channel.ApplicationId != code.ApplicationId)
        {
            return ChannelRoleUsageContext.AsRejected();
        }

        if (channel.RoleUsageLimit <= 0)
        {
            return ChannelRoleUsageContext.Neutral();
        }

        var existing = await _channelRoleUsageRepository.GetFirstAsync(u =>
                                                                           u.ChannelId == channel.Id && u.RoleId == roleId);

        if (existing != null && existing.UsedCount >= channel.RoleUsageLimit)
        {
            return ChannelRoleUsageContext.AsLimitReached();
        }

        return ChannelRoleUsageContext.Tracked(channel, existing);
    }

    /// <summary>
    /// 发奖成功后递增组级角色使用累计。
    /// <para>事务边界：与使用记录插入、兑换码 UsedCount 递增同处发奖成功路径；累计写失败不回滚已发奖励，由日志显性化（与既有使用记录写失败同款风险）。</para>
    /// <para>并发兜底：累计表 ux_redeem_channel_role_usage 唯一约束保证 (ChannelId, RoleId) 只有一行；递增走条件更新 WHERE UsedCount &lt; limit 避免超计数。</para>
    /// </summary>
    private async Task AccumulateChannelRoleUsageAsync(ChannelRoleUsageContext context, GameRedeemCodeEntity code, long roleId)
    {
        if (!context.ShouldAccumulate)
        {
            return;
        }

        var now = TimerHelper.UnixTimeSeconds();
        if (context.Existing == null)
        {
            // 预检时该角色尚无累计行；唯一约束兜底并发插入，竞争失败方回落到条件递增。
            try
            {
                await _channelRoleUsageRepository.InsertAsync(new GameRedeemCodeChannelRoleUsageEntity
                {
                    ChannelId = context.ChannelId,
                    RoleId = roleId,
                    UsedCount = 1,
                    LastCode = code.Code,
                    LastUseTime = now,
                });
                return;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex, $"兑换码渠道角色累计插入失败，回落条件递增。code={code.Code} channelId={context.ChannelId} roleId={roleId}");
            }
        }

        // 条件递增：仅当当前累计未达上限时 +1，避免并发竞争导致超计数
        var limit = context.RoleUsageLimit;
        await _channelRoleUsageRepository.AsUpdateable()
                                         .SetColumns(u => new GameRedeemCodeChannelRoleUsageEntity
                                         {
                                             UsedCount = u.UsedCount + 1,
                                             LastCode = code.Code,
                                             LastUseTime = now,
                                         })
                                         .Where(u => u.ChannelId == context.ChannelId && u.RoleId == roleId && u.UsedCount < limit)
                                         .ExecuteCommandAsync();
    }

    private struct ChannelRoleUsageContext
    {
        public bool Rejected { get; private set; }

        public bool LimitReached { get; private set; }

        public bool ShouldAccumulate { get; private set; }

        public long ChannelId { get; private set; }

        public int RoleUsageLimit { get; private set; }

        public GameRedeemCodeChannelRoleUsageEntity? Existing { get; private set; }

        public static ChannelRoleUsageContext Neutral()
        {
            return default;
        }

        public static ChannelRoleUsageContext AsRejected()
        {
            return new ChannelRoleUsageContext { Rejected = true, };
        }

        public static ChannelRoleUsageContext AsLimitReached()
        {
            return new ChannelRoleUsageContext { LimitReached = true, };
        }

        public static ChannelRoleUsageContext Tracked(GameRedeemCodeChannelEntity channel, GameRedeemCodeChannelRoleUsageEntity? existing)
        {
            return new ChannelRoleUsageContext
            {
                ShouldAccumulate = true,
                ChannelId = channel.Id,
                RoleUsageLimit = channel.RoleUsageLimit,
                Existing = existing,
            };
        }
    }
}