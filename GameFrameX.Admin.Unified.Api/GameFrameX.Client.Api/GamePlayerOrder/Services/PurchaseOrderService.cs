using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Middleware;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 玩家直连订单的持久化核心：建单（写入唯一订单行）、本人作用域精确查单、服务端快照分页。
/// 本服务不访问游戏服，也不调用支付渠道；渠道载荷由控制器在订单持久化之后另行生成。
/// </summary>
/// <remarks>
/// Persistence core of player-direct purchase orders: order creation (writing the unified
/// order row in one transaction), exact queries within the caller's scope, and server-snapshot paging.
/// This service never calls the game server or any payment channel; the controller creates the channel payload after the order is persisted.
/// </remarks>
public sealed partial class PurchaseOrderService
{
    /// <summary>公开单号前缀与字符表：仅数字与大小写字母，满足渠道商户单号的字符约束。</summary>
    private const string PublicOrderIdPrefix = "PO";
    private const string PublicOrderIdAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int PublicOrderIdRandomLength = 22;

    private readonly ISqlSugarClient _database;
    private readonly PurchaseOrderContractOptions _options;
    private readonly TimeProvider _clock;
    private readonly PurchaseOrderCursorCodec _cursorCodec;

    /// <summary>
    /// 以主库连接、契约配置和时钟创建服务。
    /// </summary>
    /// <remarks>
    /// Creates the service with the main database connection, contract options and a clock.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="options">契约配置 / Contract options</param>
    /// <param name="clock">时钟，用于可支付截止与游标有效期 / Clock used for the payable deadline and cursor lifetime</param>
    public PurchaseOrderService(ISqlSugarClient database, PurchaseOrderContractOptions options, TimeProvider clock)
    {
        _database = database;
        _options = options;
        _clock = clock;
        _cursorCodec = new PurchaseOrderCursorCodec(options, clock);
    }

    /// <summary>
    /// 读取某区生效的协议策略：区服级优先，其次应用默认（区服为 0）。
    /// </summary>
    /// <remarks>
    /// Reads the effective protocol policy of an area: the area-level policy wins, then the application default (area 0).
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="areaId">区服主键 / Area primary key</param>
    /// <returns>生效策略；未发布返回 null / Effective policy, or null when none is published</returns>
    public async Task<GamePurchaseOrderPolicyEntity?> FindEffectivePolicyAsync(long applicationId, long areaId)
    {
        var areaPolicy = await _database.Queryable<GamePurchaseOrderPolicyEntity>()
            .Where(policy => policy.ApplicationId == applicationId && policy.AreaId == areaId)
            .FirstAsync();
        if (areaPolicy != null)
        {
            return areaPolicy;
        }

        return await _database.Queryable<GamePurchaseOrderPolicyEntity>()
            .Where(policy => policy.ApplicationId == applicationId && policy.AreaId == 0)
            .FirstAsync();
    }

    /// <summary>
    /// 读取已发布的目录版本行。
    /// </summary>
    /// <remarks>
    /// Reads a published catalog version row.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="catalogVersion">目录版本 / Catalog version</param>
    /// <returns>目录行；未发布返回 null / Catalog row, or null when not published</returns>
    public async Task<GameOrderCatalogEntity?> FindCatalogAsync(long applicationId, string catalogVersion)
    {
        return await _database.Queryable<GameOrderCatalogEntity>()
            .Where(catalog => catalog.ApplicationId == applicationId && catalog.CatalogVersion == catalogVersion)
            .FirstAsync();
    }

