using GameFrameX.Core.Logging;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Wechat;
using SKIT.FlurlHttpClient.Wechat.TenpayV3;
using SKIT.FlurlHttpClient.Wechat.TenpayV3.Events;
using GameFrameX.Client.Api.Integrations.Payment;

namespace GameFrameX.Client.Api.GamePlayerOrder;

public partial class GamePlayerOrderController
{
    /// <summary>
    /// 微信支付回调通知。
    /// <para>应答遵循微信支付规范（非统一信封）：成功返回 200 + <c>{"code":"SUCCESS"}</c>；
    /// 失败返回 500 + <c>{"code":"FAIL","message":"..."}</c>，微信将按退避策略重试，
    /// 重复通知由「Unpaid→NotShipped 原子认领 + 发货幂等」兜底（与支付宝回调同一信任链，C234）。</para>
    /// <para>信任链：先按微信 v3 规范显式验签（<c>Wechatpay-Signature</c> 头，平台证书本地验），
    /// 再解密资源、校验金额，最后原子认领发货；<c>DeserializeEvent</c> 本身不验签，验签绝不可省略。</para>
    /// </summary>
    /// <returns>微信规范 JSON 应答</returns>
    [PublicCallbackEndpoint("wechat", "payment")]
    [HttpPost(PaymentCallbackRoute.Template)]
    public async Task<IActionResult> NotifyWeChatPay()
    {
        string callbackJson;
        using (var reader = new StreamReader(Request.Body))
        {
            ClientRequestTrace.Current?.Step("读取微信支付通知");
            callbackJson = await reader.ReadToEndAsync();
        }


        ClientRequestTrace.Current?.Step("检查微信验签头");
        var timestamp = Request.Headers["Wechatpay-Timestamp"].FirstOrDefault();
        var nonce = Request.Headers["Wechatpay-Nonce"].FirstOrDefault();
        var signature = Request.Headers["Wechatpay-Signature"].FirstOrDefault();
        var serialNumber = Request.Headers["Wechatpay-Serial"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(nonce) ||
            string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(serialNumber))
        {
            LogHelper.Warning("微信支付回调缺少验签请求头（Wechatpay-Timestamp/Nonce/Signature/Serial）");
            return WechatPayFail("缺少验签请求头");
        }

        // 多商户配置场景逐候选验签：验签（Wechatpay-Signature）依赖各候选商户的平台证书，拒绝不同商户同时通过
        WechatPayOptionSetting? matchedSetting = null;
        var clients = new Dictionary<WechatPayOptionSetting, WechatTenpayClient>();
        WechatTenpayEvent? callbackEvent = null;
        var verified = new List<WechatPayOptionSetting>();
        // 候选按版本倒序。每个商户仅用最新凭据验签一次，禁止旧版签名恢复信任。
        ClientRequestTrace.Current?.Step("匹配微信商户配置");
        var groups = _paymentChannelFactory.GetOptionSettings("wechat").OfType<WechatPayOptionSetting>()
            .GroupBy(s => new { s.WechatPayAppId, s.WechatPayMerchantId }).ToList();
        foreach (var setting in groups.Select(group => group.First()))
        {
            try
            {
                ClientRequestTrace.Current?.Step("获取微信支付客户端");
                var client = await WechatTenpayClientFactory.GetClientAsync(setting);
                ClientRequestTrace.Current?.Step("校验微信通知签名");
                var verifyResult = client.VerifyEventSignature(timestamp, nonce, callbackJson, signature, serialNumber);
                if (!verifyResult.Result)
                {
                    LogHelper.Warning($"微信支付回调验签失败（候选配置） - merchant:{setting.WechatPayMerchantId}");
                    continue;
                }

                callbackEvent = client.DeserializeEvent(callbackJson);
                matchedSetting = setting;
                clients.Add(setting, client);
                verified.Add(setting);
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"微信支付回调验签异常（候选配置） - merchant:{setting.WechatPayMerchantId}, error:{ex.GetType().Name}");
            }
        }

        if (CallbackVersions.Accept(HttpContext, verified) == null || matchedSetting == null || callbackEvent == null)
        {
            LogHelper.Warning("微信支付回调验签失败，无可用商户配置");
            return WechatPayFail("签名验证失败");
        }

        // 只处理支付成功通知，其余通知类型（退款等）直接确认，避免微信对可忽略事件持续重试
        if (!"TRANSACTION.SUCCESS".Equals(callbackEvent.EventType))
        {
            return WechatPaySuccess();
        }

        // 仅允许已验签的同一商户组内，在解密失败后回试前代凭据。
        TransactionResource? resource = null;
        var merchant = groups.Single(g => ReferenceEquals(g.First(), matchedSetting));
        foreach (var setting in merchant)
        {
            try
            {
                ClientRequestTrace.Current?.Step("解密微信交易资源");
                var decryptor = clients.TryGetValue(setting, out var existing) ? existing : await WechatTenpayClientFactory.GetClientAsync(setting);
                resource = decryptor.DecryptEventResource<TransactionResource>(callbackEvent);
                if (resource == null)
                {
                    continue;
                }

                matchedSetting = setting;
                break;
            }
            catch (Exception)
            {
                LogHelper.Warning("微信支付回调资源解密失败");
            }
        }

