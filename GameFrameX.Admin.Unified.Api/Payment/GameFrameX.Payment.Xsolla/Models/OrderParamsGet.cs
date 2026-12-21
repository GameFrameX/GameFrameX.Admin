// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 订单查询参数。
/// </summary>
/// <remarks>
/// Xsolla order query parameters.
/// </remarks>
public sealed class OrderParamsGet : IOrderParamsGet
{
    /// <summary>
    /// 订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the order number.
    /// </remarks>
    /// <value>订单号 / Order number</value>
    public string OrderId { get; set; } = null!;

    /// <summary>
    /// 支付令牌，查询订单详情时直接作为 Basic 凭证使用。
    /// </summary>
    /// <remarks>
    /// Gets or sets the payment token, used directly as the Basic credential when the order details are queried.
    /// </remarks>
    /// <value>支付令牌 / Payment token</value>
    public string Token { get; set; } = null!;
}