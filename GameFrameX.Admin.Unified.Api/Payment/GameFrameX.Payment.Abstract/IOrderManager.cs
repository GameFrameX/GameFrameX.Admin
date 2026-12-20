// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道订单查询契约：按订单号查询订单详情，或按时间范围分页查询渠道侧的订单列表。
/// </summary>
/// <remarks>
/// Order query contract of a payment channel: queries a single order by its order number, or lists the channel-side orders by time range with paging.
/// </remarks>
public interface IOrderManager
{
    /// <summary>
    /// 异步获取指定订单的详细信息
    /// </summary>
    /// <remarks>
    /// Asynchronously gets the details of the specified order.
    /// </remarks>
    /// <param name="httpClient">HTTP客户端实例 / HTTP client instance</param>
    /// <param name="orderParamsGet">订单查询参数 / Order query parameters</param>
    /// <param name="optionSetting">支付选项设置 / Payment option setting</param>
    /// <returns>渠道返回的订单详细信息 JSON 字符串 / The JSON string of the order details returned by the channel</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="orderParamsGet"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="orderParamsGet"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当查询参数或支付配置不是该渠道的具体类型时抛出 / Thrown when the query parameters or the option setting are not the concrete types of the channel</exception>
    Task<string> GetAsync(HttpClient httpClient, IOrderParamsGet orderParamsGet, IPaymentOptionSetting optionSetting);

    /// <summary>
    /// 异步获取指定时间范围内的订单列表
    /// </summary>
    /// <remarks>
    /// Asynchronously gets the order list within the specified time range.
    /// </remarks>
    /// <param name="httpClient">HTTP客户端实例 / HTTP client instance</param>
    /// <param name="orderParamsGetList">订单列表查询参数 / Order list query parameters</param>
    /// <param name="optionSetting">支付选项设置 / Payment option setting</param>
    /// <returns>渠道返回的订单列表 JSON 字符串 / The JSON string of the order list returned by the channel</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="orderParamsGetList"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="orderParamsGetList"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当列表查询参数或支付配置不是该渠道的具体类型时抛出 / Thrown when the list query parameters or the option setting are not the concrete types of the channel</exception>
    Task<string> GetListAsync(HttpClient httpClient, IOrderParamsGetList orderParamsGetList, IPaymentOptionSetting optionSetting);
}