using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Business;
using GameFrameX.Foundation.Logger;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Abstract.Models;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment;

/// <summary>
/// 渠道退款路由服务：按订单支付渠道解析 <see cref="IRefundManager"/> 与主库支付配置，执行渠道侧退款。
/// <para>渠道退款必须先于本地账本扣除（<c>GamePlayerOrderFulfillmentService.RefundAsync</c>）成功执行：
/// 渠道失败 / 渠道不支持主动退款 / 渠道配置缺失时抛 <see cref="BusinessError"/>（错误码进 PaymentErrorCode 段 704），本地账本不动。</para>
/// <para>渠道配置来源：主库 GamePaymentConfigEntity 中对应支付渠道的基础分包配置，
/// IsSandbox 与订单匹配者优先；ConfigJson 经 <see cref="PaymentChannelRegistry"/> 反序列化为渠道 Option 类型。</para>
/// </summary>
public class GamePlayerOrderChannelRefundService
{
    private readonly IReadOnlyDictionary<string, IRefundManager> _refundManagers;
    private readonly ISqlSugarClient _db;
    private readonly IHttpClientFactory _httpClientFactory;

    public GamePlayerOrderChannelRefundService(IEnumerable<IRefundManager> refundManagers, ISqlSugarClient db, IHttpClientFactory httpClientFactory)
    {
        _refundManagers = refundManagers.ToDictionary(m => m.ChannelName, m => m, StringComparer.OrdinalIgnoreCase);
        _db = db;
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// 执行渠道退款（全额）。订单已支付（非 Unpaid）时必须先于本地账本扣除调用。
    /// </summary>
    /// <param name="order">订单实体（PayChannel / ProviderTransactionId / Amount / IsSandbox 等路由与上下文来源）</param>
    /// <param name="reason">退款原因（管理员填写，透传渠道描述字段并落账本 FailureReason）</param>
    /// <exception cref="BusinessException">渠道未注册（PayChannelNotSupported）/ 配置缺失（RefundConfigMissing）/ 不支持主动退款（RefundNotSupported）/ 渠道返回失败（RefundChannelFailed）</exception>
    public async Task RefundByOrderAsync(GamePlayerOrderEntity order, string reason)
    {
        var channel = NormalizeChannel(order.PayChannel);
        var refundManager = RequireRefundManager(channel);

        if (!refundManager.SupportsProactiveRefund)
        {
            throw BusinessError.Oh(PaymentErrorCode.RefundNotSupported);
        }

        var optionSetting = ResolveOptionSetting(channel, order);
        if (optionSetting == null)
        {
            throw BusinessError.Oh(PaymentErrorCode.RefundConfigMissing);
        }

        var context = BuildContext(channel, order, reason);
        var result = await refundManager.RefundAsync(context, optionSetting, _httpClientFactory.CreateClient());
        if (!result.IsSuccess)
        {
            throw BusinessError.Oh(PaymentErrorCode.RefundChannelFailed);
        }
    }

    /// <summary>
    /// 查询渠道侧退款状态（按订单渠道路由，供管理员核对渠道退款进展）。
    /// </summary>
    public async Task<PaymentChannelRefundQueryResponse> QueryByOrderAsync(GamePlayerOrderEntity order)
    {
        var channel = NormalizeChannel(order.PayChannel);
        var refundManager = RequireRefundManager(channel);

        var optionSetting = ResolveOptionSetting(channel, order);
        if (optionSetting == null)
        {
            throw BusinessError.Oh(PaymentErrorCode.RefundConfigMissing);
        }

        var context = BuildContext(channel, order, string.Empty);
        return await refundManager.QueryRefundAsync(context, optionSetting, _httpClientFactory.CreateClient());
    }

    /// <summary>已接入支付但没有退款适配器的渠道，先于订单配置返回能力不足。</summary>
    private IRefundManager RequireRefundManager(string channel)
    {
        if (_refundManagers.TryGetValue(channel, out var manager))
        {
            return manager;
        }

        // 渠道注册表按已加载程序集建立。微信没有管理器，能力判定不应依赖主机加载顺序。
        var code = channel == "wechat" || PaymentChannelRegistry.TryGet(channel, out _)
            ? PaymentErrorCode.RefundNotSupported
            : PaymentErrorCode.PayChannelNotSupported;
        throw BusinessError.Oh(code);
    }

    /// <summary>
    /// 只使用原单绑定的商户版本和支付环境。
    /// </summary>
    private static string NormalizeChannel(string? channel)
    {
        return channel?.Trim().ToLowerInvariant() switch
        {
            "100" => "apple",
            "7" => "google",
            "66" => "amazon",
            var name => name ?? string.Empty
        };
    }

    private IPaymentOptionSetting? ResolveOptionSetting(string channel, GamePlayerOrderEntity order)
    {
        var isSandbox = order.IsSandbox ?? false;
        if (order.PaymentConfigVersionId is not > 0 || order.IsSandbox == null)
        {
            return null;
        }

        var best = _db.Queryable<GamePaymentConfigVersionEntity>().First(u => u.Id == order.PaymentConfigVersionId &&
                                                                              u.ApplicationId == order.ApplicationId && u.PackageId == order.EffectivePackageId && u.RevokedTime == null && u.IsDeleted == false &&
                                                                              u.PayChannel == channel && u.IsSandbox == isSandbox);
        if (best == null)
        {
            return null;
        }

        var optionType = PaymentChannelRegistry.GetOptionType(channel);
        if (optionType == null)
        {
            return null;
        }

        try
        {
            var plain = PaymentConfigCrypto.DecryptConfigJson(channel, best.ConfigJson);
            if (PaymentVersions.Fingerprint(channel, plain) != best.MerchantFingerprint)
            {
                return null;
            }

            return JsonHelper.Deserialize(plain, optionType, JsonSerializerOptionsProvider.PlainCaseInsensitive) as IPaymentOptionSetting;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or System.Security.Cryptography.CryptographicException)
        {
            LogHelper.Error($"渠道原单凭据不可用 - channel:{channel}, type:{ex.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// 构造渠道退款上下文：渠道交易号按渠道挑选（Apple 优先 originalTransactionId，其余用 ProviderTransactionId）。
    /// </summary>
    private static RefundOrderContext BuildContext(string channel, GamePlayerOrderEntity order, string reason)
    {
        var transactionId = order.ProviderTransactionId ?? string.Empty;
        if (string.Equals(channel, "apple", StringComparison.Ordinal))
        {
            var appleTransactionId = string.IsNullOrWhiteSpace(order.AppleOriginalTransactionId) ? order.AppleTransactionId : order.AppleOriginalTransactionId;
            transactionId = string.IsNullOrWhiteSpace(appleTransactionId) ? transactionId : appleTransactionId;
        }

        return new RefundOrderContext
        {
            TransactionId = transactionId,
            OutTradeNo = string.IsNullOrWhiteSpace(order.OrderId) ? order.Id.ToString() : order.OrderId,
            Amount = order.Amount,
            Currency = order.Currency ?? string.Empty,
            Description = string.IsNullOrWhiteSpace(reason) ? "管理后台发起退款" : reason,
            IsSandbox = order.IsSandbox ?? false
        };
    }
}