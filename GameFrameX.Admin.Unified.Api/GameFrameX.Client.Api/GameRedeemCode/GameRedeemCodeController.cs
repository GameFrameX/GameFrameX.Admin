using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GamePlayer.Services;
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
    private readonly SqlSugarRepository<GameRedeemCodeChannelPlayerUsageEntity> _channelPlayerUsageRepository;
    private readonly HttpClient _httpClientFactory;
    private readonly SqlSugarRepository<GameAreaEntity> _areaRepository;

    /// <summary>
    /// </summary>
    /// <param name="service"></param>
    /// <param name="recordService"></param>
    /// <param name="channelRepository"></param>
    /// <param name="channelPlayerUsageRepository"></param>
    /// <param name="areaService"></param>
    /// <param name="httpClientFactory"></param>
    public GameRedeemCodeController(
        SqlSugarRepository<GameRedeemCodeEntity> service,
        SqlSugarRepository<GameRedeemCodeUseRecordEntity> recordService,
        SqlSugarRepository<GameRedeemCodeChannelEntity> channelRepository,
        SqlSugarRepository<GameRedeemCodeChannelPlayerUsageEntity> channelPlayerUsageRepository,
        SqlSugarRepository<GameAreaEntity> areaService,
        HttpClient httpClientFactory) : base(service)
    {
        _recordService = recordService;
        _channelRepository = channelRepository;
        _channelPlayerUsageRepository = channelPlayerUsageRepository;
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
        var player = await database.Queryable<GamePlayerEntity>().FirstAsync(x => x.Id == input.PlayerId && x.AreaId == input.AreaId && x.IsDeleted == false);
        if (player == null)
            { return HttpJsonResultData<BaseOperationAckResponse>.Error((int)GamePlayerErrorCode.PlayerNotFound, ErrorLocalizer.Localize(GamePlayerErrorCode.PlayerNotFound)); }
        await PlayerBusinessScope.RequireAsync(this, player.UserId, input.AreaId);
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
        var hasExits = await _recordService.AsQueryable().AnyAsync(entity => entity.Code == gameRedeemCodeEntity.Code && entity.PlayerId == input.PlayerId);

        if (hasExits)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeUsed, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeUsed));
        }

        // 组级角色次数预检：兑换码归属渠道/分组时，按 (ChannelId, PlayerId) 维度校验每角色可用次数。
        // 客户端请求体不传 ChannelId，服务端从兑换码反推，禁止已删除渠道兑换。
        var channelContext = await ResolveChannelPlayerUsageAsync(gameRedeemCodeEntity, input.PlayerId);
        if (channelContext.Rejected)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeNotFound, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeNotFound));
        }

        if (channelContext.LimitReached)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error((int)RedeemCodeErrorCode.RedeemCodeChannelPlayerLimit, ErrorLocalizer.Localize(RedeemCodeErrorCode.RedeemCodeChannelPlayerLimit));
        }

        var propItems = JsonHelper.Deserialize<List<PropertyItemResponse>>(gameRedeemCodeEntity.Contents);
        foreach (var propertyItem in propItems)
        {
            propertyItem.Id = propertyItem.ItemId;
        }

        var reqGamePlayerOrderSendItemRequest = new GamePlayerOrderSendItemRequest
        {
            PlayerId = input.PlayerId,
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
                PlayerId = input.PlayerId,
                Code = gameRedeemCodeEntity.Code,
            };
            var isSuccess = await _recordService.InsertAsync(gameRedeemCodeUseRecord);
            if (isSuccess)
            {
                await PRepository.UpdateWithOptimisticLockAsync(gameRedeemCodeEntity);

                // 组级角色次数累计：发奖成功后递增渠道角色使用累计，与使用记录/兑换码 UsedCount 同一成功路径写入。
                await AccumulateChannelPlayerUsageAsync(channelContext, gameRedeemCodeEntity, input.PlayerId);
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
    private async Task<ChannelPlayerUsageContext> ResolveChannelPlayerUsageAsync(GameRedeemCodeEntity code, long playerId)
    {
        if (!code.ChannelId.HasValue || code.ChannelId.Value <= 0)
        {
            return ChannelPlayerUsageContext.Neutral();
        }

        var channel = await _channelRepository.GetSingleAsync(c => c.Id == code.ChannelId.Value);
        // 渠道不存在：按配置异常安全拒绝（不向客户端泄露具体原因）
        if (channel == null || channel.ApplicationId != code.ApplicationId)
        {
            return ChannelPlayerUsageContext.AsRejected();
        }

        if (channel.PlayerUsageLimit <= 0)
        {
            return ChannelPlayerUsageContext.Neutral();
        }

        var existing = await _channelPlayerUsageRepository.GetFirstAsync(u =>
                                                                           u.ChannelId == channel.Id && u.PlayerId == playerId);

        if (existing != null && existing.UsedCount >= channel.PlayerUsageLimit)
        {
            return ChannelPlayerUsageContext.AsLimitReached();
        }

        return ChannelPlayerUsageContext.Tracked(channel, existing);
    }

    /// <summary>
    /// 发奖成功后递增组级角色使用累计。
    /// <para>事务边界：与使用记录插入、兑换码 UsedCount 递增同处发奖成功路径；累计写失败不回滚已发奖励，由日志显性化（与既有使用记录写失败同款风险）。</para>
    /// <para>并发兜底：累计表 ux_redeem_channel_player_usage 唯一约束保证 (ChannelId, PlayerId) 只有一行；递增走条件更新 WHERE UsedCount &lt; limit 避免超计数。</para>
    /// </summary>
    private async Task AccumulateChannelPlayerUsageAsync(ChannelPlayerUsageContext context, GameRedeemCodeEntity code, long playerId)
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
                await _channelPlayerUsageRepository.InsertAsync(new GameRedeemCodeChannelPlayerUsageEntity
                {
                    ChannelId = context.ChannelId,
                    PlayerId = playerId,
                    UsedCount = 1,
                    LastCode = code.Code,
                    LastUseTime = now,
                });
                return;
            }
            catch (Exception ex)
            {
                LogHelper.Error(ex, $"兑换码渠道角色累计插入失败，回落条件递增。code={code.Code} channelId={context.ChannelId} playerId={playerId}");
            }
        }

        // 条件递增：仅当当前累计未达上限时 +1，避免并发竞争导致超计数
        var limit = context.PlayerUsageLimit;
        await _channelPlayerUsageRepository.AsUpdateable()
                                         .SetColumns(u => new GameRedeemCodeChannelPlayerUsageEntity
                                         {
                                             UsedCount = u.UsedCount + 1,
                                             LastCode = code.Code,
                                             LastUseTime = now,
                                         })
                                         .Where(u => u.ChannelId == context.ChannelId && u.PlayerId == playerId && u.UsedCount < limit)
                                         .ExecuteCommandAsync();
    }

    private struct ChannelPlayerUsageContext
    {
        public bool Rejected { get; private set; }

        public bool LimitReached { get; private set; }

        public bool ShouldAccumulate { get; private set; }

        public long ChannelId { get; private set; }

        public int PlayerUsageLimit { get; private set; }

        public GameRedeemCodeChannelPlayerUsageEntity? Existing { get; private set; }

        public static ChannelPlayerUsageContext Neutral()
        {
            return default;
        }

        public static ChannelPlayerUsageContext AsRejected()
        {
            return new ChannelPlayerUsageContext { Rejected = true, };
        }

        public static ChannelPlayerUsageContext AsLimitReached()
        {
            return new ChannelPlayerUsageContext { LimitReached = true, };
        }

        public static ChannelPlayerUsageContext Tracked(GameRedeemCodeChannelEntity channel, GameRedeemCodeChannelPlayerUsageEntity? existing)
        {
            return new ChannelPlayerUsageContext
            {
                ShouldAccumulate = true,
                ChannelId = channel.Id,
                PlayerUsageLimit = channel.PlayerUsageLimit,
                Existing = existing,
            };
        }
    }
}