    /// <summary>
    /// 同一事务内写入订单，保留一次性权益占位。
    /// </summary>
    /// <remarks>
    /// The order and its qualification are persisted atomically.
    /// </remarks>
    /// <param name="policy">生效策略 / Effective policy</param>
    /// <param name="intent">规范化购买意图 / Normalized purchase intent</param>
    /// <param name="item">已解析的目录条目 / Resolved catalog item</param>
    /// <param name="caller">已认证调用方 / Authenticated caller</param>
    /// <returns>新建或被并发赢家抢先创建的订单 / The created order, or the order a concurrent winner created first</returns>
    /// <exception cref="PurchaseOrderException">一次性权益的在途占位冲突时抛出 / Thrown when the in-flight placeholder of a one-time entitlement conflicts</exception>
    public async Task<GameOrderEntity> CreateAsync(GamePurchaseOrderPolicyEntity policy,
        PurchaseOrderIntent intent, PurchaseOrderCatalogItem item, PurchaseOrderCaller caller, GameFrameX.Payment.WechatMiniGame.IWeChatMiniGameOptionsProvider miniGame)
    {
        string? qualificationKey = null;
        await _database.Ado.BeginTranAsync();
        try
        {
            var (source, role) = await RequireOrderScopeAsync(caller.ApplicationId, caller.SourcePackageId, caller.PlayerId, caller.UserId, caller.AreaId);
            try
            {
                // 建单不建立登录关联。角色归属已核对，仍须拒绝已封禁账号、应用处罚和停用档案。
                await new ApplicationPlayerProfileService(_database).FindEligibleProfileAsync(caller.ApplicationId, caller.UserId);
            }
            catch (BadHttpRequestException)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
            }

            var effective = PaymentOptionSettingProvider.ResolveEffectivePackage(_database, source, out var reason);
            if (effective == null) { throw new PurchaseOrderException(PaymentErrorCode.PaymentInheritRejected, reason); }
            var scope = caller.WithEnvironment(role.IsSandbox == true ? PurchaseOrderEnvironment.Sandbox : PurchaseOrderEnvironment.Release);
            if (caller.WeChatPayerDigest != null && (role.IsEnabled != true || caller.ExpectedEnvironment != scope.Environment))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
            }
            if (await U2PurchaseSafetyGate.IsTargetApplicationAsync(_database, caller.ApplicationId) &&
                U2PurchaseSafetyGate.BlocksNewPurchase(item, scope.Environment))
                { throw new PurchaseOrderException(PurchaseOrderErrorCode.PurchasePaused); }

