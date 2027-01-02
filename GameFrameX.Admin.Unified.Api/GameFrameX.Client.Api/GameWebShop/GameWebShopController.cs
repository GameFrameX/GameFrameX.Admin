using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using GameFrameX.Client.Api.GamePlayerOrder.Services;

namespace GameFrameX.Client.Api.GameWebShop;

/// <summary>
/// 网页商城：商品查询、下单与支付回调。下单经统一建单核心（<see cref="GamePlayerOrderCreationService.CreateOrderAsync"/>）预创建订单并写入奖励快照；
/// 回调只保留渠道差异（MD5 验签、TRADE_SUCCESS 过滤、out_trade_no 查单），支付确认经统一支付确认事务核心
/// （<see cref="GamePlayerOrderPaymentService.ConfirmPaidAsync"/>），发货交给统一发货账本（账本占位 + 投递器），本控制器不直接向游戏服发货。
/// </summary>
public class GameWebShopController : BaseController<GameWebShopEntity>
{
    private readonly HttpClient _httpClientFactory;

    private readonly SqlSugarRepository<GamePlayerEntity> _playerService;
    private readonly SqlSugarRepository<GameAreaEntity> _areaService;
    private readonly SqlSugarRepository<GamePlayerOrderEntity> _gamePlayerOrder;
    private readonly SqlSugarRepository<SystemConfigEntity> _systemConfigService;
    private readonly GamePlayerOrderFulfillmentIntentService _fulfillmentIntents;
    private readonly GamePlayerOrderFulfillmentDispatcher _fulfillmentDispatcher;
    private readonly GamePlayerOrderPaymentService _paymentService;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 网页商城回调端点路由段（公开回调 {packageId} 可选路由模板，不含分包段）。
    /// </summary>
    private const string WebShopNotifyCallbackRoute = "NotifyWebShop";

    /// <summary>
    /// </summary>
    /// <param name="service">网页商城服务</param>
    /// <param name="httpClientFactory"></param>
    /// <param name="playerService">角色服务</param>
    /// <param name="areaService">区服服务</param>
    /// <param name="gamePlayerOrder"></param>
    /// <param name="systemConfigService"></param>
    /// <param name="fulfillmentIntents">发货账本占位服务：回调确认订单后为已付订单确保唯一采购意图。</param>
    /// <param name="fulfillmentDispatcher">统一发货投递器：回调内联投递一次，未落定的意图由后台循环接续。</param>
    /// <param name="paymentService">统一支付确认事务核心：认领订单、占位采购意图与记录已确认流水同一事务提交。</param>
    /// <param name="clock">时钟：统一建单核心写入更新时间。</param>
    public GameWebShopController(
        HttpClient httpClientFactory,
        SqlSugarRepository<GameWebShopEntity> service,
        SqlSugarRepository<GamePlayerEntity> playerService,
        SqlSugarRepository<GameAreaEntity> areaService,
        SqlSugarRepository<GamePlayerOrderEntity> gamePlayerOrder,
        SqlSugarRepository<SystemConfigEntity> systemConfigService,
        GamePlayerOrderFulfillmentIntentService fulfillmentIntents,
        GamePlayerOrderFulfillmentDispatcher fulfillmentDispatcher,
        GamePlayerOrderPaymentService paymentService,
        TimeProvider clock) : base(service)
    {
        _httpClientFactory = httpClientFactory;
        _playerService = playerService;
        _areaService = areaService;
        _gamePlayerOrder = gamePlayerOrder;
        _systemConfigService = systemConfigService;
        _fulfillmentIntents = fulfillmentIntents;
        _fulfillmentDispatcher = fulfillmentDispatcher;
        _paymentService = paymentService;
        _clock = clock;
    }

