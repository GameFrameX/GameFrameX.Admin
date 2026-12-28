using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Extensions;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;

namespace GameFrameX.Client.Api.GameWebShop;

/// <summary>
/// 网页商城：商品查询、下单与支付回调。下单只预创建订单；回调完成验签、查单、归属与金额校验后认领订单，
/// 发货交给统一发货账本（账本占位 + 投递器），本控制器不再直接向游戏服发货。
/// </summary>
public class GameWebShopController : BaseController<GameWebShopEntity>
{
    private readonly HttpClient _httpClientFactory;

    private readonly Repository<GameRoleEntity> _roleService;
    private readonly Repository<GameAreaEntity> _areaService;
    private readonly Repository<GameOrderEntity> _gameOrderEntity;
    private readonly Repository<SystemConfigEntity> _systemConfigService;
    private readonly FulfillmentIntentService _fulfillmentIntents;
    private readonly FulfillmentDispatcher _fulfillmentDispatcher;

    /// <summary>
    /// 网页商城回调端点路由段（公开回调 {packageId} 可选路由模板，不含分包段）。
    /// </summary>
    private const string WebShopNotifyCallbackRoute = "NotifyWebShop";

    /// <summary>
    /// </summary>
    /// <param name="service">网页商城服务</param>
    /// <param name="httpClientFactory"></param>
    /// <param name="roleService">角色服务</param>
    /// <param name="areaService">区服服务</param>
    /// <param name="gameOrderEntity"></param>
    /// <param name="systemConfigService"></param>
    /// <param name="fulfillmentIntents">发货账本占位服务：回调认领订单后为已付订单确保唯一采购意图。</param>
    /// <param name="fulfillmentDispatcher">统一发货投递器：回调内联投递一次，未落定的意图由后台循环接续。</param>
    public GameWebShopController(
        HttpClient httpClientFactory,
        SqlSugarRepository<GameWebShopEntity> service,
        Repository<GameRoleEntity> roleService,
        Repository<GameAreaEntity> areaService,
        Repository<GameOrderEntity> gameOrderEntity,
        Repository<SystemConfigEntity> systemConfigService,
        FulfillmentIntentService fulfillmentIntents,
        FulfillmentDispatcher fulfillmentDispatcher) : base(service)
    {
        _httpClientFactory = httpClientFactory;
        _roleService = roleService;
        _areaService = areaService;
        _gameOrderEntity = gameOrderEntity;
        _systemConfigService = systemConfigService;
        _fulfillmentIntents = fulfillmentIntents;
        _fulfillmentDispatcher = fulfillmentDispatcher;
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
            return GameApiResult.Error<List<GameWebShopResponse>>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var list = await PRepository.AsQueryable().Where(g => g.IsUp && g.ApplicationId == applicationId.Value).Select<GameWebShopResponse>().OrderByDescending(g => g.Weight).ToListAsync();
        return HttpJsonResultData<List<GameWebShopResponse>>.Success(list);
    }


    /// <summary>
    /// 下单一个商品
    /// </summary>
    /// <returns></returns>
    [HttpPost]
    [ProducesResponseType(200, Type = typeof(GameWebShopEntityBuyResponse))]
    public async Task<HttpJsonResultData<GameWebShopEntityBuyResponse>> Buy([FromBody] GameWebShopEntityBuyRequest input)
    {
        // 包身份入口：分包只取签名覆盖的请求体，必须属于已验签应用且等于会话登录时绑定的分包。
        var package = await PaymentPackageScope.RequireAsync(this, PRepository.AsSugarClient(), input.PackageId, input.AreaId);
        if (package == null)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(PaymentErrorCode.PackageIdentityRequired, PaymentPackageScope.RejectedMessage);
        }

