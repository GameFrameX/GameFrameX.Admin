using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using System.Globalization;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business;
using GameFrameX.Client.Api.GameUserPay.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Client.Api.GameUserPay;

/// <summary>
/// 游戏玩家支付控制器（支付域：Create/Verify/Query/Report 四 op 自建）
/// <para>路由：POST /api/GameUserPay/{Action}（继承 BaseController 基类路由）。</para>
/// <para>由签名中间件验证请求，订单写入主库。</para>
/// <para>先验证玩家本人及应用档案；旧协议缺角色时仅接受当前应用中唯一角色，查单和回放均校验订单的真实区服关联。</para>
/// </summary>
public class GameUserPayController : BaseController
{
    /// <summary>旧入口在直连订单契约启用后的统一拒绝文案。</summary>
    private const string LegacyEntryClosedMessage = "该应用已启用直连订单契约，旧下单、验真与上报入口已关闭";

    private readonly Repository<GameOrderEntity> _payOrderRepository;
    private readonly IClientApiOptionsProvider _optionsProvider;
    private readonly IPayReceiptVerifier _payReceiptVerifier;

    /// <summary>
    ///
    /// </summary>
    /// <param name="payOrderRepository">支付订单仓储</param>
    /// <param name="optionsProvider">客户端运行配置</param>
    /// <param name="payReceiptVerifier">支付收据验真器</param>
    public GameUserPayController(Repository<GameOrderEntity> payOrderRepository,
        IClientApiOptionsProvider optionsProvider,
        IPayReceiptVerifier payReceiptVerifier)
    {
        _payOrderRepository = payOrderRepository;
        _optionsProvider = optionsProvider;
        _payReceiptVerifier = payReceiptVerifier;
    }

    /// <summary>
    /// 支付下单（生成对外单号落库，Status=Unpaid）。
    /// <para>角色决定支付环境，沙盒订单也须验付。</para>
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserPayCreateResponse>> Create([FromBody] GameUserPayCreateRequest request)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return GameApiResult.Error<GameUserPayCreateResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = scope.Value;
        if (await PurchaseOrderLegacyGuard.BlocksLegacyAsync(_payOrderRepository.AsSugarClient(), applicationId))
        {
            return GameApiResult.Error<GameUserPayCreateResponse>(PaymentErrorCode.PayChannelNotSupported, LegacyEntryClosedMessage);
        }

