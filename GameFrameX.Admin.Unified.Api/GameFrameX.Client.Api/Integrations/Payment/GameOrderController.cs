using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.Integrations.Payment.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;

namespace GameFrameX.Client.Api.Integrations.Payment;

/// <summary>
/// 游戏订单控制器
/// </summary>
public partial class GameOrderController : BaseController<GameOrderEntity>
{
    private readonly IClientApiOptionsProvider _optionsProvider;
    private readonly Repository<GameRoleEntity> _gameRoleService;
    private readonly HttpClient _httpClient;
    private readonly GameOrderShipService _shipService;
    private readonly IPaymentChannelFactory _paymentChannelFactory;
    private readonly IGooglePubSubPushAuthenticator _googlePubSubPushAuthenticator;
    private readonly IGooglePlayPurchaseService _googlePlayPurchaseService;

    /// <summary>
    /// </summary>
    /// <param name="service"></param>
    /// <param name="optionsProvider"></param>
    /// <param name="gameRoleService"></param>
    /// <param name="httpClient"></param>
    /// <param name="shipService"></param>
    /// <param name="paymentChannelFactory"></param>
    /// <param name="googlePubSubPushAuthenticator"></param>
    /// <param name="googlePlayPurchaseService"></param>
    public GameOrderController(SqlSugarRepository<GameOrderEntity> service,
        IClientApiOptionsProvider optionsProvider,
        Repository<GameRoleEntity> gameRoleService,
        HttpClient httpClient,
        GameOrderShipService shipService,
        IPaymentChannelFactory paymentChannelFactory,
        IGooglePubSubPushAuthenticator googlePubSubPushAuthenticator,
        IGooglePlayPurchaseService googlePlayPurchaseService
    ) : base(service)
    {
        _optionsProvider = optionsProvider;
        _gameRoleService = gameRoleService;
        _httpClient = httpClient;
        _shipService = shipService;
        _paymentChannelFactory = paymentChannelFactory;
        _googlePubSubPushAuthenticator = googlePubSubPushAuthenticator;
        _googlePlayPurchaseService = googlePlayPurchaseService;
    }