    /// <summary>
    /// 获取网页商城商品
    /// </summary>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(List<GameWebShopResponse>))]
    public async Task<HttpJsonResultData<List<GameWebShopResponse>>> Get([FromBody] GameWebShopListRequest request)
    {
        // 分包只从签名覆盖的请求体读取，必须属于已验签应用。
        var applicationId = await PaymentPackageScope.RequireApplicationAsync(PRepository.AsSugarClient(), HttpContext, request.PackageId);
        if (applicationId == null)
        {
            return HttpJsonResultData<List<GameWebShopResponse>>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var list = await PRepository.AsQueryable().Where(g => g.IsUp && g.ApplicationId == applicationId.Value).Select<GameWebShopResponse>().OrderByDescending(g => g.Weight).ToListAsync();
        return HttpJsonResultData<List<GameWebShopResponse>>.Success(list);
    }


    /// <summary>
    /// 下单一个商品
    /// </summary>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameWebShopBuyResponse))]
    public async Task<HttpJsonResultData<GameWebShopBuyResponse>> Buy([FromBody] GameWebShopBuyRequest input)
    {
        // 包身份入口：分包只取签名覆盖的请求体，必须属于已验签应用且等于会话登录时绑定的分包。
        var package = await PaymentPackageScope.RequireAsync(this, PRepository.AsSugarClient(), input.PackageId, input.AreaId);
        if (package == null)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(PaymentErrorCode.PackageIdentityRequired, ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired));
        }