        var database = _payOrderRepository.AsSugarClient();
        await database.Ado.BeginTranAsync();
        var committed = false;
        try
        {
            var role = await RequireUniqueRoleAsync(applicationId, request.UserId);
            if (role == null) { return GameApiResult.Error<GameUserPayCreateResponse>(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定"); }
            var enableSandbox = role.IsSandbox == true;
            if (enableSandbox && await U2PurchaseSafetyGate.IsTargetApplicationAsync(database, applicationId) && U2PurchaseSafetyGate.IsAffectedProduct(request.Sku))
            {
                return GameApiResult.Error<GameUserPayCreateResponse>(PaymentErrorCode.PayChannelNotSupported,
                    "该商品暂缓新购；已付订单、余额和已购权益仍保留，可在订单恢复后查询");
            }
            var version = ResolveVersion(applicationId, request.PackageId, request.PayChannel, enableSandbox, out var failure);
            if (version == null) { return GameApiResult.Error<GameUserPayCreateResponse>(failure, "未找到可用的分包支付版本"); }
            var id = SnowFlakeIdHelper.Instance.NextId();
            var entity = new GameOrderEntity
            {
                ApplicationId = applicationId,
                SourcePackageId = request.PackageId,
                EffectivePackageId = version.PackageId,
                PaymentConfigVersionId = version.Id,
                ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + new GamePurchaseOrderPolicyEntity().OrderPayableSeconds,
                AccountId = request.UserId.ToString(CultureInfo.InvariantCulture),
                PlayerId = role.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = role.AreaId,
                Sku = 0,
                ProductId = request.Sku,
                PayChannel = request.PayChannel.ToString(CultureInfo.InvariantCulture),
                Platform = request.Platform.ToString(CultureInfo.InvariantCulture),
                Channel = request.Channel?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                SubChannel = string.Empty,
                Country = request.Country!,
                Amount = ToOrderAmount(request.Amount),
                Content = string.Empty,
                AdventureSuffix = string.Empty,
                IsSandbox = enableSandbox,
                Status = OrderStatusEnum.Unpaid,
                Id = id,
                OrderId = id.ToString(CultureInfo.InvariantCulture),
            };
            await _payOrderRepository.InsertAsync(entity);
            await database.Ado.CommitTranAsync();
            committed = true;
            return HttpJsonResultData<GameUserPayCreateResponse>.Success(new GameUserPayCreateResponse
            {
                OrderId = entity.OrderId,
                IsNeedPay = true,
                Amount = request.Amount,
                Sku = request.Sku,
            });
        }
        finally
        {
            if (!committed) { await database.Ado.RollbackTranAsync(); }
        }
    }

    /// <summary>
    /// 支付验真（按 OrderId+UserId 查单；已 Shipped 幂等直接回 Rcode=0 防重放；订单不存在 Rcode=60）。
    /// <para>验真经 <see cref="IPayReceiptVerifier"/>：成功 → Status=Shipped + 回填 ProviderTransactionId；
    /// pending/可疑 → Rcode=7 不记账；渠道不支持/配置未加载 → 信封错误码拒绝，绝不静默放行。</para>
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserPayVerifyResponse>> Verify([FromBody] GameUserPayVerifyRequest request)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return GameApiResult.Error<GameUserPayVerifyResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = scope.Value;
        var accountId = request.UserId.ToString(CultureInfo.InvariantCulture);
        var order = await _payOrderRepository.GetFirstAsync(x => x.PaymentState == null && x.ApplicationId == applicationId && x.SourcePackageId == request.PackageId && x.OrderId == request.OrderId && x.AccountId == accountId);
        var database = _payOrderRepository.AsSugarClient();
        if (await PurchaseOrderLegacyGuard.BlocksLegacyAsync(database, applicationId))
            { return GameApiResult.Error<GameUserPayVerifyResponse>(PaymentErrorCode.PayChannelNotSupported, LegacyEntryClosedMessage); }

        if (!await CommerceOwnership.OrderFactsMatchAsync(_payOrderRepository.AsSugarClient(), order))
        {
            return HttpJsonResultData<GameUserPayVerifyResponse>.Success(new GameUserPayVerifyResponse
            {
                Rcode = 60,
                OrderId = request.OrderId,
                ProductId = request.ProductId ?? string.Empty,
            });
        }

        // 幂等重放：已到账订单直接回 0，不再跑验真（防重放刷发货）
        if (order.Status >= OrderStatusEnum.Shipped)
        {
            return HttpJsonResultData<GameUserPayVerifyResponse>.Success(new GameUserPayVerifyResponse
            {
                Rcode = 0,
                OrderId = order.OrderId,
                ProductId = GetProductId(order),
            });
        }

        //  跨订单幂等防重：同一 Apple 渠道交易号（TransactionId）已绑定其他订单并回填 ProviderTransactionId 时拒绝，
        // 防止同一笔渠道交易经 verifyReceipt / Server API 任一路径重复验真发货
        if (request.PayChannel == 100 && !string.IsNullOrEmpty(request.TransactionId))
        {
            var conflict = await _payOrderRepository.GetFirstAsync(x => x.ProviderTransactionId == request.TransactionId && x.Id != order.Id);
            if (conflict != null)
            {
                // 全局交易冲突仍拒绝，但不能向当前应用披露另一订单的标识。
                return GameApiResult.Error<GameUserPayVerifyResponse>(PaymentErrorCode.PayChannelNotSupported, "Apple 交易已绑定其他订单，拒绝重复发货");
            }
        }

        var verify = await _payReceiptVerifier.VerifyAsync(order, request);
        if (verify.State != GamePayVerifyState.Succeeded)
        {
            LogHelper.Warning($"支付未通过验真 application={applicationId} package={order.SourcePackageId} orderKey={order.Id} sandbox={order.IsSandbox} state={verify.State}");
        }
        if (verify.State == GamePayVerifyState.Rejected)
        {
            return GameApiResult.Error<GameUserPayVerifyResponse>(verify.ErrorCode, verify.Message);
        }

        if (verify.State == GamePayVerifyState.Succeeded)
        {
            order.Status = OrderStatusEnum.Shipped;
            order.ProviderTransactionId = verify.ProviderTransactionId;
            order.ReceiptJson = verify.ReceiptJson;
            await _payOrderRepository.UpdateAsync(order);
            return HttpJsonResultData<GameUserPayVerifyResponse>.Success(new GameUserPayVerifyResponse
            {
                Rcode = 0,
                OrderId = order.OrderId,
                ProductId = verify.ProductId.Length > 0 ? verify.ProductId : GetProductId(order),
            });
        }

        return HttpJsonResultData<GameUserPayVerifyResponse>.Success(new GameUserPayVerifyResponse
        {
            Rcode = 7,
            OrderId = order.OrderId,
            ProductId = request.ProductId ?? GetProductId(order),
        });
    }