            var seasonId = item.SeasonRequired ? policy.BattlePassSeason : null;
            var now = _clock.GetUtcNow().ToUnixTimeSeconds();
            if (item.SeasonRequired && (string.IsNullOrWhiteSpace(seasonId) || seasonId.Any(char.IsControl) || seasonId.Length > 128 ||
                policy.SeasonStartAt is not > 0 || policy.SeasonEndAt is not > 0 ||
                now < policy.SeasonStartAt || now >= policy.SeasonEndAt || item.ProductId is not ("100121" or "100122")))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
            }

            qualificationKey = item.OncePerSeason ? PurchaseOrderCanonicalJson.Sha256Hex(JsonHelper.Serialize(new[]
            {
                scope.ApplicationId.ToString(System.Globalization.CultureInfo.InvariantCulture), scope.Environment,
                scope.AccountId, scope.PlayerId, scope.AreaId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                item.ExclusivityGroup, seasonId
            }, JsonSerializerOptions.Default)) : null;
            if (item.OncePerSeason)
            {
                await RequireNoInFlightExclusiveAsync(scope, item, seasonId);
                await _database.Updateable<GameOrderEntity>().SetColumns(row => row.QualificationKey == null)
                    .Where(row => row.QualificationKey == qualificationKey && row.Status == OrderStatusEnum.Voided).ExecuteCommandAsync();
            }

            if (!item.OncePerSeason && caller.WeChatPayerDigest != null)
            {
                // 玩家直购同一商品只允许一笔在途单。复用现有唯一占位，终态后才释放。
                qualificationKey = PurchaseOrderCanonicalJson.Sha256Hex($"wechat-player:{scope.ApplicationId}:{scope.SourcePackageId}:{scope.AccountId}:{scope.PlayerId}:{scope.AreaId}:{scope.Environment}:{intent.ProductId}");
                await _database.Updateable<GameOrderEntity>().SetColumns(row => row.QualificationKey == null)
                    .Where(row => row.QualificationKey == qualificationKey && row.Status != OrderStatusEnum.Unpaid &&
                        row.Status != OrderStatusEnum.NotShipped && row.Status != OrderStatusEnum.InitiateRefund)
                    .ExecuteCommandAsync();
            }
            var expiresAt = now + Math.Max(60, policy.OrderPayableSeconds);
            if (item.SeasonRequired && policy.SeasonEndAt is long seasonEnd)
                { expiresAt = Math.Min(expiresAt, seasonEnd); }

            var payment = intent.Channel == "wechatminigame"
                ? miniGame.FindPayment(scope.ApplicationId, scope.SourcePackageId, scope.Environment) : null;
            if (intent.Channel == "wechatminigame" && (payment == null || payment.RequirePurchaseEnvelope ||
                payment.VersionId <= 0 || payment.EffectivePackageId != effective.Id))
                { throw new PurchaseOrderException(PaymentErrorCode.PaymentConfigMissing,
                    PaymentOptionSettingProvider.MissingReason(_database, source, intent.Channel, role.IsSandbox == true)); }
            var publicOrderId = NewPublicOrderId(now);
            var order = await InsertOrderRowAsync(new GameOrderEntity
            {
                ApplicationId = scope.ApplicationId,
                SourcePackageId = scope.SourcePackageId,
                EffectivePackageId = payment?.EffectivePackageId ?? scope.SourcePackageId,
                ExpiresAt = expiresAt,
                PaymentConfigVersionId = payment?.VersionId,
                Status = OrderStatusEnum.Unpaid,
                PlayerId = scope.PlayerId,
                Amount = checked((uint)item.AmountMinor),
                Content = item.GrantSpecJson,
                AreaId = scope.AreaId,
                OrderId = publicOrderId,
                Sku = 0,
                ProductId = intent.ProductId,
                PayChannel = intent.Channel,
                Channel = string.Empty,
                SubChannel = string.Empty,
                Platform = string.Empty,
                Country = string.Empty,
                IsSandbox = scope.Environment == PurchaseOrderEnvironment.Sandbox,
                AdventureSuffix = string.Empty,
                AccountId = scope.AccountId,
                RoleRegisterTime = role.CreatedTime,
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
                UpdateTime = now,
            });

            await _database.Ado.CommitTranAsync();
            return order;
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            await _database.Ado.RollbackTranAsync();
            if (qualificationKey != null && await _database.Queryable<GameOrderEntity>().AnyAsync(row => row.QualificationKey == qualificationKey))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
            }
            throw;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }


    /// <summary>
    /// 统一建单核心（非目录来源，如网页商城）：校验来源分包属于订单应用且启用、角色属于订单账号与区服且未删除，
    /// 补齐角色注册时间，并在同一事务内写入订单行。目录建单与本方法共用 <see cref="InsertOrderRowAsync"/>，订单行只有一个写入点，
    /// 奖励快照与摘要也只在该写入点产生。并发两次建单各自写入一张订单（公开单号由调用方生成且应用内唯一），不会重复插单或串归属。
    /// </summary>
    /// <param name="draft">调用方已填充业务字段的订单行（应用、分包、区服、角色、账号、金额、支付渠道、币种）。</param>
    /// <param name="goodsRewards">
    /// 商品来源的奖励（网页商城）：调用方只给商品主键与数量，游戏侧道具 Id 由本方法在事务内按订单应用解析（<see cref="GameGoodsEntity.ConfigId"/>），
    /// 写入规范奖励快照；忽略调用方的 Content。
    /// </param>
    /// <returns>带主键的订单 / The persisted order</returns>
    /// <exception cref="PurchaseOrderException">分包不属于订单应用或已停用（PackageIdentityRequired）；角色不属于订单账号（PaymentEnvironmentMismatch）或区服不符（ScopeMismatch）；
    /// 商品不存在、不属于订单应用或未配置游戏道具（InvalidRequest）。</exception>
    public async Task<GameOrderEntity> CreateOrderAsync(GameOrderEntity draft, IReadOnlyList<PropertyItemResponse> goodsRewards)
    {
        await _database.Ado.BeginTranAsync();
        try
        {
            if (!long.TryParse(draft.PlayerId, out var playerId) || !long.TryParse(draft.AccountId, out var accountId))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
            }

            var (_, role) = await RequireOrderScopeAsync(draft.ApplicationId, draft.SourcePackageId, playerId, accountId, draft.AreaId);
            draft.Content = await ResolveGoodsSnapshotAsync(draft, playerId, goodsRewards);

            draft.RoleRegisterTime = role.CreatedTime;
            draft.UpdateTime = _clock.GetUtcNow().ToUnixTimeSeconds();
            var order = await InsertOrderRowAsync(draft);
            await _database.Ado.CommitTranAsync();
            return order;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }

    private async Task<(GameAppPackageEntity Source, GameRoleEntity Role)> RequireOrderScopeAsync(
        long applicationId, long sourcePackageId, long playerId, long userId, long areaId)
    {
        var source = await _database.Queryable<GameAppPackageEntity>().FirstAsync(p => p.Id == sourcePackageId && p.ApplicationId == applicationId);
        if (!PaymentOptionSettingProvider.PackageMatchesScope(source)) { throw new PurchaseOrderException(PaymentErrorCode.PackageIdentityRequired); }
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Disable)
            { throw new PurchaseOrderException(PaymentErrorCode.PaymentConfigMissing, "分包已关闭支付"); }
        GameRoleEntity? role;
        try
        {
            role = await _database.Queryable<GameRoleEntity>().FirstAsync(x => x.Id == playerId &&
                x.UserId == userId && x.IsDeleted == false);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            LogHelper.Warning($"角色环境读取失败 role={playerId} type={error.GetType().Name}");
            throw new PurchaseOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
        }
        if (role == null) { throw new PurchaseOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定"); }
        if (role.AreaId != areaId) { throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch); }
        if (!await _database.Queryable<GameAreaEntity>().AnyAsync(area => area.Id == areaId && area.ApplicationId == applicationId && area.IsDeleted == false))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
        }
        return (source, role);
    }

    /// <summary>
    /// 商品来源奖励的规范快照：道具 Id 由服务端按订单应用解析为游戏侧 ConfigId，不信任调用方给出的任何道具标识；
    /// 商品不存在、不属于订单应用、已删除或未配置 ConfigId 一律拒绝下单。
    /// </summary>
    private async Task<string> ResolveGoodsSnapshotAsync(GameOrderEntity draft, long playerId, IReadOnlyList<PropertyItemResponse> goodsRewards)
    {
        if (goodsRewards.Count == 0)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var goodsIds = goodsRewards.Select(item => item.Id).Distinct().ToArray();
        var goods = await _database.Queryable<GameGoodsEntity>()
            .Where(item => goodsIds.Contains(item.Id) && item.ApplicationId == draft.ApplicationId && item.IsDeleted == false)
            .ToListAsync();
        if (goods.Count != goodsIds.Length || goods.Any(item => item.ConfigId <= 0) || goodsRewards.Any(item => item.Id <= 0 || item.Count <= 0))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var configIdOf = goods.ToDictionary(item => item.Id, item => item.ConfigId);
        return JsonHelper.Serialize(new PlayerCreateOrderResponse
        {
            RoleId = playerId,
            Sku = draft.Sku,
            Amount = draft.Amount,
            IsNeedPay = true,
            RewardsItem = goodsRewards.Select(item => new PropertyItemResponse
            {
                Id = configIdOf[item.Id],
                ItemId = item.ItemId,
                Star = item.Star,
                Count = item.Count,
            }).ToList(),
        });
    }

    /// <summary>
    /// 订单行的唯一写入点：目录建单与统一建单核心都经此落库，返回带主键的订单。
    /// 奖励快照的来源证明只在这里产生：摘要一律由本方法对将要写入的 Content 计算规范摘要，调用方给的摘要作废。
    /// </summary>
    private async Task<GameOrderEntity> InsertOrderRowAsync(GameOrderEntity order)
    {
        order.GrantDigest = string.IsNullOrWhiteSpace(order.Content) ? string.Empty : FulfillmentItems.CanonicalDigest(order.Content);
        return await _database.Insertable(order).ExecuteReturnEntityAsync();
    }

    /// <summary>
    /// 按公开单号查找本人当前作用域内的订单；作用域任何一项不符都视为不可见。
    /// </summary>
    /// <remarks>
    /// Finds an order by public identifier within the caller's current scope; any scope mismatch counts as invisible.
    /// </remarks>
    /// <param name="scope">订单作用域 / Order scope</param>
    /// <param name="publicOrderId">公开单号 / Public order identifier</param>
    /// <returns>可见订单；不存在或不可见返回 null / Visible order, or null when absent or invisible</returns>
    public async Task<GameOrderEntity?> FindVisibleAsync(PurchaseOrderScope scope, string publicOrderId)
    {
        if (string.IsNullOrEmpty(publicOrderId) || publicOrderId.Length > 64)
        {
            return null;
        }

        return await ScopeQuery(scope)
            .Where(order => order.OrderId == publicOrderId)
            .FirstAsync();
    }

    /// <summary>
    /// 按键集分页恢复在途订单。游标携带上一页末条订单的创建时间与主键并签名，后续页只取排在其后的订单；
    /// 翻页期间新增的订单出现在前页，离开在途的订单不再占位，服务端不保存任何快照。
    /// </summary>
    /// <remarks>
    /// Pages in-flight orders by keyset. The signed cursor carries the creation time and primary key of the last order of the previous page;
    /// later pages only return orders sorted after it. Orders created during paging appear on earlier pages and orders that leave
    /// the in-flight set no longer hold a slot; the server keeps no snapshot.
    /// </remarks>
    /// <param name="scope">订单作用域 / Order scope</param>
    /// <param name="cursor">上一页游标；首页为空 / Cursor from the previous page, or null for the first page</param>
    /// <param name="limit">页长 / Page size</param>
    /// <returns>一页在途订单 / One page of in-flight orders</returns>
    /// <exception cref="PurchaseOrderException">游标无效或过期时抛出 / Thrown when the cursor is invalid or expired</exception>
    public async Task<PurchaseOrderPage> ListPendingAsync(PurchaseOrderScope scope, string? cursor, int limit)
    {
        long? createdBefore = null;
        long? idAfter = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!_cursorCodec.TryDecode(cursor, out var cursorCreatedTime, out var cursorOrderId))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }

            createdBefore = cursorCreatedTime;
            idAfter = cursorOrderId;
        }

        // 在途订单：待支付、已付待发、退款处理中；已作废、已发货、已退款为终态，不再返回。
        var query = ScopeQuery(scope)
            .Where(order => order.Status == OrderStatusEnum.Unpaid || order.Status == OrderStatusEnum.NotShipped
                            || order.Status == OrderStatusEnum.InitiateRefund);
        if (createdBefore is long since && idAfter is long after)
        {
            query = query.Where(order => order.CreatedTime < since || (order.CreatedTime == since && order.Id < after));
        }

        // 多取一条判断是否还有下一页；排序键与游标一致，保证翻页不重不漏。
        var rows = await query.OrderBy(order => order.CreatedTime, OrderByType.Desc).OrderBy(order => order.Id, OrderByType.Desc)
            .Take(limit + 1).ToListAsync();
        var hasMore = rows.Count > limit;
        if (hasMore)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var last = rows.Count == 0 ? null : rows[^1];
        return new PurchaseOrderPage
        {
            AsOf = _clock.GetUtcNow().ToUnixTimeSeconds(),
            Orders = rows,
            NextCursor = hasMore && last != null ? _cursorCodec.Encode(last.CreatedTime, last.Id) : null,
        };
    }

    private async Task RequireNoInFlightExclusiveAsync(PurchaseOrderScope scope, PurchaseOrderCatalogItem item, string? seasonId)
    {
        var sameSeason = await ScopeQuery(scope)
            .Where(order => order.ExclusivityGroup == item.ExclusivityGroup && order.SeasonId == seasonId)
            .AnyAsync(order => order.Status != OrderStatusEnum.Voided);
        if (sameSeason)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.OfferUnavailable);
        }
    }

    private ISugarQueryable<GameOrderEntity> ScopeQuery(PurchaseOrderScope scope)
    {
        var query = _database.Queryable<GameOrderEntity>()
            .Where(order => order.IsDirectPurchase && order.ApplicationId == scope.ApplicationId
                            && order.SourcePackageId == scope.SourcePackageId
                            && order.AccountId == scope.AccountId
                            && order.PlayerId == scope.PlayerId
                            && order.AreaId == scope.AreaId);
        return scope.WeChatPayerDigest == null ? query : query.Where(order => order.PayChannel == "wechatminigame" &&
            order.Environment == scope.Environment && order.ChannelPayerDigest == scope.WeChatPayerDigest);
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

    internal static bool IsUniqueViolation(Exception exception)
    {
        var root = exception.GetBaseException();
        return root is Npgsql.PostgresException { SqlState: "23505" }
               || root is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 };
    }
}