        var applicationId = package.ApplicationId;
        // 商城配置与回调地址只认服务端已核对的分包。
        HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = input.PackageId;
        var player = await _playerService.GetByIdAsync(input.PlayerId);
        //角色不存在
        if (player == null)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerErrorCode.PlayerNotFound, ErrorLocalizer.Localize(GamePlayerErrorCode.PlayerNotFound));
        }

        //区服不一致
        if (player.AreaId != input.AreaId)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(AreaErrorCode.AreaNotFound, ErrorLocalizer.Localize(AreaErrorCode.AreaNotFound));
        }

        await PlayerBusinessScope.RequireAsync(this, player.UserId, input.AreaId, validatedIdentity: package.Identity);

        var gameAreaEntity = await _areaService.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).FirstAsync(u => u.Id == input.AreaId);

        if (gameAreaEntity.IsNull() || gameAreaEntity.ServerStatus == GameServerStatus.Unknown
                                    || gameAreaEntity.ServerStatus == GameServerStatus.Offline
                                    || gameAreaEntity.ServerStatus == GameServerStatus.Maintenance)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(AreaErrorCode.AreaCannotBuy, ErrorLocalizer.Localize(AreaErrorCode.AreaCannotBuy));
        }

        //查询商品
        var shop = await PRepository.GetAsync(g => g.Id == input.Id && g.IsUp && g.ApplicationId == applicationId);
        if (shop == null)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
        }

        //判断支付方式
        if (input.Type == "")
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
        }

        // 商品奖励只给商品主键与数量：游戏侧道具 Id（ConfigId）由统一建单核心在事务内按订单应用解析并写入规范快照，
        // 跨应用商品、未配置道具或奖励为空都在核心里拒绝下单（适配层不复制业务规则）。
        var shopItems = JsonHelper.Deserialize<List<PropertyItemResponse>>(shop.ItemJson) ?? new List<PropertyItemResponse>();
        if (shopItems.Count == 0)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
        }

        var rewards = shopItems.Select(item => new GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse
        {
            Id = item.Id,
            Count = item.Count,
            ItemId = item.ItemId,
            Star = item.Star
        }).ToList();

        var param = new Dictionary<string, string>();
        param[WebShopPaymentFields.PlayerIdentifier] = input.PlayerId.ToString();
        param[WebShopPaymentFields.AreaIdentifier] = input.AreaId.ToString();
        param[WebShopPaymentFields.ShopIdentifier] = input.Id.ToString();

        var postParams = new Dictionary<string, string>();
        var systemConfig = await GetWebShopConfigAsync();
        if (systemConfig == null)
        {
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(AreaErrorCode.AreaCannotBuy, ErrorLocalizer.Localize(AreaErrorCode.AreaCannotBuy));
        }

        try
        {
            var systemConfigParams = systemConfig;
            // 价格精确换算成分：小数部分非零（6.509 元）直接拒绝，不截断、不四舍五入。
            if (!decimal.TryParse(shop.RealPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var realPrice))
            {
                return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
            }

            var amountMinor = realPrice * 100m;
            if (amountMinor != decimal.Truncate(amountMinor) || amountMinor <= 0 || amountMinor > uint.MaxValue)
            {
                return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
            }

            // out_trade_no 用 Foundation 雪花 ID 作全局幂等键（替代时间戳+随机数，回调按其查重防重放）
            var outTradeNo = SnowFlakeIdHelper.Instance.NextId().ToString();
            postParams[WebShopPaymentFields.ProviderIdentifier] = systemConfigParams.Pid;
            postParams[WebShopPaymentFields.Type] = input.Type;
            postParams[WebShopPaymentFields.MerchantOrderNumber] = outTradeNo;
            // 下单前把配置地址规范化为能命中回调路由的完整地址：站点根地址自动补路由段（含当前分包段）、
            // 旧三段地址自动去段重建、无法识别的路径直接拒绝下单，避免网关回调打在无法命中的地址上导致不发货。
            var notifyUrl = PublicCallbackNotifyUrlBuilder.Build(systemConfigParams.NotifyUrl, WebShopNotifyCallbackRoute, applicationId, input.PackageId);
            if (notifyUrl == null)
            {
                return HttpJsonResultData<GameWebShopBuyResponse>.Error(AreaErrorCode.AreaCannotBuy, ErrorLocalizer.Localize(AreaErrorCode.AreaCannotBuy));
            }

            postParams[WebShopPaymentFields.NotifyUrl] = notifyUrl;
            postParams[WebShopPaymentFields.ReturnUrl] = systemConfigParams.ReturnUrl;
            postParams[WebShopPaymentFields.Parameter] = JsonHelper.Serialize(param);
            postParams[WebShopPaymentFields.Name] = shop.Name;
            postParams[WebShopPaymentFields.Money] = shop.RealPrice;
            postParams[WebShopPaymentFields.SignatureType] = "MD5";
            postParams[WebShopPaymentFields.Signature] = CreateMd5Sign(postParams, systemConfigParams.Sign);

            // 预创建 Unpaid 订单走统一建单核心：归属由核心在事务内复核，道具 Id 由核心解析为游戏侧 ConfigId 并写入奖励快照；
            // 预创建失败则不向网关提交。
            try
            {
                await CreatePreCreatedOrderAsync(input, player, shop, outTradeNo, (uint)amountMinor, rewards);
            }
            catch (GamePlayerOrderException exception)
            {
                return exception.PaymentCode is { } paymentCode
                    ? HttpJsonResultData<GameWebShopBuyResponse>.Error(paymentCode, ErrorLocalizer.Localize(paymentCode))
                    : HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
            }

            // 发送POST请求
            var formContent = new FormUrlEncodedContent(postParams);
            var response = await _httpClientFactory.PostAsync("https://zlpay.zilancreative.com/submit.php", formContent);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var regex = new Regex(@"window\.location\.replace\(['""](.+?)['""]\)");
                var match = regex.Match(responseContent);
                if (match.Success)
                {
                    var output = new GameWebShopBuyResponse();
                    output.Html = "https://zlpay.zilancreative.com" + match.Groups[1].Value;
                    output.OrderId = postParams[WebShopPaymentFields.MerchantOrderNumber];
                    return HttpJsonResultData<GameWebShopBuyResponse>.Success(output);
                }

                return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
            }

            return HttpJsonResultData<GameWebShopBuyResponse>.Error(GamePlayerOrderOperationErrorCode.WebShopNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.WebShopNotFound));
        }
        catch (Exception exception)
        {
            LogHelper.Error(exception);
            return HttpJsonResultData<GameWebShopBuyResponse>.Error(SystemErrorCode.InnerError, ErrorLocalizer.Localize(SystemErrorCode.InnerError));
        }
    }

    /// <summary>
    /// 支付网关回调（zlpay notify）。信任链固定为：① 强制验签（签名不匹配一律拒绝且不发货）→ ② 按 out_trade_no 幂等查单并校验归属
    /// → ③ 状态守卫（仅 Unpaid / NotShipped 可进入，其余状态幂等返回成功）→ ④ 统一支付确认事务核心认领订单（金额、币种、渠道与订单
    /// 全等才确认，同一事务占位采购意图并记录已确认流水）→ ⑤ 内联投递一次。业务参数（PlayerId/AreaId/ShopId/实付金额）不取自回调，
    /// 一律回读 Buy 预创建的订单快照；param 回显不解析（不可信输入不参与解析）。
    /// 发货与内购走同一执行链：意图按 <c>purchase:{ApplicationId}:{公开单号}</c> 唯一，投递器以租约仲裁并发，回执全等才在同一事务
    /// 落定账本、订单与累充。回调只在支付确认与意图持久化之后应答网关；内联投递未落定或抛出异常都不让回调报错，
    /// 未落定的意图由后台循环接续，需要人工的行在账本页补发。
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("webshop", "payment")]
    [HttpGet(PaymentCallbackRoute.Template)]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyWebShop([FromQuery] GameWebShopBuyNotifyRequest data)
    {
        ClientRequestTrace.Current?.Step("查询商城回调分包");
        var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
        if (package == null)
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
        }

        if (data.TradeStatus != "TRADE_SUCCESS")
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        var systemConfigParams = await GetWebShopConfigAsync();
        if (systemConfigParams == null)
        {
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=订单服务器参数错误");
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AreaErrorCode.AreaCannotBuy, ErrorLocalizer.Localize(AreaErrorCode.AreaCannotBuy));
        }

        // ① 验签（强制）：以回传业务参数重建字典重算 MD5（key 复用 web_shop_params.Sign）。
        // 签名不匹配一律拒绝；日志不保存签名，避免公开回调凭证进入运行日志。
        ClientRequestTrace.Current?.Step("校验商城通知签名");
        var expectedSign = CreateMd5Sign(BuildNotifySignParameters(data), systemConfigParams.Sign);
        if (!FixedTimeEqualsIgnoreCase(expectedSign, data.Sign))
        {
            LogHelper.Warning($"网页商城回调验签不匹配：packageId={package.Id}");
            return HttpJsonResultData<BaseOperationAckResponse>.Error(AuthErrorCode.SignatureVerifyFailed, ErrorLocalizer.Localize(AuthErrorCode.SignatureVerifyFailed));
        }

        // ② 幂等查单：out_trade_no 是 Buy 预创建订单的全局幂等键（雪花 ID），查无此单视为伪造/异常回调
        ClientRequestTrace.Current?.Step("查询商城订单");
        var order = await _gamePlayerOrder.GetAsync(g => g.OrderId == data.OutTradeNo);
        if (order == null)
        {
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=预创建订单不存在");
            return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
        }

        // 归属校验先于认领与终态回放，错误分包不能认领、回放或发货。
        ClientRequestTrace.Current?.Step("核对商城订单归属");
        if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, order))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
        }

        // 状态守卫：仅 Unpaid（待认领）与 NotShipped（已认领待发货）可进入；其余状态（Shipped、退款中、Refunded、Voided 等）
        // 幂等返回成功，不建意图、不投递、不累充。
        if (order.Status is not (GamePlayerOrderStatusEnum.Unpaid or GamePlayerOrderStatusEnum.NotShipped))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        // ③ 支付确认走统一支付确认事务核心：认领 Unpaid→NotShipped、记录渠道交易号、占位采购意图与记录已确认流水在同一事务提交；
        //    核心在事务内核对渠道（只能是网页支付）、分包归属、币种与精确金额（1.009 元这类非整分金额直接拒绝），任何不符都零认领、零发货；
        //    并发重复通知由渠道流水唯一索引仲裁，只产生一次确认。回调原文（不含签名）随流水留档。
        var fact = new GamePlayerOrderPaymentFact
        {
            Channel = WebShopChannel,
            MerchantScope = order.MerchantScope ?? string.Empty,
            SourcePackageId = package.Id,
            OutTradeNo = data.OutTradeNo,
            ProviderTransactionId = data.TradeNo,
            AmountYuan = data.Money,
            Currency = WebShopCurrency,
            RawPayloadJson = JsonHelper.Serialize(new { data.Pid, data.TradeNo, data.OutTradeNo, data.Type, data.Name, data.Money, data.TradeStatus, data.Param })
        };
        GamePlayerOrderPaymentOutcome outcome;
        try
        {
            ClientRequestTrace.Current?.Step("确认商城支付");
            outcome = await _paymentService.ConfirmPaidAsync(package.ApplicationId, order.Environment ?? string.Empty, fact);
        }
        catch (ArgumentException)
        {
            // 交易号、金额或币种缺失：按金额不符拒绝，订单保持 Unpaid。
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=支付事实不完整");
            return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch));
        }

        switch (outcome.Result)
        {
            case ChannelTransactionResult.Rejected:
            {
                // 核心的硬拒绝：零认领、零流水、零意图、零投递。金额与币种类拒绝按金额不符应答，渠道与归属类拒绝按订单不存在应答。
                var rejection = outcome.Reason ?? GamePlayerOrderPaymentRejectionReasons.FactInvalid;
                LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason={rejection}");
                return rejection is GamePlayerOrderPaymentRejectionReasons.AmountMismatch or GamePlayerOrderPaymentRejectionReasons.AmountFractional
                    or GamePlayerOrderPaymentRejectionReasons.CurrencyMismatch or GamePlayerOrderPaymentRejectionReasons.CurrencyMissing
                    ? HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch))
                    : HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
            }
            case ChannelTransactionResult.Mismatch:
                LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=金额或币种不符");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyAmountMismatch));
            case ChannelTransactionResult.Conflict:
                // 已付订单只接受同一交易的重复通知；另一笔交易命中同一单属于串单，隔离待查，不应答成功。
                LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=交易冲突");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
            case ChannelTransactionResult.Unbound:
                LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=订单未绑定");
                return HttpJsonResultData<BaseOperationAckResponse>.Error(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound, ErrorLocalizer.Localize(GamePlayerOrderOperationErrorCode.NotifyOrderNotFound));
        }

        var confirmed = outcome.Order ?? order;

        // ④ 账本占位：确认事务内已插入采购意图；重复通知或并入前认领的订单在此补齐。意图持久化之后才应答网关。
        ClientRequestTrace.Current?.Step("登记商城发货意图");
        var ledger = await _fulfillmentIntents.EnsurePurchaseIntentAsync(confirmed);

        // ⑤ 内联投递一次：任何结果都不影响应答。未落定（退避重投、待核对、转人工、被其他持有者占用）由后台循环与账本页接续。
        try
        {
            ClientRequestTrace.Current?.Step("投递商城发货");
            var result = await _fulfillmentDispatcher.DispatchAsync(ledger.Id, GamePlayerOrderFulfillmentDispatcher.InlineWorker);
            ClientRequestTrace.Current?.Write($"商城履约已落定={result.IsSettled}");
            if (!result.IsSettled)
            {
                LogHelper.Warning($"网页商城订单内联投递未落定：order={confirmed.Id}, ledger={ledger.Id}, outcome={result.Outcome}, reason={result.Message}");
            }
        }
        catch (Exception exception)
        {
            // 租约不释放，到期后由后台循环接管；日志只含异常类型，不含订单或玩家标识。
            LogHelper.Warning($"网页商城订单内联投递异常：order={confirmed.Id}, ledger={ledger.Id}, type={exception.GetType().Name}");
        }

        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    /// <summary>
    /// 生成签名
    /// </summary>
    /// <param name="parameters"></param>
    /// <param name="key"></param>
    /// <returns></returns>
    public static string CreateMd5Sign(Dictionary<string, string> parameters, string key)
    {
        var filtered = parameters
            .Where(p => p.Value != null
                        && p.Value.ToString() != ""
                        && p.Key != WebShopPaymentFields.Signature
                        && p.Key != WebShopPaymentFields.SignatureType)
            .OrderBy(p => p.Key, StringComparer.Ordinal) // ASCII 升序
            .Select(p => $"{p.Key}={p.Value}");

        var queryString = string.Join("&", filtered);
        var raw = queryString + key;

        using (var md5 = MD5.Create())
        {
            var hash = md5.ComputeHash(Encoding.UTF8.GetBytes(raw));
            return BitConverter.ToString(hash).Replace("-", "").ToLower();
        }
    }

    /// <summary>
    /// 常量时间比较两个十六进制签名（忽略大小写）：统一小写转字节后用
    /// <see cref="CryptographicOperations.FixedTimeEquals"/> 比较，避免短路字符串比较
    /// 向定时攻击泄露匹配前缀长度；长度不等直接返回 false（仅泄露长度差异）。
    /// </summary>
    /// <param name="expectedSign">本地重算的期望签名（小写十六进制）。</param>
    /// <param name="receivedSign">回调回传签名，可为 null。</param>
    /// <returns>是否一致。</returns>
    private static bool FixedTimeEqualsIgnoreCase(string expectedSign, string? receivedSign)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expectedSign.ToLowerInvariant());
        var receivedBytes = Encoding.UTF8.GetBytes((receivedSign ?? string.Empty).ToLowerInvariant());
        return expectedBytes.Length == receivedBytes.Length
               && CryptographicOperations.FixedTimeEquals(expectedBytes, receivedBytes);
    }

    /// <summary>zlpay 结算币种：商城订单与回调事实都以它核对金额与币种。</summary>
    private const string WebShopCurrency = "CNY";

    /// <summary>网页支付渠道标识：回调只能确认支付渠道为它的订单，同分包的其他渠道订单一律拒绝。</summary>
    private const string WebShopChannel = "网页支付";

    /// <summary>
    /// Buy 校验全部通过后经统一建单核心预创建 Unpaid 订单：快照 PlayerId/AreaId/ProductId/实付金额（分）与发货道具列表（GamePlayerOrderRewardSnapshot 形状），
    /// 奖励快照中的道具 Id 使用游戏侧 ConfigId，发货时直接读取订单 Content。
    /// 回调按 out_trade_no 回读此单完成确认与发货，业务参数不取自回调；预创建失败抛 GamePlayerOrderException，Buy 报错且不向网关提交。
    /// </summary>
    /// <param name="input">下单参数（PlayerId/AreaId/商品 Id）。</param>
    /// <param name="player">已校验的角色（AccountId/IsSandbox 来源）。</param>
    /// <param name="shop">已校验的商城商品。</param>
    /// <param name="outTradeNo">雪花 ID 幂等键。</param>
    /// <param name="amountMinor">实付金额（分，已精确换算校验）。</param>
    /// <param name="rewards">商城商品奖励（Id 为商品主键；游戏侧道具 Id 由统一建单核心解析）。</param>
    private async Task CreatePreCreatedOrderAsync(GameWebShopBuyRequest input, GamePlayerEntity player, GameWebShopEntity shop, string outTradeNo, uint amountMinor,
        List<GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto.PropertyItemResponse> rewards)
    {
        // 统一建单核心按订单应用把商品主键解析为游戏侧 ConfigId，写入奖励快照。
        await new GamePlayerOrderCreationService(PRepository.AsSugarClient(), _clock).CreateOrderAsync(new GamePlayerOrderEntity
        {
            ApplicationId = shop.ApplicationId,
            SourcePackageId = input.PackageId,
            EffectivePackageId = input.PackageId,
            // 商品编号 = 商城货架商品主键（GameWebShopEntity.Id）的十进制字符串：商城商品上没有游戏侧商品号字段，履约映射（账本与游戏服发货、退款报文）就用这个编号。
            ProductId = input.Id.ToString(CultureInfo.InvariantCulture),
            AreaId = input.AreaId,
            OrderId = outTradeNo,
            PlayerId = input.PlayerId.ToString(),
            Status = GamePlayerOrderStatusEnum.Unpaid,
            Amount = amountMinor,
            AccountId = player.UserId.ToString(),
            Channel = "聚支付平台",
            PayChannel = WebShopChannel,
            Platform = "web",
            Currency = WebShopCurrency,
            IsSandbox = player.IsSandbox ?? false,
            AdventureSuffix = string.Empty
        }, rewards);
    }

    /// <summary>
    /// 重建 zlpay 回传业务参数字典用于验签：排除 sign/sign_type 与空值（由 CreateMd5Sign 统一过滤），
    /// money 用回传 decimal 的 invariant 无尾零格式转字符串。
    /// </summary>
    /// <param name="data">网关回传参数。</param>
    /// <returns>参与 MD5 签名的业务参数字典。</returns>
    private static Dictionary<string, string> BuildNotifySignParameters(GameWebShopBuyNotifyRequest data)
    {
        return new Dictionary<string, string>
        {
            { WebShopPaymentFields.ProviderIdentifier, data.Pid.ToString(CultureInfo.InvariantCulture) },
            { WebShopPaymentFields.TransactionNumber, data.TradeNo },
            { WebShopPaymentFields.MerchantOrderNumber, data.OutTradeNo },
            { WebShopPaymentFields.Type, data.Type },
            { WebShopPaymentFields.Name, data.Name },
            { WebShopPaymentFields.Money, data.Money.ToString(CultureInfo.InvariantCulture) },
            { WebShopPaymentFields.TradeStatus, data.TradeStatus },
            { WebShopPaymentFields.Parameter, data.Param }
        };
    }

    /// <summary>仅按已验证分包读取商城配置。</summary>
    private async Task<GameWebConfig?> GetWebShopConfigAsync()
    {
        var database = PRepository.AsSugarClient();
        ClientRequestTrace.Current?.Step("查询商城回调分包");
        var package = await CommerceOwnership.CallbackPackageAsync(database, HttpContext);
        if (package == null)
        {
            return null;
        }

        var code = "web_shop_params:" + package.Id;
        var config = await _systemConfigService.GetAsync(x => x.Code == code);
        return config == null ? null : JsonHelper.Deserialize<GameWebConfig>(config.Value);
    }
}