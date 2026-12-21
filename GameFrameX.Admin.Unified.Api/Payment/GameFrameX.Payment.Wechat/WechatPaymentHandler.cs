// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Foundation.Logger;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Interface;
using GameFrameX.Payment.Abstract.Models;
using SKIT.FlurlHttpClient.Wechat.TenpayV3;
using SKIT.FlurlHttpClient.Wechat.TenpayV3.Models;

namespace GameFrameX.Payment.Wechat;

/// <summary>
/// 微信支付渠道处理器（商户直连）：支持三种调起场景（下单输入的 Scene 属性，缺省 app）：
/// jsapi（小程序 / 公众号网页，需 OpenId）、app（原生 APP）、native（Web 商城扫码）。
/// Token 承载对应调起参数 JSON；金额单位沿用订单实体的最小货币单位（分），直接作为微信的 <c>total</c>。
/// 所有失败都以失败结果返回，不向调用方抛出渠道或网络异常。
/// </summary>
/// <remarks>
/// WeChat Pay payment channel handler (direct merchant mode): supports three invocation scenes (the Scene property of the order creation input, app by default):
/// jsapi (Mini Program or Official Account web page, requires OpenId), app (native APP) and native (QR code for the web shop).
/// The Token field carries the invocation parameters as JSON; the amount keeps the minor currency units (cents) of the order entity and is used directly as the WeChat <c>total</c>.
/// Every failure is returned as a failed result; channel and network exceptions are not thrown to the caller.
/// </remarks>
public class WechatPaymentHandler : IPaymentChannelHandler
{
    /// <summary>
    /// JSAPI 调起场景（小程序 / 公众号网页）。
    /// </summary>
    /// <remarks>
    /// The JSAPI invocation scene (Mini Program or Official Account web page).
    /// </remarks>
    /// <value>场景值 <c>jsapi</c> / The scene value <c>jsapi</c></value>
    public const string SceneJsapi = "jsapi";

    /// <summary>
    /// APP 调起场景（原生 APP），也是未指定场景时的缺省值。
    /// </summary>
    /// <remarks>
    /// The APP invocation scene (native APP), which is also the default when no scene is specified.
    /// </remarks>
    /// <value>场景值 <c>app</c> / The scene value <c>app</c></value>
    public const string SceneApp = "app";

    /// <summary>
    /// Native 扫码调起场景（Web 商城）。
    /// </summary>
    /// <remarks>
    /// The Native QR code invocation scene (web shop).
    /// </remarks>
    /// <value>场景值 <c>native</c> / The scene value <c>native</c></value>
    public const string SceneNative = "native";

    /// <summary>
    /// 支付渠道名称。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, used as the routing key of the handler.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    public string ChannelName
    {
        get { return "wechat"; }
    }