    /// <summary>
    /// 支付订单查询（只读；OrderId 形态查单条 / ProductId 形态查该 UserId+商品最新一条；查无 data 全空 + code 0）
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<GameUserPayQueryResponse>> Query([FromBody] GameUserPayQueryRequest request)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return GameApiResult.Error<GameUserPayQueryResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = scope.Value;
        GameOrderEntity? order = null;
        var accountId = request.UserId.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrEmpty(request.OrderId))
        {
            order = await _payOrderRepository.GetFirstAsync(x => x.ApplicationId == applicationId && x.SourcePackageId == request.PackageId && x.OrderId == request.OrderId && x.AccountId == accountId);
        }
        else { if (!string.IsNullOrEmpty(request.ProductId))
        {
            order = await _payOrderRepository.AsQueryable()
                .Where(x => x.ApplicationId == applicationId && x.SourcePackageId == request.PackageId && x.AccountId == accountId && x.ProductId == request.ProductId)
                .OrderByDescending(x => x.Id).FirstAsync();
        } }

        if (!await CommerceOwnership.OrderFactsMatchAsync(_payOrderRepository.AsSugarClient(), order))
        {
            return HttpJsonResultData<GameUserPayQueryResponse>.Success(new GameUserPayQueryResponse());
        }

        return HttpJsonResultData<GameUserPayQueryResponse>.Success(new GameUserPayQueryResponse
        {
            OrderId = order.OrderId,
            ProductId = GetProductId(order),
            Status = (int)order.Status,
            Paid = order.PaymentState == null
                ? order.Status >= OrderStatusEnum.NotShipped && order.Status != OrderStatusEnum.Voided
                : PurchaseOrderPaymentState.IsPaid(order.PaymentState),
            Amount = order.Amount,
        });
    }

    /// <summary>
    /// 支付流水上报只回写对账字段。首次上报可建立未支付订单；已有订单核对应用、玩家、角色归属与渠道。
    /// 上报渠道必须与订单一致。响应 data 为 null。
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpPost]
    public async Task<HttpJsonResultData<object>> Report([FromBody] GameUserPayReportRequest request)
    {
        var scope = await RequireScopeAsync(request.UserId, request.PackageId);
        if (scope == null)
        {
            return GameApiResult.Error<object>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = scope.Value;
        return await ReportForApplicationAsync(request, applicationId);
    }

    /// <summary>按已认证应用、玩家和支付渠道认领稳定上报键。渠道回调更改订单号后仍可重放，只回写对账字段。</summary>
    internal async Task<HttpJsonResultData<object>> ReportForApplicationAsync(GameUserPayReportRequest request, long applicationId)
    {
        if (string.IsNullOrWhiteSpace(request.OrderId) || request.PayChannel <= 0) { return HttpJsonResultData<object>.ValidationError(); }
        var db = _payOrderRepository.AsSugarClient();
        if (await PurchaseOrderLegacyGuard.BlocksLegacyAsync(db, applicationId))
        {
            return GameApiResult.Error<object>(PaymentErrorCode.PayChannelNotSupported, LegacyEntryClosedMessage);
        }
        await db.Ado.BeginTranAsync();
        try
        {
            // 键锁跨应用串行首次上报，避免同一流水被两个应用同时认领；数据库唯一索引保护最终写入。
            if (db.CurrentConnectionConfig.DbType == SqlSugar.DbType.PostgreSQL)
                { await db.Ado.ExecuteCommandAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 413))", new SqlSugar.SugarParameter("@key", request.OrderId)); }
            var result = await RecordReportAsync(request, applicationId);
            await db.Ado.CommitTranAsync();
            return result;
        }
        catch (Exception exception) when (exception.GetBaseException() is Npgsql.PostgresException { SqlState: "23505" })
        {
            await db.Ado.RollbackTranAsync();
            var winner = await FindReportedOrderAsync(request, applicationId);
            if (winner == null) { throw; }
            return await UpdateReportAsync(winner, applicationId, request);
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>优先读取本应用、渠道认领的上报键。首次上报时检查全局碰撞及当前订单号，由归属守卫决定是否允许首次认领。</summary>
    private async Task<GameOrderEntity?> FindReportedOrderAsync(GameUserPayReportRequest request, long applicationId)
    {
        var channel = request.PayChannel.ToString(CultureInfo.InvariantCulture);
        var candidates = await _payOrderRepository.AsQueryable()
            .Where(row => row.ApplicationId == applicationId && row.ReportKey == request.OrderId)
            .Where(row => row.PayChannel == channel)
            .Take(2).ToListAsync();
        if (candidates.Count > 1)
            { throw new BadHttpRequestException("上报渠道无法确定", StatusCodes.Status403Forbidden); }
        return candidates.FirstOrDefault() ?? await _payOrderRepository.GetFirstAsync(row =>
            row.ReportKey == request.OrderId || row.OrderId == request.OrderId);
    }

    private async Task<HttpJsonResultData<object>> RecordReportAsync(GameUserPayReportRequest request, long applicationId)
    {
        var order = await FindReportedOrderAsync(request, applicationId);
        if (order == null)
        {
            var role = await RequireUniqueRoleAsync(applicationId, request.UserId);
            if (role == null) { return GameApiResult.Error<object>(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定"); }
            var version = ResolveVersion(applicationId, request.PackageId, request.PayChannel, role.IsSandbox == true, out var failure);
            if (version == null) { return GameApiResult.Error<object>(failure, "未找到可用的分包支付版本"); }
            order = new GameOrderEntity
            {
                ApplicationId = applicationId,
                SourcePackageId = request.PackageId,
                EffectivePackageId = version.PackageId,
                PaymentConfigVersionId = version.Id,
                ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + new GamePurchaseOrderPolicyEntity().OrderPayableSeconds,
                AccountId = request.UserId.ToString(CultureInfo.InvariantCulture),
                PlayerId = role.Id.ToString(CultureInfo.InvariantCulture),
                AreaId = role.AreaId,
                Sku = 0,
                ProductId = request.ProductId,
                PayChannel = request.PayChannel.ToString(CultureInfo.InvariantCulture),
                Platform = string.Empty,
                Channel = request.Channel?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                SubChannel = string.Empty,
                Country = string.Empty,
                Amount = ToOrderAmount(request.RealMoney),
                Content = string.Empty,
                AdventureSuffix = string.Empty,
                Status = OrderStatusEnum.Unpaid,
                IsSandbox = role.IsSandbox == true,
                ReportKey = request.OrderId,
                OrderId = request.OrderId,
            };
            ApplyReport(order, request);
            await _payOrderRepository.InsertAsync(order);
        }
        else
        {
            return await UpdateReportAsync(order, applicationId, request);
        }

        return HttpJsonResultData<object>.Success(null!);
    }

    /// <summary>并发输家及重复上报均重新核对渠道、应用与玩家，仅允许改写流水事实。</summary>
    private async Task<HttpJsonResultData<object>> UpdateReportAsync(GameOrderEntity order, long applicationId, GameUserPayReportRequest request)
    {
        var channel = request.PayChannel.ToString(CultureInfo.InvariantCulture);
        var account = request.UserId.ToString(CultureInfo.InvariantCulture);
        if (order.ApplicationId != applicationId || order.SourcePackageId != request.PackageId || order.AccountId != account || order.PayChannel != channel
            || (order.ReportKey != null && order.ReportKey != request.OrderId)
            || !await CommerceOwnership.OrderFactsMatchAsync(_payOrderRepository.AsSugarClient(), order))
            { return GameApiResult.Error<object>(OrderErrorCode.NotifyOrderNotFound, "订单不存在"); }
        ApplyReport(order, request);
        order.ReportKey = request.OrderId;
        var changed = await _payOrderRepository.AsUpdateable(order)
            .UpdateColumns(row => new { row.RealMoney, row.Currency, row.Level, row.StrScene, row.ReportKey })
            .Where(row => row.Id == order.Id && row.ApplicationId == applicationId && row.PayChannel == channel && row.AccountId == account && row.IsDeleted == false
                && (row.ReportKey == request.OrderId || (row.ReportKey == null && row.OrderId == request.OrderId)))
            .ExecuteCommandAsync();
        return changed == 1 ? HttpJsonResultData<object>.Success(null!) : GameApiResult.Error<object>(OrderErrorCode.NotifyOrderNotFound, "订单不存在");
    }

    /// <summary>请求体分包必须先与验签应用及会话绑定交叉核验，再允许玩家档案建立或订单读写。</summary>
    private async Task<long?> RequireScopeAsync(long userId, long packageId)
    {
        var package = await PaymentPackageScope.RequireAsync(this, _payOrderRepository.AsSugarClient(), packageId);
        if (package == null)
        {
            return null;
        }

        return await PlayerBusinessScope.RequireAsync(this, userId, validatedIdentity: package.Identity);
    }

    /// <summary>旧支付协议不携带角色时，只允许映射到当前应用中唯一且区服归属一致的角色。</summary>
    private async Task<GameRoleEntity?> RequireUniqueRoleAsync(long applicationId, long userId)
    {
        var database = _payOrderRepository.AsSugarClient();
        try
        {
            var roles = await database.Queryable<GameRoleEntity>()
                .InnerJoin<GameAreaEntity>((role, area) => role.AreaId == area.Id)
                .Where((role, area) => area.ApplicationId == applicationId && area.IsDeleted == false && area.IsEnabled == true && role.UserId == userId && role.IsDeleted == false)
                .Select((role, area) => role).Take(2).ToListAsync();
            return roles.Count == 1 ? roles[0] : null;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            LogHelper.Warning($"支付角色读取失败 {error.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Report 侧流水字段回填（RealMoney/Currency/Level/StrScene）
    /// </summary>
    private static void ApplyReport(GameOrderEntity order, GameUserPayReportRequest request)
    {
        order.RealMoney = request.RealMoney;
        order.Currency = request.Currency;
        order.Level = request.Level;
        order.StrScene = request.StrScene;
    }

    private GamePaymentConfigVersionEntity? ResolveVersion(long app, long packageId, int payChannel, bool sandbox, out PaymentErrorCode failure)
    {
        var db = _payOrderRepository.AsSugarClient();
        var channel = GamePayReceiptVerifier.MapChannelName(payChannel.ToString(CultureInfo.InvariantCulture));
        failure = PaymentErrorCode.PayChannelNotSupported;
        if (channel.Length == 0) { return null; }
        failure = PaymentErrorCode.PackageIdentityRequired;
        var source = db.Queryable<GameAppPackageEntity>().First(p => p.Id == packageId && p.ApplicationId == app);
        if (!PaymentOptionSettingProvider.PackageMatchesScope(source)) { return null; }
        failure = PaymentErrorCode.PaymentConfigMissing;
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Disable) { return null; }
        var effective = PaymentOptionSettingProvider.ResolveEffectivePackage(db, source);
        if (effective == null)
        {
            failure = PaymentErrorCode.PaymentInheritRejected;
            return null;
        }
        var config = db.Queryable<GamePaymentConfigEntity>().Single(c => c.ApplicationId == app && c.PackageId == effective.Id &&
            c.PayChannel == channel && c.IsSandbox == sandbox && c.IsEnabled == true && c.IsDeleted == false);
        if (config?.CurrentVersionId is not > 0) { return null; }
        return db.Queryable<GamePaymentConfigVersionEntity>().Single(v => v.Id == config.CurrentVersionId &&
            v.ConfigId == config.Id && v.ApplicationId == app && v.PackageId == effective.Id && v.PayChannel == channel &&
            v.IsSandbox == sandbox && v.RevokedTime == null && v.IsDeleted == false);
    }

    private static uint ToOrderAmount(long? amount)
    {
        if (!amount.HasValue || amount.Value <= 0)
        {
            return 0;
        }

        return amount.Value > uint.MaxValue ? uint.MaxValue : (uint)amount.Value;
    }

    private static string GetProductId(GameOrderEntity order)
    {
        if (!string.IsNullOrWhiteSpace(order.ProductId))
        {
            return order.ProductId;
        }

        return order.Sku > 0 ? order.Sku.ToString(CultureInfo.InvariantCulture) : string.Empty;
    }
}
