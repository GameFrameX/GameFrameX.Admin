using GameFrameX.Foundation.Logger;
using GameFrameX.Core.Service.Application;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Middleware;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>目录直购和网页商城共用的订单归属校验、快照及写入。</summary>
public sealed class GamePlayerOrderCreationService : ITransientDependency
{
    private readonly ISqlSugarClient database;
    private readonly TimeProvider clock;

    public GamePlayerOrderCreationService(ISqlSugarClient database, TimeProvider clock)
    {
        this.database = database;
        this.clock = clock;
    }

    private const string PublicOrderIdPrefix = "PO";
    private const string PublicOrderIdAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int PublicOrderIdRandomLength = 22;

    /// <summary>
    /// 同一事务内写入订单，保留一次性权益占位。
    /// </summary>
    /// <remarks>
    /// The order and its qualification are persisted atomically.
    /// </remarks>
    /// <param name="intent">规范化购买意图 / Normalized purchase intent</param>
    /// <param name="caller">已认证调用方 / Authenticated caller</param>
    /// <param name="miniGame">微信小游戏支付配置提供方</param>
    /// <param name="expectedPrice">玩家确认的价格，单位为最小货币单位</param>
    /// <returns>新建或被并发赢家抢先创建的订单 / The created order, or the order a concurrent winner created first</returns>
    /// <exception cref="GamePlayerOrderException">一次性权益的在途占位冲突时抛出 / Thrown when the in-flight placeholder of a one-time entitlement conflicts</exception>
    public async Task<GamePlayerOrderEntity> CreateAsync(GamePlayerOrderIntent intent,
        GamePlayerOrderCaller caller, Payment.WechatMiniGame.IWeChatMiniGameOptionsProvider miniGame, long? expectedPrice)
    {
        if (intent.ApplicationId != caller.ApplicationId || intent.AccountId != caller.UserId ||
            intent.PlayerId != caller.PlayerId || intent.AreaId != caller.AreaId)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        ClientRequestTrace.Current?.Step("查询订单策略");
        var policy = await new GamePlayerOrderPolicyService(database).FindEffectivePolicyAsync(caller.ApplicationId, caller.AreaId);
        if (policy == null || !policy.IsContractEnabled)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.NotConfigured);
        }

        ClientRequestTrace.Current?.Step("查询商品目录与购买资格");
        var item = await new GamePlayerOrderCatalogService(database).ResolveItemAsync(policy, intent);
        ClientRequestTrace.Current?.Step("校验订单价格", $"确认金额={expectedPrice} 目录金额={item.AmountMinor}");
        if (caller.WeChatPayerDigest != null && expectedPrice != item.AmountMinor)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        string? qualificationKey = null;
        ClientRequestTrace.Current?.Step("开启建单事务");
        await database.Ado.BeginTranAsync();
        try
        {
            var (source, player) = await RequireOrderScopeAsync(caller.ApplicationId, caller.SourcePackageId, caller.PlayerId, caller.UserId, caller.AreaId);
            try
            {
                // 建单不建立登录关联。角色归属已核对，仍须拒绝已封禁账号、应用处罚和停用档案。
                ClientRequestTrace.Current?.Step("检查账号与应用档案");
                await new ApplicationPlayerProfileService(database).FindEligibleProfileAsync(caller.ApplicationId, caller.UserId);
            }
            catch (BadHttpRequestException)
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
            }

            ClientRequestTrace.Current?.Step("解析支付继承分包");
            var effective = GamePlayerOrderPaymentPackage.ResolveEffectivePackage(database, source, out var reason);
            if (effective == null)
            {
                throw new GamePlayerOrderException(PaymentErrorCode.PaymentInheritRejected, reason);
            }

            var scope = caller.WithEnvironment(player.IsSandbox == true ? GamePlayerOrderEnvironment.Sandbox : GamePlayerOrderEnvironment.Release);
            if (caller.WeChatPayerDigest != null && (player.IsEnabled != true || caller.PlayerEnvironmentSnapshot != scope.Environment))
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
            }

            ClientRequestTrace.Current?.Step("校验赛季资格");
            var seasonId = item.SeasonRequired ? policy.BattlePassSeason : null;
            var now = clock.GetUtcNow().ToUnixTimeSeconds();
            if (item.SeasonRequired && (string.IsNullOrWhiteSpace(seasonId) || seasonId.Any(char.IsControl) || seasonId.Length > 128 ||
                                        policy.SeasonStartAt is not > 0 || policy.SeasonEndAt is not > 0 ||
                                        now < policy.SeasonStartAt || now >= policy.SeasonEndAt || item.ProductId is not ("100121" or "100122")))
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
            }

            qualificationKey = item.OncePerSeason
                ? GamePlayerOrderCanonicalJson.Sha256Hex(JsonHelper.Serialize(new[]
                {
                    scope.ApplicationId.ToString(CultureInfo.InvariantCulture), scope.Environment,
                    scope.AccountId, scope.PlayerId, scope.AreaId.ToString(CultureInfo.InvariantCulture),
                    item.ExclusivityGroup, seasonId
                }, JsonSerializerOptions.Default))
                : null;
            if (item.OncePerSeason)
            {
                ClientRequestTrace.Current?.Step("检查赛季互斥订单");
                await RequireNoInFlightExclusiveAsync(scope, item, seasonId);
                ClientRequestTrace.Current?.Step("释放终态订单占位");
                await database.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.QualificationKey == null)
                    .Where(row => row.QualificationKey == qualificationKey && row.Status == GamePlayerOrderStatusEnum.Voided).ExecuteCommandAsync();
            }

            if (!item.OncePerSeason && caller.WeChatPayerDigest != null)
            {
                // 玩家直购同一商品只允许一笔在途单。复用现有唯一占位，终态后才释放。
                qualificationKey = GamePlayerOrderCanonicalJson.Sha256Hex($"wechat-player:{scope.ApplicationId}:{scope.SourcePackageId}:{scope.AccountId}:{scope.PlayerId}:{scope.AreaId}:{scope.Environment}:{intent.ProductId}");
                ClientRequestTrace.Current?.Step("释放终态订单占位");
                await database.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.QualificationKey == null)
                    .Where(row => row.QualificationKey == qualificationKey && row.Status != GamePlayerOrderStatusEnum.Unpaid &&
                                  row.Status != GamePlayerOrderStatusEnum.NotShipped && row.Status != GamePlayerOrderStatusEnum.InitiateRefund)
                    .ExecuteCommandAsync();
            }

            var expiresAt = now + Math.Max(60, policy.OrderPayableSeconds);
            if (item.SeasonRequired && policy.SeasonEndAt is long seasonEnd)
            {
                expiresAt = Math.Min(expiresAt, seasonEnd);
            }

            ClientRequestTrace.Current?.Step("复核支付配置版本");
            var payment = intent.Channel == "wechatminigame"
                ? miniGame.FindPayment(scope.ApplicationId, scope.SourcePackageId, scope.Environment)
                : null;
            if (intent.Channel == "wechatminigame" && (payment == null || payment.RequirePurchaseEnvelope ||
                                                       payment.VersionId <= 0 || payment.EffectivePackageId != effective.Id))
            {
                throw new GamePlayerOrderException(PaymentErrorCode.PaymentConfigMissing,
                    GamePlayerOrderPaymentPackage.MissingReason(database, source, intent.Channel, player.IsSandbox == true));
            }

            var publicOrderId = NewPublicOrderId(now);
            ClientRequestTrace.Current?.Step("插入订单与权益占位", $"OrderId={publicOrderId}");
            var order = await InsertOrderRowAsync(new GamePlayerOrderEntity
            {
                ApplicationId = scope.ApplicationId,
                SourcePackageId = scope.SourcePackageId,
                EffectivePackageId = payment?.EffectivePackageId ?? scope.SourcePackageId,
                ExpiresAt = expiresAt,
                PaymentConfigVersionId = payment?.VersionId,
                Status = GamePlayerOrderStatusEnum.Unpaid,
                PlayerId = scope.PlayerId,
                Amount = checked((uint)item.AmountMinor),
                Content = item.GrantSpecJson,
                AreaId = scope.AreaId,
                OrderId = publicOrderId,
                ProductId = intent.ProductId,
                PayChannel = intent.Channel,
                Channel = string.Empty,
                SubChannel = string.Empty,
                Platform = string.Empty,
                Country = string.Empty,
                IsSandbox = scope.Environment == GamePlayerOrderEnvironment.Sandbox,
                AdventureSuffix = string.Empty,
                AccountId = scope.AccountId,
                PlayerRegisterTime = player.CreatedTime,
                ChannelConfigRevision = payment?.VersionId,
                MerchantScope = payment?.MerchantScope ?? string.Empty,
                Environment = scope.Environment,
                CatalogVersion = policy.CatalogVersion,
                OfferKey = item.OfferKey,
                QualificationKey = qualificationKey,
                ChannelPayerDigest = caller.WeChatPayerDigest,
                ProductType = item.ProductType,
                SeasonId = seasonId,
                SeasonStartAt = item.SeasonRequired ? policy.SeasonStartAt : null,
                SeasonEndAt = item.SeasonRequired ? policy.SeasonEndAt : null,
                SelectionJson = intent.SelectionJson,
                ExclusivityGroup = item.ExclusivityGroup,
                Currency = item.Currency,
                IsDirectPurchase = true,
                UpdateTime = now
            });

            ClientRequestTrace.Current?.Step("提交建单事务");
            await database.Ado.CommitTranAsync();
            return order;
        }
        catch (Exception exception) when (GamePlayerOrderStorage.IsUniqueViolation(exception))
        {
            ClientRequestTrace.Current?.Write("订单唯一约束冲突");
            ClientRequestTrace.Current?.Step("回滚建单事务");
            await database.Ado.RollbackTranAsync();
            ClientRequestTrace.Current?.Step("核对并发订单占位");
            if (qualificationKey != null && await database.Queryable<GamePlayerOrderEntity>().AnyAsync(row => row.QualificationKey == qualificationKey))
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
            }

            throw;
        }
        catch (Exception exception)
        {
            ClientRequestTrace.Current?.Failure(exception);
            ClientRequestTrace.Current?.Step("回滚建单事务");
            await database.Ado.RollbackTranAsync();
            throw;
        }
    }


    /// <summary>
    /// 统一建单核心（非目录来源，如网页商城）：校验来源分包属于订单应用且启用、角色属于订单账号与区服且未删除，
    /// 补齐角色注册时间，并在同一事务内写入订单行。目录建单与本方法共用 <see cref="InsertOrderRowAsync"/>，订单行只有一个写入点，
    /// 订单按建单时确定的奖励快照落库。并发两次建单各自写入一张订单（公开单号由调用方生成且应用内唯一），不会重复插单或串归属。
    /// </summary>
    /// <param name="draft">调用方已填充业务字段的订单行（应用、分包、区服、角色、账号、金额、支付渠道、币种、商品编号 ProductId）。
    /// 商品编号是业务唯一编号（十进制字符串），由调用方按实际履约映射的商品号写入；忽略调用方的 Content。</param>
    /// <param name="goodsRewards">
    /// 商品来源的奖励（网页商城）：调用方只给商品主键与数量，游戏侧道具 Id 由本方法在事务内按订单应用解析（<see cref="GameGoodsEntity.ConfigId"/>），
    /// 写入规范奖励快照。
    /// </param>
    /// <returns>带主键的订单 / The persisted order</returns>
    /// <exception cref="GamePlayerOrderException">分包不属于订单应用或已停用（PackageIdentityRequired）；角色不属于订单账号（PaymentEnvironmentMismatch）或区服不符（ScopeMismatch）；
    /// 商品不存在、不属于订单应用或未配置游戏道具（InvalidRequest）。</exception>
    public async Task<GamePlayerOrderEntity> CreateOrderAsync(GamePlayerOrderEntity draft, IReadOnlyList<PropertyItemResponse> goodsRewards)
    {
        return await SqlSugarTransactionRunner.ExecuteMainAsync(database, async () =>
        {
            if (!long.TryParse(draft.PlayerId, out var playerId) || !long.TryParse(draft.AccountId, out var accountId))
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
            }

            var (_, player) = await RequireOrderScopeAsync(draft.ApplicationId, draft.SourcePackageId, playerId, accountId, draft.AreaId);
            draft.Content = await ResolveGoodsSnapshotAsync(draft, playerId, goodsRewards);

            draft.PlayerRegisterTime = player.CreatedTime;
            draft.UpdateTime = clock.GetUtcNow().ToUnixTimeSeconds();
            return await InsertOrderRowAsync(draft);
        }, static _ => false);
    }

    private async Task<(GameAppPackageEntity Source, GamePlayerEntity Player)> RequireOrderScopeAsync(
        long applicationId, long sourcePackageId, long playerId, long userId, long areaId)
    {
        ClientRequestTrace.Current?.Step("核对来源分包");
        var source = await database.Queryable<GameAppPackageEntity>().FirstAsync(p => p.Id == sourcePackageId && p.ApplicationId == applicationId);
        if (!GamePlayerOrderPaymentPackage.PackageMatchesScope(source))
        {
            throw new GamePlayerOrderException(PaymentErrorCode.PackageIdentityRequired);
        }

        if (source.PlatformInheritanceMode == InheritanceModeEnum.Disable)
        {
            throw new GamePlayerOrderException(PaymentErrorCode.PaymentConfigMissing, "分包已关闭支付");
        }

        GamePlayerEntity? player;
        try
        {
            ClientRequestTrace.Current?.Step("复核角色与支付环境");
            player = await database.Queryable<GamePlayerEntity>().FirstAsync(x => x.Id == playerId &&
                                                                                  x.UserId == userId && x.IsDeleted == false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            LogHelper.Warning($"角色环境读取失败 player={playerId} type={error.GetType().Name}");
            throw new GamePlayerOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
        }

        if (player == null)
        {
            throw new GamePlayerOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
        }

        if (player.AreaId != areaId)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        if (!await ApplicationResourceQuery.ContainsAreaAsync(database, applicationId, areaId))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        return (source, player);
    }

    /// <summary>
    /// 商品来源奖励的规范快照：道具 Id 由服务端按订单应用解析为游戏侧 ConfigId，不信任调用方给出的任何道具标识；
    /// 商品不存在、不属于订单应用、已删除或未配置 ConfigId 一律拒绝下单。
    /// </summary>
    private async Task<string> ResolveGoodsSnapshotAsync(GamePlayerOrderEntity draft, long playerId, IReadOnlyList<PropertyItemResponse> goodsRewards)
    {
        if (goodsRewards.Count == 0)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        var goodsIds = goodsRewards.Select(item => item.Id).Distinct().ToArray();
        var goods = await database.Queryable<GameGoodsEntity>()
            .Where(item => goodsIds.Contains(item.Id) && item.ApplicationId == draft.ApplicationId && item.IsDeleted == false)
            .ToListAsync();
        if (goods.Count != goodsIds.Length || goods.Any(item => item.ConfigId <= 0) || goodsRewards.Any(item => item.Id <= 0 || item.Count <= 0))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        var configIdOf = goods.ToDictionary(item => item.Id, item => item.ConfigId);
        return JsonHelper.Serialize(new GamePlayerOrderRewardSnapshot
        {
            PlayerId = playerId,
            ProductId = draft.ProductId ?? string.Empty,
            Amount = draft.Amount,
            IsNeedPay = true,
            RewardsItem = goodsRewards.Select(item => new PropertyItemResponse
            {
                Id = configIdOf[item.Id],
                ItemId = item.ItemId,
                Star = item.Star,
                Count = item.Count
            }).ToList()
        });
    }

    /// <summary>
    /// 订单行的唯一写入点：目录建单与统一建单核心都经此落库，返回带主键的订单。
    /// </summary>
    private Task<GamePlayerOrderEntity> InsertOrderRowAsync(GamePlayerOrderEntity order)
    {
        return database.Insertable(order).ExecuteReturnEntityAsync();
    }

    private async Task RequireNoInFlightExclusiveAsync(GamePlayerOrderScope scope, GamePlayerOrderCatalogItem item, string? seasonId)
    {
        var sameSeason = await GamePlayerOrderQueryService.ScopeQuery(database, scope)
            .Where(order => order.ExclusivityGroup == item.ExclusivityGroup && order.SeasonId == seasonId)
            .AnyAsync(order => order.Status != GamePlayerOrderStatusEnum.Voided);
        if (sameSeason)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
        }
    }

    private static string NewPublicOrderId(long now)
    {
        var builder = new System.Text.StringBuilder(PublicOrderIdPrefix.Length + 6 + PublicOrderIdRandomLength);
        builder.Append(PublicOrderIdPrefix);
        builder.Append(DateTimeOffset.FromUnixTimeSeconds(now).ToString("yyMMdd", CultureInfo.InvariantCulture));
        for (var index = 0; index < PublicOrderIdRandomLength; index++)
        {
            builder.Append(PublicOrderIdAlphabet[RandomNumberGenerator.GetInt32(PublicOrderIdAlphabet.Length)]);
        }

        return builder.ToString();
    }
}