    /// <summary>
    /// 创建订单：按场景调用 TenpayV3 对应的下单接口生成 prepay_id，并组装调起参数。订单号用作商户订单号，商品描述为「商品 + SKU」，
    /// 附加数据携带角色、区服与订单号的 JSON。配置类型不匹配、必填配置缺失、JSAPI 场景缺少 OpenId 或微信返回错误时返回携带错误信息的失败结果。
    /// 本方法不使用 <paramref name="user"/> 与 <paramref name="httpClient"/>。
    /// </summary>
    /// <remarks>
    /// Creates an order: calls the TenpayV3 order API of the scene to obtain a prepay_id and builds the invocation parameters. The order ID is used as the merchant order number, the description is "commodity + SKU",
    /// and the attachment carries the player, area and order IDs as JSON. Returns a failed result carrying the error message when the option setting type mismatches, a required setting is missing, the JSAPI scene lacks OpenId or WeChat returns an error.
    /// <paramref name="user"/> and <paramref name="httpClient"/> are not used.
    /// </remarks>
    /// <param name="entity">订单实体 / Order entity</param>
    /// <param name="input">渠道特定的下单输入参数；按属性名反射读取字符串属性 Scene（场景，缺省 app）与 OpenId（JSAPI 必填），属性不存在时按缺省处理 / Channel-specific order creation input; the string properties Scene (scene, app by default) and OpenId (required for JSAPI) are read by property name through reflection, and missing properties fall back to the defaults</param>
    /// <param name="user">下单用户信息；本实现不使用 / Purchasing user information; not used by this implementation</param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="WechatPayOptionSetting"/> / Payment option setting; must be a <see cref="WechatPayOptionSetting"/></param>
    /// <returns>订单创建结果，成功时 Token 为调起参数 JSON；失败时携带错误信息 / The order creation result, whose Token is the invocation parameters as JSON on success and which carries the error message on failure</returns>
    public async Task<PaymentChannelCreateOrderResponse> CreateOrderAsync(IGameOrderBase entity, object input, object user, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        var settings = optionSetting as WechatPayOptionSetting;
        if (settings == null)
        {
            return PaymentChannelCreateOrderResponse.Fail("配置类型错误");
        }

        var validationError = ValidateSettings(settings);
        if (!string.IsNullOrEmpty(validationError))
        {
            return PaymentChannelCreateOrderResponse.Fail(validationError);
        }

        // 渠道附加参数（Scene / OpenId）由下单请求携带；Payment.Wechat 不引用 Client.Api DTO，按属性名反射软读取
        var scene = NormalizeScene(ResolveInputString(input, "Scene"));
        var openId = ResolveInputString(input, "OpenId");
        if (scene == SceneJsapi && string.IsNullOrWhiteSpace(openId))
        {
            return PaymentChannelCreateOrderResponse.Fail("JSAPI 支付必须提供 OpenId");
        }

        try
        {
            var client = await WechatTenpayClientFactory.GetClientAsync(settings);
            var attachment = JsonHelper.Serialize(new
            {
                playerId = entity.PlayerId,
                entity.AreaId,
                entity.OrderId,
            }, JsonSerializerOptions.Default);

            if (scene == SceneJsapi)
            {
                var response = await client.ExecuteCreatePayTransactionJsapiAsync(new CreatePayTransactionJsapiRequest
                {
                    OutTradeNumber = entity.OrderId,
                    AppId = settings.WechatPayAppId,
                    Description = $"商品 {entity.Sku}",
                    Attachment = attachment,
                    NotifyUrl = settings.WechatPayNotifyUrl,
                    Amount = new CreatePayTransactionJsapiRequest.Types.Amount { Total = (int)entity.Amount, },
                    Payer = new CreatePayTransactionJsapiRequest.Types.Payer { OpenId = openId!, },
                });
                if (!response.IsSuccessful())
                {
                    LogHelper.Error($"微信支付 JSAPI 下单失败: {response.ErrorMessage}");
                    return PaymentChannelCreateOrderResponse.Fail($"微信支付下单失败: {response.ErrorMessage}");
                }

                var parameters = client.GenerateParametersForJsapiPayRequest(settings.WechatPayAppId, response.PrepayId);
                return BuildSuccess(entity, JsonSerializer.Serialize(parameters));
            }

            if (scene == SceneApp)
            {
                var response = await client.ExecuteCreatePayTransactionAppAsync(new CreatePayTransactionAppRequest
                {
                    OutTradeNumber = entity.OrderId,
                    AppId = settings.WechatPayAppId,
                    Description = $"商品 {entity.Sku}",
                    Attachment = attachment,
                    NotifyUrl = settings.WechatPayNotifyUrl,
                    Amount = new CreatePayTransactionAppRequest.Types.Amount { Total = (int)entity.Amount, },
                });
                if (!response.IsSuccessful())
                {
                    LogHelper.Error($"微信支付 APP 下单失败: {response.ErrorMessage}");
                    return PaymentChannelCreateOrderResponse.Fail($"微信支付下单失败: {response.ErrorMessage}");
                }

                var parameters = client.GenerateParametersForAppPayRequest(settings.WechatPayMerchantId, settings.WechatPayAppId, response.PrepayId);
                return BuildSuccess(entity, JsonSerializer.Serialize(parameters));
            }

            var nativeResponse = await client.ExecuteCreatePayTransactionNativeAsync(new CreatePayTransactionNativeRequest
            {
                OutTradeNumber = entity.OrderId,
                AppId = settings.WechatPayAppId,
                Description = $"商品 {entity.Sku}",
                Attachment = attachment,
                NotifyUrl = settings.WechatPayNotifyUrl,
                Amount = new CreatePayTransactionNativeRequest.Types.Amount { Total = (int)entity.Amount, },
            });
            if (!nativeResponse.IsSuccessful())
            {
                LogHelper.Error($"微信支付 Native 下单失败: {nativeResponse.ErrorMessage}");
                return PaymentChannelCreateOrderResponse.Fail($"微信支付下单失败: {nativeResponse.ErrorMessage}");
            }

            return BuildSuccess(entity, JsonHelper.Serialize(new { codeUrl = nativeResponse.QrcodeUrl, }, JsonSerializerOptions.Default));
        }
        catch (Exception ex)
        {
            LogHelper.Error("微信支付创建订单异常", ex);
            return PaymentChannelCreateOrderResponse.Fail($"微信支付创建订单异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 验证支付回执：不解析通知报文，而是按商户订单号主动查询微信支付订单，交易状态为 SUCCESS 才视为支付成功，其余状态返回携带当前状态的失败结果。
    /// 验证结果中的金额取微信返回的订单金额（分换算为元）。配置类型不匹配或查询异常时同样返回失败结果。
    /// </summary>
    /// <remarks>
    /// Verifies the payment receipt: instead of parsing the notification body, it actively queries the WeChat Pay order by merchant order number; only the trade state SUCCESS counts as a successful payment, and any other state returns a failed result carrying the current state.
    /// The amount in the verification result is the order amount returned by WeChat (cents converted to yuan). A mismatched option setting type or a query exception also returns a failed result.
    /// </remarks>
    /// <param name="entity">订单实体，其订单号作为查询用的商户订单号 / Order entity whose order ID is used as the merchant order number of the query</param>
    /// <param name="transactionData">交易数据；本实现不使用 / Transaction data; not used by this implementation</param>
    /// <param name="httpClient">HTTP客户端；本实现不使用 / HTTP client; not used by this implementation</param>
    /// <param name="optionSetting">支付配置，必须是 <see cref="WechatPayOptionSetting"/> / Payment option setting; must be a <see cref="WechatPayOptionSetting"/></param>
    /// <returns>验证结果；失败时携带错误信息 / The verification result, which carries the error message on failure</returns>
    public async Task<PaymentChannelVerifyReceiptResponse> VerifyReceiptAsync(IGameOrderBase entity, ITransactionData transactionData, HttpClient httpClient, IPaymentOptionSetting optionSetting)
    {
        var settings = optionSetting as WechatPayOptionSetting;
        if (settings == null)
        {
            return PaymentChannelVerifyReceiptResponse.Fail("配置类型错误");
        }

        try
        {
            var client = await WechatTenpayClientFactory.GetClientAsync(settings);
            var response = await client.ExecuteGetPayTransactionByOutTradeNumberAsync(new GetPayTransactionByOutTradeNumberRequest
            {
                MerchantId = settings.WechatPayMerchantId,
                OutTradeNumber = entity.OrderId,
            });
            if (!response.IsSuccessful())
            {
                LogHelper.Error($"微信支付查询订单失败: {response.ErrorMessage}");
                return PaymentChannelVerifyReceiptResponse.Fail($"查询失败: {response.ErrorMessage}");
            }

            // 交易状态：SUCCESS（支付成功）/ NOTPAY（未支付）/ CLOSED（已关闭）/ REFUND（已退款）/ USERPAYING（用户支付中）/ PAYERROR（支付失败）
            if (response.TradeState == "SUCCESS")
            {
                var result = new WechatVerifyReceiptResponse
                {
                    IsSuccess = true,
                    OrderId = entity.OrderId,
                    Sku = entity.Sku,
                    PlayerId = entity.PlayerId,
                    ChannelTransactionId = response.TransactionId ?? string.Empty,
                    MerchantOrderId = entity.OrderId,
                    AccountId = entity.AccountId,
                    Amount = response.Amount?.Total / 100m ?? 0m,
                    Currency = entity.Country,
                    IsSandbox = entity.IsSandbox,
                    OrderStatus = response.TradeState,
                    IdempotencyKey = response.TransactionId ?? entity.OrderId,
                    TransactionId = response.TransactionId ?? string.Empty,
                };
                return PaymentChannelVerifyReceiptResponse.Success(entity, result);
            }

            return PaymentChannelVerifyReceiptResponse.Fail($"订单状态: {response.TradeState}");
        }
        catch (Exception ex)
        {
            LogHelper.Error("微信支付验证订单异常", ex);
            return PaymentChannelVerifyReceiptResponse.Fail($"验证异常: {ex.Message}");
        }
    }

    private static PaymentChannelCreateOrderResponse BuildSuccess(IGameOrderBase entity, string token)
    {
        var output = new WechatCreateOrderResponse
        {
            IsNeedPay = true,
            OrderId = entity.OrderId,
            Sku = entity.Sku,
            PlayerId = entity.PlayerId,
            Token = token,
        };
        return PaymentChannelCreateOrderResponse.Success(entity, output);
    }

    private static string ValidateSettings(WechatPayOptionSetting settings)
    {
        if (string.IsNullOrWhiteSpace(settings.WechatPayMerchantId))
        {
            return "微信支付商户号未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.WechatPayAppId))
        {
            return "微信支付应用 ID 未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.WechatPayApiV3Secret))
        {
            return "微信支付 APIv3 密钥未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.WechatPayCertificateSerialNumber))
        {
            return "微信支付商户证书序列号未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.WechatPayCertificatePrivateKey))
        {
            return "微信支付商户私钥未配置";
        }

        if (string.IsNullOrWhiteSpace(settings.WechatPayNotifyUrl))
        {
            return "微信支付回调通知地址未配置";
        }

        return string.Empty;
    }

    private static string NormalizeScene(string? scene)
    {
        var normalized = scene?.Trim().ToLowerInvariant();
        if (normalized == SceneJsapi || normalized == SceneNative)
        {
            return normalized;
        }

        // 缺省 app：游戏客户端主链路为原生 APP 调起；jsapi 必须显式携带（需 OpenId），native 由 Web 商城显式指定
        return SceneApp;
    }

    /// <summary>
    /// 按属性名反射读取下单输入的字符串属性（Scene / OpenId）：Payment.Wechat 不引用 Client.Api 的请求 DTO，
    /// 避免卫星层反向依赖宿主；属性不存在、值不是字符串或输入为 null 时返回 null，走缺省语义。
    /// </summary>
    /// <remarks>
    /// Reads a string property (Scene or OpenId) of the order creation input by property name through reflection: Payment.Wechat does not reference the request DTOs of Client.Api,
    /// so the satellite layer does not depend on the host; returns null, which means the default applies, when the property is missing, the value is not a string or the input is null.
    /// </remarks>
    /// <param name="input">下单输入对象，可为 null / The order creation input, which may be null</param>
    /// <param name="propertyName">属性名 / Property name</param>
    /// <returns>属性的字符串值；无法读取时为 null / The string value of the property, or null when it cannot be read</returns>
    private static string? ResolveInputString(object? input, string propertyName)
    {
        var property = input?.GetType().GetProperty(propertyName);
        return property?.GetValue(input) as string;
    }
}