    /// <summary>
    /// 增加商品订单
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(typeof(HttpJsonResultData<AddGameOrderEntityResponse>), 200)]
    public async Task<HttpJsonResultData<AddGameOrderEntityResponse>> Create([FromBody] CreateGameOrderEntityRequest input)
    {
        var gameAreaEntity = await PRepository.AsSugarClient().Queryable<GameAreaEntity>().Filter(null, true).Where(u => u.IsDeleted == false).Where(u => u.Id == input.AreaId).FirstAsync();
        if (gameAreaEntity == null)
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(AreaErrorCode.AreaNotFound, "区服不存在");
        }
        // 包身份入口：分包只取签名覆盖的请求体，必须属于已验签应用且等于会话登录时绑定的分包；不成立即统一拒绝。
        var package = await PaymentPackageScope.RequireAsync(this, PRepository.AsSugarClient(), input.PackageId, input.AreaId);
        if (package == null)
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = package.ApplicationId;
        // 支付配置定位与回调地址构造只认服务端已核对的分包。
        HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = input.PackageId;
        if (await PurchaseOrderLegacyGuard.BlocksLegacyAsync(PRepository.AsSugarClient(), applicationId))
        {
            // 已启用直连订单契约的应用不再经旧入口下单，避免同一应用出现两条支付链。
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PayChannelNotSupported, "该应用已启用直连订单契约，旧下单入口已关闭");
        }

        var source = await PRepository.AsSugarClient().Queryable<GameAppPackageEntity>().FirstAsync(x => x.Id == input.PackageId && x.ApplicationId == applicationId);
        if (!PaymentOptionSettingProvider.PackageMatchesScope(source))
            { return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage); }
        if (source.PlatformInheritanceMode == InheritanceModeEnum.Disable)
            { return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentConfigMissing, "分包已关闭支付"); }
        var database = PRepository.AsSugarClient();
        async Task<GameRoleEntity?> ReadRoleAsync()
        {
            try
            {
                return await database.Queryable<GameRoleEntity>().FirstAsync(r => r.Id == input.RoleId && r.IsDeleted == false);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogHelper.Warning($"支付角色读取失败 {error.GetType().Name}");
                return null;
            }
        }

        var gameRoleEntity = await ReadRoleAsync();
        if (gameRoleEntity == null || gameRoleEntity.IsDeleted != false)
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
        }
        if (gameRoleEntity.AreaId != input.AreaId)
            { return GameApiResult.Error<AddGameOrderEntityResponse>(PurchaseOrderErrorCode.ScopeMismatch, "角色与区服不匹配"); }
        await PlayerBusinessScope.RequireAsync(this, gameRoleEntity.UserId, input.AreaId, validatedIdentity: package.Identity);
        if (gameRoleEntity.IsSandbox == true &&
            await U2PurchaseSafetyGate.IsTargetApplicationAsync(PRepository.AsSugarClient(), applicationId) &&
            U2PurchaseSafetyGate.IsAffectedProduct(input.Sku.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PayChannelNotSupported,
                "该商品暂缓新购；已付订单、余额和已购权益仍保留，可在订单恢复后查询");
        }

        // 调用游戏服务器验证商品ID相关
        var reqPlayerCreateOrderResult = await _httpClient.PostJsonToStringAsync(GameServerEndpointUrlBuilder.Build(gameAreaEntity, GameServerEndpointKindEnum.ClientDispatch, "req_player_create_order"), new { RoleId = input.RoleId, ProductId = input.Sku, });
        var resultData = reqPlayerCreateOrderResult.ToHttpJsonResult<PlayerCreateOrderResponse>();
        LogHelper.Info($"req_player_create_order ==> {JsonHelper.Serialize(resultData)}");

        if (resultData.IsSuccess == false)
        {
            return HttpJsonResultData<AddGameOrderEntityResponse>.Error(resultData.Code, resultData.Message);
        }

        // 判断是否需要支付
        if (resultData.Data.IsNeedPay == false)
        {
            // 不需要支付，直接返回
            var addGameOrderEntityOutput = new AddGameOrderEntityResponse
            {
                RoleId = input.RoleId,
                Sku = input.Sku,
                IsNeedPay = false,
            };
            return HttpJsonResultData<AddGameOrderEntityResponse>.Success(addGameOrderEntityOutput);
        }

        var entity = input.Adapt<GameOrderEntity>();
        entity.PlayerId = input.RoleId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        entity.Id = SnowFlakeIdHelper.Instance.NextId();
        entity.ApplicationId = applicationId;

        entity.PayChannel = input.PayChannel.Trim().ToLowerInvariant();
        entity.ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + new GamePurchaseOrderPolicyEntity().OrderPayableSeconds;
        entity.Amount = resultData.Data.Amount;
        entity.AccountId = gameRoleEntity.UserId.ToString();
        entity.RoleRegisterTime = gameRoleEntity.CreatedTime > 0 ? gameRoleEntity.CreatedTime : (long?)null;
        entity.AdventureSuffix = resultData.Data.AdventureSuffix;
        entity.Content = JsonHelper.Serialize(resultData.Data);
        // 创建成功
        entity.Status = OrderStatusEnum.Unpaid;
        var effective = PaymentOptionSettingProvider.ResolveEffectivePackage(PRepository.AsSugarClient(), source, out var reason);
        if (effective == null) { return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentInheritRejected, reason); }
        entity.SourcePackageId = input.PackageId;
        entity.EffectivePackageId = effective.Id;
        entity.IsSandbox = gameRoleEntity.IsSandbox ?? false;
        HttpContext.Items[PaymentOptionSettingProvider.PaymentIsSandboxKey] = entity.IsSandbox.Value;

        // 检查是否支持该支付渠道
        if (!_paymentChannelFactory.IsSupported(input.PayChannel))
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PayChannelNotSupported, "不支持的支付渠道");
        }

        // 获取支付渠道处理器
        var paymentHandler = _paymentChannelFactory.GetHandler(input.PayChannel);
        if (paymentHandler == null)
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PayChannelNotSupported, "支付渠道处理器未找到");
        }

        // 获取支付配置
        IPaymentOptionSetting optionSetting;
        try
        {
            optionSetting = _paymentChannelFactory.GetOptionSetting(input.PayChannel);
        }
        catch (InvalidOperationException exception)
        {
            // S3/C401 断链修复点：把回调路由不完整的拒单原因返回给客户端。
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PayChannelNotSupported, exception.Message);
        }
        if (optionSetting == null)
        {
            return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentConfigMissing,
                PaymentOptionSettingProvider.MissingReason(PRepository.AsSugarClient(), source, entity.PayChannel, entity.IsSandbox == true));
        }

        if (HttpContext.Items.TryGetValue(PaymentOptionSettingProvider.BoundVersion, out var version) && version is long versionId)
            { entity.PaymentConfigVersionId = versionId; }
        else
            { return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentConfigMissing, "缺配置"); }

        var entityBase = new GameOrderBase
        {
            Id = entity.Id,
            AccountId = entity.AccountId,
            Sku = entity.Sku.ToString(),
            AreaId = entity.AreaId.ToString(),
            PlayerId = entity.PlayerId,
            ClientIp = input.ClientIp,
            Country = input.Country,
            OrderId = entity.Id.ToString(),
            Amount = entity.Amount,
            IsSandbox = entity.IsSandbox ?? false,
        };
        // 先持久化原单，网关超时也保留同一订单供核实。网关返回后只能更新渠道订单号。
        entity.OrderId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // 游戏服报价发生在事务外。角色或环境改变时拒绝旧报价，避免按错误凭据下单。
        GameOrderEntity updatedEntity;
        await database.Ado.BeginTranAsync();
        try
        {
            var trusted = await ReadRoleAsync();
            if (trusted == null || trusted.AreaId != input.AreaId || trusted.UserId != gameRoleEntity.UserId ||
                (trusted.IsSandbox == true) != (entity.IsSandbox == true))
            {
                await database.Ado.RollbackTranAsync();
                return GameApiResult.Error<AddGameOrderEntityResponse>(PaymentErrorCode.PaymentEnvironmentMismatch, "角色环境不可判定");
            }
            entity.IsSandbox = trusted.IsSandbox == true;
            updatedEntity = await PRepository.InsertReturnEntityAsync(entity);
            await database.Ado.CommitTranAsync();
        }
        catch
        {
            await database.Ado.RollbackTranAsync();
            throw;
        }
        // 使用策略模式处理订单创建
        var paymentResult = await paymentHandler.CreateOrderAsync(entityBase, input, gameRoleEntity, _httpClient, optionSetting);
        if (!paymentResult.IsSuccess)
        {
            return HttpJsonResultData<AddGameOrderEntityResponse>.Fail(paymentResult.ErrorMessage);
        }

        if (entity.PayChannel == "xsolla")
        {
            entity.ProviderTransactionId = paymentResult.OrderEntity.OrderId;
            await PRepository.AsSugarClient().Updateable<GameOrderEntity>()
                .SetColumns(o => o.ProviderTransactionId == entity.ProviderTransactionId)
                .Where(o => o.Id == entity.Id && o.Status == OrderStatusEnum.Unpaid).ExecuteCommandAsync();
        }
        // 注意：累充(AllRecharge)不在下单时递增，改为在发货确认支付成功后递增（见 GameOrderShipService.ShipAsync），避免下单刷 VIP 等级
        // 创建输出对象
        var output = updatedEntity.Adapt<AddGameOrderEntityResponse>();

        // 如果支付结果包含额外信息，则合并
        if (paymentResult.Output != null)
        {
            var paymentOutput = paymentResult.Output;
            if (paymentOutput?.Token != null)
            {
                output.Token = paymentOutput.Token;
            }

            if (paymentOutput?.OrderId != null)
            {
                output.OrderId = paymentOutput.OrderId;
            }
        }

        output.RoleId = input.RoleId;
        output.Sku = input.Sku;
        output.PriceId = resultData.Data.PriceId;
        output.IsNeedPay = true;
        // 沙盒与正式订单都必须完成验付，建单不调用发货。
        return HttpJsonResultData<AddGameOrderEntityResponse>.Success(output);
    }

    private static bool TryParsePaymentId(string? text, out long id) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)
        && id > 0 && text == id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// 发货
    /// </summary>
    /// <param name="gameOrderEntity">订单信息</param>
    /// <param name="isRecharge">是否是充值发货</param>
    /// <param name="isSandBox">是否是沙盒充值</param>
    /// <returns></returns>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SendOutGoods(GameOrderEntity gameOrderEntity, bool isRecharge = false, bool isSandBox = false)
    {
        return await _shipService.ShipAsync(gameOrderEntity.Id, isRecharge, isSandBox);
    }

}