        var applicationId = package.ApplicationId;
        // 商城配置与回调地址只认服务端已核对的分包。
        HttpContext.Items[PaymentOptionSettingProvider.PackageIdKey] = input.PackageId;
        var role = await _roleService.GetByIdAsync(input.RoleId);
        //角色不存在
        if (role == null)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(GameRoleErrorCode.RoleNotFound, "角色不存在");
        }

        //区服不一致
        if (role.AreaId != input.AreaId)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(AreaErrorCode.AreaNotFound, "区服不一致");
        }
        await PlayerBusinessScope.RequireAsync(this, role.UserId, input.AreaId, validatedIdentity: package.Identity);

        var gameAreaEntity = await _areaService.AsQueryable().Filter(null, true).Where(u => u.IsDeleted == false).FirstAsync(u => u.Id == input.AreaId);

        if (gameAreaEntity.IsNull() || gameAreaEntity.ServerStatus == GameServerStatus.Unknown
                                    || gameAreaEntity.ServerStatus == GameServerStatus.Offline
                                    || gameAreaEntity.ServerStatus == GameServerStatus.Maintenance)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(AreaErrorCode.AreaCannotBuy, "当前状态不能购买");
        }

        //查询商品
        var shop = await PRepository.GetAsync(g => g.Id == input.Id && g.IsUp && g.ApplicationId == applicationId);
        if (shop == null)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "商品不存在");
        }

        //判断支付方式
        if (input.Type == "")
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "支付方式不正确");
        }
        // 商品和快照中的道具都必须属于当前应用，扣款前拒绝跨应用引用。快照写游戏侧道具 id（ConfigId）：
        // 发货由统一投递器按订单快照原样发送，与直连目录的奖励快照同形，下单时即校验，无效直接拒绝下单。
        var rewards = JsonHelper.Deserialize<List<PropertyItemResponse>>(shop.ItemJson) ?? new List<PropertyItemResponse>();
        var rewardIds = rewards.Select(item => item.Id).Distinct().ToArray();
        var goodsRows = rewardIds.Length == 0
            ? new List<GameGoodsEntity>()
            : await PRepository.AsSugarClient().Queryable<GameGoodsEntity>()
                .Where(item => rewardIds.Contains(item.Id) && item.ApplicationId == applicationId && item.IsDeleted == false)
                .ToListAsync();
        if (goodsRows.Count != rewardIds.Length)
            { return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "商品不存在"); }
        if (goodsRows.Any(item => item.ConfigId <= 0))
            { return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "商品未配置游戏道具"); }
        var goodsById = goodsRows.ToDictionary(item => item.Id);

        var param = new Dictionary<string, string>();
        param[WebShopPaymentFields.RoleIdentifier] = input.RoleId.ToString();
        param[WebShopPaymentFields.AreaIdentifier] = input.AreaId.ToString();
        param[WebShopPaymentFields.ShopIdentifier] = input.Id.ToString();

        var postParams = new Dictionary<string, string>();
        var systemConfig = await GetWebShopConfigAsync();
        if (systemConfig == null)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(AreaErrorCode.AreaCannotBuy, "订单服务器参数错误");
        }

        try
        {
            var systemConfigParams = systemConfig;
            if (!decimal.TryParse(shop.RealPrice, out var realPrice))
            {
                return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "商品价格不正确");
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
                return GameApiResult.Error<GameWebShopEntityBuyResponse>(AreaErrorCode.AreaCannotBuy, "支付回调地址配置无效，无法构造完整支付回调路由");
            }

            postParams[WebShopPaymentFields.NotifyUrl] = notifyUrl;
            postParams[WebShopPaymentFields.ReturnUrl] = systemConfigParams.ReturnUrl;
            postParams[WebShopPaymentFields.Parameter] = JsonHelper.Serialize(param);
            postParams[WebShopPaymentFields.Name] = shop.Name;
            postParams[WebShopPaymentFields.Money] = shop.RealPrice;
            postParams[WebShopPaymentFields.SignatureType] = "MD5";
            postParams[WebShopPaymentFields.Signature] = CreateMd5Sign(postParams, systemConfigParams.Sign);

            // 预创建 Unpaid 订单落参数快照，回调只信此单；预创建失败则不向网关提交
            if (!await InsertPreCreatedOrderAsync(input, role, shop, outTradeNo, realPrice, rewards, goodsById))
            {
                return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, "预创建订单失败");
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
                    var output = new GameWebShopEntityBuyResponse();
                    output.Html = "https://zlpay.zilancreative.com" + match.Groups[1].Value;
                    output.OrderId = postParams[WebShopPaymentFields.MerchantOrderNumber];
                    return HttpJsonResultData<GameWebShopEntityBuyResponse>.Success(output);
                }

                return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, responseContent);
            }

            return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, JsonHelper.Serialize(response));
        }
        catch (Exception e)
        {
            return GameApiResult.Error<GameWebShopEntityBuyResponse>(OrderErrorCode.WebShopNotFound, JsonHelper.Serialize(e));
        }
    }

    /// <summary>
    /// 支付网关回调（zlpay notify）。信任链固定为：① 强制验签（签名不匹配一律拒绝且不发货）→ ② 按 out_trade_no 幂等查单并校验归属
    /// → ③ 状态守卫（仅 Unpaid / NotShipped 可进入，其余状态幂等返回成功）→ ④ 金额比对 → ⑤ 认领 Unpaid→NotShipped 并记录渠道交易号
    /// → ⑥ 在统一发货账本占位采购意图 → ⑦ 内联投递一次。业务参数（RoleId/AreaId/ShopId/实付金额）不取自回调，
    /// 一律回读 Buy 预创建的订单快照；param 回显不解析（不可信输入不参与解析）。
    /// 发货与内购走同一执行链：意图按 <c>purchase:{ApplicationId}:{公开单号}</c> 唯一，投递器以租约仲裁并发，回执全等才在同一事务
    /// 落定账本、订单与累充。回调只在支付确认与意图持久化之后应答网关；内联投递未落定或抛出异常都不让回调报错，
    /// 未落定的意图由后台循环接续，需要人工的行在账本页补发。
    /// </summary>
    /// <returns></returns>
    [PublicCallbackEndpoint("webshop", "payment")]
    [HttpGet("~/{appId:long:min(1)}/{packageId:long:min(1)}/NotifyWebShop")]
    public async Task<HttpJsonResultData<BaseOperationAckResponse>> NotifyWebShop([FromQuery] GameWebShopEntityBuyNotifyRequest data)
    {
        var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
        if (package == null)
            { return GameApiResult.Error<BaseOperationAckResponse>(OrderErrorCode.NotifyOrderNotFound, "分包不存在"); }
        if (data.TradeStatus != "TRADE_SUCCESS")
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        var systemConfigParams = await GetWebShopConfigAsync();
        if (systemConfigParams == null)
        {
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=订单服务器参数错误");
            return GameApiResult.Error<BaseOperationAckResponse>(AreaErrorCode.AreaCannotBuy, "当前状态不能购买,联系管理员进行补发");
        }

        // ① 验签（强制）：以回传业务参数重建字典重算 MD5（key 复用 web_shop_params.Sign）。
        // 签名不匹配一律拒绝；日志不保存签名，避免公开回调凭证进入运行日志。
        var expectedSign = CreateMd5Sign(BuildNotifySignParameters(data), systemConfigParams.Sign);
        if (!FixedTimeEqualsIgnoreCase(expectedSign, data.Sign))
        {
            LogHelper.Warning($"网页商城回调验签不匹配：packageId={package.Id}");
            return GameApiResult.Error<BaseOperationAckResponse>(AuthErrorCode.SignatureVerifyFailed, "签名验证失败");
        }

        // ② 幂等查单：out_trade_no 是 Buy 预创建订单的全局幂等键（雪花 ID），查无此单视为伪造/异常回调
        var order = await _gameOrderEntity.GetAsync(g => g.OrderId == data.OutTradeNo);
        if (order == null)
        {
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=预创建订单不存在");
            return GameApiResult.Error<BaseOperationAckResponse>(OrderErrorCode.NotifyOrderNotFound, "回调订单不存在");
        }
        // 归属校验先于认领与终态回放，错误分包不能认领、回放或发货。
        if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, order))
            { return GameApiResult.Error<BaseOperationAckResponse>(OrderErrorCode.NotifyOrderNotFound, "回调订单不存在"); }

        // 状态守卫：仅 Unpaid（待认领）与 NotShipped（已认领待发货）可进入；其余状态（Shipped、退款中、Refunded、Voided 等）
        // 幂等返回成功，不建意图、不投递、不累充。
        if (order.Status is not (OrderStatusEnum.Unpaid or OrderStatusEnum.NotShipped))
        {
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }

        // ③ 金额比对：回传金额（分）必须与预创建实付金额一致，少付/多付/非正数均拒绝发货，订单保持 Unpaid。
        // 用 decimal 直接比较（uint 隐式提升），避免不可信金额经 decimal→uint 强转溢出抛异常。
        if (data.Money <= 0 || data.Money * 100 != order.Amount)
        {
            LogHelper.Warning($"网页商城回调拒绝：order={data.OutTradeNo}, reason=金额不符");
            return GameApiResult.Error<BaseOperationAckResponse>(OrderErrorCode.NotifyAmountMismatch, "支付金额与订单不符");
        }

        // ④ 支付确认：首个回调完成 Unpaid→NotShipped 认领并记录渠道交易号（投递前置门据此补记已确认流水；
        //    同一交易号绑定第二张订单由 ux_game_order_provider_transaction 唯一索引拒绝）。
        //    并发重复通知的认领输家继续走下方建意图与投递：账本按意图键幂等，租约保证同一行同一时刻只有一个持有者。
        if (order.Status == OrderStatusEnum.Unpaid)
        {
            await _gameOrderEntity.AsUpdateable()
                .SetColumns(u => new GameOrderEntity { Status = OrderStatusEnum.NotShipped, ProviderTransactionId = data.TradeNo })
                .Where(u => u.OrderId == data.OutTradeNo && u.Status == OrderStatusEnum.Unpaid)
                .ExecuteCommandAsync();
            order.Status = OrderStatusEnum.NotShipped;
            order.ProviderTransactionId = data.TradeNo;
        }

        // ⑤ 账本占位：与内购同一入口。意图持久化之前不应答网关；占位失败按异常应答，由网关重试。
        var ledger = await _fulfillmentIntents.EnsurePurchaseIntentAsync(order);

        // ⑥ 内联投递一次：任何结果都不影响应答。未落定（退避重投、待核对、转人工、被其他持有者占用）由后台循环与账本页接续。
        try
        {
            var result = await _fulfillmentDispatcher.DispatchAsync(ledger.Id, FulfillmentDispatcher.InlineWorker);
            if (!result.IsSettled)
            {
                LogHelper.Warning($"网页商城订单内联投递未落定：order={order.Id}, ledger={ledger.Id}, outcome={result.Outcome}, reason={result.Message}");
            }
        }
        catch (Exception exception)
        {
            // 租约不释放，到期后由后台循环接管；日志只含异常类型，不含订单或玩家标识。
            LogHelper.Warning($"网页商城订单内联投递异常：order={order.Id}, ledger={ledger.Id}, type={exception.GetType().Name}");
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

    /// <summary>
    /// Buy 校验全部通过后预创建 Unpaid 订单：快照 RoleId/AreaId/Sku/实付金额（分）与发货道具列表（PlayerCreateOrderResponse 形状），
    /// 道具 Id 写游戏侧 ConfigId。回调按 out_trade_no 回读此单完成认领与发货，业务参数不取自回调；预创建失败则 Buy 报错且不向网关提交。
    /// </summary>
    /// <param name="input">下单参数（RoleId/AreaId/商品 Id）。</param>
    /// <param name="role">已校验的角色（AccountId/IsSandbox 来源）。</param>
    /// <param name="shop">已校验的商城商品。</param>
    /// <param name="outTradeNo">雪花 ID 幂等键。</param>
    /// <param name="realPrice">实付金额（元，已 TryParse 校验）。</param>
    /// <param name="rewards">商城商品道具列表（Id 为商品主键）。</param>
    /// <param name="goodsById">已核验应用归属的商品行，按商品主键索引。</param>
    /// <returns>预创建是否成功。</returns>
    private async Task<bool> InsertPreCreatedOrderAsync(GameWebShopEntityBuyRequest input, GameRoleEntity role, GameWebShopEntity shop, string outTradeNo, decimal realPrice,
        List<PropertyItemResponse> rewards, Dictionary<long, GameGoodsEntity> goodsById)
    {
        var snapshot = new PlayerCreateOrderResponse
        {
            RoleId = input.RoleId,
            Sku = input.Id,
            Amount = (uint)(realPrice * 100),
            IsNeedPay = true,
            RewardsItem = rewards.Select(item => new PropertyItemResponse
            {
                Id = goodsById[item.Id].ConfigId,
                ItemId = item.ItemId,
                Star = item.Star,
                Count = item.Count,
            }).ToList(),
        };
        var order = new GameOrderEntity
        {
            ApplicationId = shop.ApplicationId,
            SourcePackageId = input.PackageId,
            EffectivePackageId = input.PackageId,
            Sku = input.Id,
            AreaId = input.AreaId,
            OrderId = outTradeNo,
            PlayerId = input.RoleId.ToString(),
            Status = OrderStatusEnum.Unpaid,
            Amount = (uint)(realPrice * 100),
            Content = JsonHelper.Serialize(snapshot),
            AccountId = role.UserId.ToString(),
            Channel = "聚支付平台",
            PayChannel = "网页支付",
            Platform = "web",
            IsSandbox = role.IsSandbox ?? false,
            AdventureSuffix = string.Empty,
        };
        return await _gameOrderEntity.InsertAsync(order);
    }

    /// <summary>
    /// 重建 zlpay 回传业务参数字典用于验签：排除 sign/sign_type 与空值（由 CreateMd5Sign 统一过滤），
    /// money 用回传 decimal 的 invariant 无尾零格式转字符串。
    /// </summary>
    /// <param name="data">网关回传参数。</param>
    /// <returns>参与 MD5 签名的业务参数字典。</returns>
    private static Dictionary<string, string> BuildNotifySignParameters(GameWebShopEntityBuyNotifyRequest data)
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
            { WebShopPaymentFields.Parameter, data.Param },
        };
    }

    /// <summary>分包独立商城密钥；旧全局配置只允许在唯一启用分包可证明归属时兼容。</summary>
    private async Task<GameWebConfig?> GetWebShopConfigAsync()
    {
        var database = PRepository.AsSugarClient();
        var package = await CommerceOwnership.CallbackPackageAsync(database, HttpContext);
        if (package == null) { return null; }
        var code = "web_shop_params:" + package.Id;
        var config = await _systemConfigService.GetAsync(x => x.Code == code);
        return config == null ? null : JsonHelper.Deserialize<GameWebConfig>(config.Value);
    }
}
