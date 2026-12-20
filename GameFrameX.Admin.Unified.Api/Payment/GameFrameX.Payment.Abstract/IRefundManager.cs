// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Models;

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 渠道退款管理器统一契约。
/// <para>所有支付渠道（Apple / Google / Xsolla / 支付宝）必须提供实现；官方不支持商家主动退款的渠道
/// （Apple：退款由用户发起、App Store 裁决；Google：Android Publisher API 无主动退款端点）
/// 以 <see cref="SupportsProactiveRefund"/> = false 显式声明，调用方据此走统一错误路径，而不是静默缺失。</para>
/// <para>渠道集成层不适用「零引用即删」原则，即使某渠道当前没有调用方，其退款实现同样保留。</para>
/// </summary>
/// <remarks>
/// Unified refund manager contract for payment channels.
/// <para>Every payment channel (Apple / Google / Xsolla / Alipay) must provide an implementation. A channel whose official policy or API does not
/// support merchant-initiated refunds (Apple: refunds are initiated by the user and adjudicated by the App Store; Google: the Android Publisher API
/// has no proactive refund endpoint) declares it explicitly with <see cref="SupportsProactiveRefund"/> = false, so callers take the unified error path instead of a silent gap.</para>
/// <para>The "delete when unreferenced" rule does not apply to the channel integration layer: a refund implementation is kept even when its channel currently has no caller.</para>
/// </remarks>
public interface IRefundManager
{
    /// <summary>
    /// 支付渠道名称（与 <see cref="PaymentChannelAttribute"/> / IPaymentChannelHandler.ChannelName 对齐；路由大小写不敏感）。
    /// </summary>
    /// <remarks>
    /// Gets the payment channel name, aligned with <see cref="PaymentChannelAttribute"/> and <see cref="IPaymentChannelHandler.ChannelName"/>; routing is case-insensitive.
    /// </remarks>
    /// <value>支付渠道名称 / Payment channel name</value>
    string ChannelName { get; }

    /// <summary>
    /// 是否支持商家主动发起退款（xsolla / alipay = true；apple / google = false，官方政策或 API 不支持）。
    /// </summary>
    /// <remarks>
    /// Gets a value indicating whether the channel supports merchant-initiated refunds (true for xsolla and alipay; false for apple and google, whose official policy or API does not support it).
    /// </remarks>
    /// <value>是否支持商家主动发起退款 / Whether merchant-initiated refunds are supported</value>
    bool SupportsProactiveRefund { get; }

    /// <summary>
    /// 发起渠道退款（全额）。不支持主动退款的渠道返回显式失败结果，不抛异常。
    /// </summary>
    /// <remarks>
    /// Initiates a channel refund (full amount). A channel that does not support proactive refunds returns an explicit failure result instead of throwing.
    /// </remarks>
    /// <param name="context">渠道退款入参聚合（渠道交易号、商户订单号、金额、说明、沙箱标记） / Refund input aggregate (channel transaction ID, merchant order number, amount, description and sandbox flag)</param>
    /// <param name="optionSetting">渠道支付配置 / Channel option setting</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>退款发起结果（含渠道原始响应，供审计留档） / The refund initiation result, including the raw channel response for audit records</returns>
    Task<PaymentChannelRefundResponse> RefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient);

    /// <summary>
    /// 查询渠道侧退款状态（归一为 <see cref="RefundChannelStatusEnum"/>）。
    /// </summary>
    /// <remarks>
    /// Queries the refund status on the channel side (normalized to <see cref="RefundChannelStatusEnum"/>).
    /// </remarks>
    /// <param name="context">渠道退款入参聚合 / Refund input aggregate</param>
    /// <param name="optionSetting">渠道支付配置 / Channel option setting</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>退款状态查询结果 / The refund status query result</returns>
    Task<PaymentChannelRefundQueryResponse> QueryRefundAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient);

    /// <summary>
    /// 发送消费信息（Apple 专用：用户申请退款时向 App Store 上报消耗信息辅助裁决；其余渠道返回显式失败结果）。
    /// </summary>
    /// <remarks>
    /// Sends consumption information (Apple only: reports consumption data to the App Store to assist adjudication when the user requests a refund; other channels return an explicit failure result).
    /// </remarks>
    /// <param name="context">渠道退款入参聚合 / Refund input aggregate</param>
    /// <param name="optionSetting">渠道支付配置 / Channel option setting</param>
    /// <param name="httpClient">HTTP 客户端 / HTTP client</param>
    /// <returns>消费信息上报结果 / The consumption information report result</returns>
    Task<PaymentChannelRefundResponse> SendConsumptionInformationAsync(RefundOrderContext context, IPaymentOptionSetting optionSetting, HttpClient httpClient);
}
