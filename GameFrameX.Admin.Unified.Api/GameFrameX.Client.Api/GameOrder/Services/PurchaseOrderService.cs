using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Entity.Enum;
using GameFrameX.Core.Middleware;
using SqlSugar;

namespace GameFrameX.Client.Api.GameOrder.Services;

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
    /// <param name="clock">时钟，用于可支付截止与快照有效期 / Clock used for the payable deadline and snapshot lifetime</param>
    public PurchaseOrderService(ISqlSugarClient database, PurchaseOrderContractOptions options, TimeProvider clock)
    {
        _database = database;
        _options = options;
        _clock = clock;
        _cursorCodec = new PurchaseOrderCursorCodec(options);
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
            var source = await _database.Queryable<GameAppPackageEntity>().FirstAsync(p => p.Id == caller.SourcePackageId && p.ApplicationId == caller.ApplicationId);
            if (!PaymentOptionSettingProvider.PackageMatchesScope(source)) { throw new PurchaseOrderException(PaymentErrorCode.PackageIdentityRequired); }
            if (source.PlatformInheritanceMode == InheritanceModeEnum.Disable)
                { throw new PurchaseOrderException(PaymentErrorCode.PaymentConfigMissing, "分包已关闭支付"); }
            GameRoleEntity? role;
            try
            {
                role = await _database.Queryable<GameRoleEntity>().FirstAsync(x => x.Id == caller.PlayerId &&
                    x.UserId == caller.UserId && x.IsDeleted == false);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogHelper.Warning($"角色环境读取失败 role={caller.PlayerId} type={error.GetType().Name}");
                throw new PurchaseOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
            }
            if (role == null) { throw new PurchaseOrderException(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定"); }
            if (role.AreaId != caller.AreaId) { throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch); }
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
            var order = await _database.Insertable(new GameOrderEntity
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
                GrantDigest = item.GrantDigest,
                Currency = item.Currency,
                IsDirectPurchase = true,
                UpdateTime = now,
            }).ExecuteReturnEntityAsync();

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
    /// 分页恢复在途订单。首页建立服务端快照并持久化成员清单；后续页按游标切片，过期快照在访问时清理。
    /// </summary>
    /// <remarks>
    /// Pages in-flight orders for recovery. The first page builds and persists a server snapshot of the members;
    /// later pages slice it by cursor, and expired snapshots are removed on access.
    /// </remarks>
    /// <param name="scope">订单作用域 / Order scope</param>
    /// <param name="cursor">上一页游标；首页为空 / Cursor from the previous page, or null for the first page</param>
    /// <param name="limit">页长 / Page size</param>
    /// <returns>一页在途订单 / One page of in-flight orders</returns>
    /// <exception cref="PurchaseOrderException">游标无效、过期或越界时抛出 / Thrown when the cursor is invalid, expired or out of range</exception>
    public async Task<PurchaseOrderPage> ListPendingAsync(PurchaseOrderScope scope, string? cursor, int limit)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        long snapshotId;
        int offset;
        long asOf;
        List<long> memberIds;
        if (string.IsNullOrEmpty(cursor))
        {
            var expired = await _database.Queryable<GamePurchaseOrderPageSnapshotEntity>().Where(row => row.ExpiresAt < now)
                .OrderBy(row => row.ExpiresAt).Select(row => row.Id).Take(64).ToListAsync();
            if (expired.Count > 0)
            {
                await _database.Deleteable<GamePurchaseOrderPageSnapshotEntity>().Where(row => expired.Contains(row.Id) && row.ExpiresAt < now).ExecuteCommandAsync();
            }
            // 在途订单：待支付、已付待发、退款处理中；已作废、已发货、已退款为终态，不再返回。
            memberIds = await ScopeQuery(scope)
                .Where(order => order.Status == OrderStatusEnum.Unpaid || order.Status == OrderStatusEnum.NotShipped ||
                                order.Status == OrderStatusEnum.InitiateRefund)
                .OrderBy(order => order.CreatedTime, OrderByType.Desc)
                .OrderBy(order => order.Id, OrderByType.Desc)
                .Select(order => order.Id)
                .ToListAsync();
            if (memberIds.Count == 0)
            {
                return new PurchaseOrderPage { AsOf = now, Orders = Array.Empty<GameOrderEntity>(), NextCursor = null };
            }

            asOf = now;
            offset = 0;
            snapshotId = 0;
            if (memberIds.Count > limit)
            {
                var snapshot = await _database.Insertable(new GamePurchaseOrderPageSnapshotEntity
                {
                    ApplicationId = scope.ApplicationId,
                    SourcePackageId = scope.SourcePackageId,
                    AccountId = scope.AccountId,
                    PlayerId = scope.PlayerId,
                    AreaId = scope.AreaId,
                    AsOf = asOf,
                    MemberOrderIds = JsonHelper.Serialize(memberIds, JsonSerializerOptions.Default),
                    ExpiresAt = now + Math.Max(1, _options.CursorLifetimeMinutes) * 60L,
                }).ExecuteReturnEntityAsync();
                snapshotId = snapshot.Id;
            }
        }
        else
        {
            if (!_cursorCodec.TryDecode(cursor, out snapshotId, out offset))
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }

            var snapshot = await _database.Queryable<GamePurchaseOrderPageSnapshotEntity>().Where(row => row.Id == snapshotId).FirstAsync();
            if (snapshot == null)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }

            // 游标绑定快照与作用域：换账号、角色、区、应用或环境后旧游标一律失效，且不透露其来源。
            if (snapshot.ExpiresAt < now)
            {
                await _database.Deleteable<GamePurchaseOrderPageSnapshotEntity>().Where(row => row.Id == snapshot.Id).ExecuteCommandAsync();
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }

            if (snapshot.ApplicationId != scope.ApplicationId || snapshot.SourcePackageId != scope.SourcePackageId
                || snapshot.AccountId != scope.AccountId || snapshot.PlayerId != scope.PlayerId || snapshot.AreaId != scope.AreaId)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }

            asOf = snapshot.AsOf;
            memberIds = JsonSerializer.Deserialize<List<long>>(snapshot.MemberOrderIds) ?? new List<long>();
            if (offset >= memberIds.Count)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidCursor);
            }
        }

        var pageIds = memberIds.Skip(offset).Take(limit).ToList();
        var orders = await ScopeQuery(scope).Where(order => pageIds.Contains(order.Id)).ToListAsync();
        var byId = orders.ToDictionary(order => order.Id);
        var page = pageIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        var nextOffset = offset + pageIds.Count;
        return new PurchaseOrderPage
        {
            AsOf = asOf,
            Orders = page,
            NextCursor = nextOffset < memberIds.Count ? _cursorCodec.Encode(snapshotId, nextOffset) : null,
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