        if (resource == null)
        {
            return WechatPayFail("回调资源解密失败");
        }

        var decryptable = merchant.Where(s => s.WechatPayApiV3Secret == matchedSetting.WechatPayApiV3Secret);
        if (CallbackVersions.Accept(HttpContext, decryptable) == null)
        {
            return WechatPayFail("回调凭据不一致");
        }

        if (resource.TradeState != "SUCCESS" || resource.Amount == null)
        {
            LogHelper.Warning($"微信支付回调交易状态异常 - outTradeNo:{resource.OutTradeNumber}, tradeState:{resource.TradeState}");
            return WechatPayFail("交易状态异常");
        }

        if (!TryParsePaymentId(resource.OutTradeNumber, out var orderId) || resource.Attachment != resource.OutTradeNumber ||
            resource.AppId != matchedSetting.WechatPayAppId || resource.MerchantId != matchedSetting.WechatPayMerchantId ||
            string.IsNullOrWhiteSpace(resource.TransactionId))
        {
            LogHelper.Warning($"微信支付回调订单号无效 - {resource.OutTradeNumber}");
            return WechatPayFail("订单号无效");
        }

        using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            ClientRequestTrace.Current?.Step("查询渠道订单");
            var gamePlayerOrder = await PRepository.GetSingleAsync(m => m.Id == orderId, cts.Token);
            ClientRequestTrace.Current?.Step("核对回调订单归属");
            if (!await CommerceOwnership.OrderMatchesAsync(PRepository.AsSugarClient(), HttpContext, gamePlayerOrder))
            {
                LogHelper.InfoConsole($"订单信息找不到 - {orderId}");
                return WechatPayFail("订单不存在");
            }

            // 金额、币种与归属交给统一支付确认核心精确核对（微信回调 total 为分，币种在 amount.currency）。
            ClientRequestTrace.Current?.Step("查询支付角色");
            var gamePlayerEntity = await _gamePlayerService.GetAsync(m => m.Id == long.Parse(gamePlayerOrder.PlayerId));
            if (gamePlayerEntity == null)
            {
                LogHelper.InfoConsole($"用户角色ID不存在 - {orderId}");
                return WechatPayFail("角色不存在");
            }

            ClientRequestTrace.Current?.Step("解析回调分包");
            var package = await CommerceOwnership.CallbackPackageAsync(PRepository.AsSugarClient(), HttpContext);
            if (package == null)
            {
                LogHelper.Warning($"微信支付回调分包无效 - orderId:{orderId}");
                return WechatPayFail("订单不存在");
            }

            var fact = new GamePlayerOrderPaymentFact
            {
                Channel = "wechat",
                MerchantScope = gamePlayerOrder.MerchantScope ?? string.Empty,
                SourcePackageId = package.Id,
                OutTradeNo = gamePlayerOrder.OrderId,
                ProviderTransactionId = resource.TransactionId,
                AmountMinor = (long)resource.Amount.Total,
                Currency = resource.Amount.Currency ?? string.Empty,
                RawPayloadJson = JsonHelper.Serialize(new { orderId, resource.OutTradeNumber, resource.TransactionId, resource.Amount.Total })
            };
            GamePlayerOrderPaymentOutcome outcome;
            try
            {
                ClientRequestTrace.Current?.Step("确认渠道支付");
                outcome = await _paymentService.ConfirmPaidAsync(package.ApplicationId, gamePlayerOrder.Environment ?? string.Empty, fact);
            }
            catch (ArgumentException)
            {
                return WechatPayFail("金额不匹配");
            }

            if (outcome.Result is not (ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate))
            {
                LogHelper.Warning($"微信支付回调支付确认未通过 - orderId:{orderId}, result={outcome.Result}, reason={outcome.Reason}");
                return WechatPayFail(outcome.Reason is GamePlayerOrderPaymentRejectionReasons.AmountMismatch or GamePlayerOrderPaymentRejectionReasons.CurrencyMismatch
                    or GamePlayerOrderPaymentRejectionReasons.CurrencyMissing
                    ? "金额不匹配"
                    : "支付确认未通过");
            }

            // 发货：失败返回 FAIL 由微信重试，发货链路（账本按意图键幂等）自身幂等
            var shipResult = await SendOutGoods(outcome.Order ?? gamePlayerOrder);
            return shipResult.IsSuccess ? WechatPaySuccess() : WechatPayFail("发货失败");
        }
    }

    /// <summary>
    /// 微信支付回调成功应答（微信规范 JSON，非统一信封）
    /// </summary>
    private static ContentResult WechatPaySuccess()
    {
        ClientRequestTrace.Current?.Write("微信支付应答=成功");
        return new ContentResult
        {
            StatusCode = StatusCodes.Status200OK,
            ContentType = "application/json",
            Content = "{\"code\":\"SUCCESS\"}"
        };
    }

    /// <summary>
    /// 微信支付回调失败应答：HTTP 500 + FAIL，微信按退避策略重试
    /// </summary>
    private static ContentResult WechatPayFail(string message)
    {
        ClientRequestTrace.Current?.Write($"微信支付应答=失败 原因={message}");
        return new ContentResult
        {
            StatusCode = StatusCodes.Status500InternalServerError,
            ContentType = "application/json",
            Content = JsonHelper.Serialize(new { code = "FAIL", message })
        };
    }
}