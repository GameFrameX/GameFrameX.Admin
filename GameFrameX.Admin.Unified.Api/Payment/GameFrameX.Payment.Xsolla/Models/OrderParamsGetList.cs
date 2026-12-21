// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract;

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 订单列表查询参数。
/// </summary>
/// <remarks>
/// Xsolla order list query parameters.
/// </remarks>
public sealed class OrderParamsGetList : IOrderParamsGetList
{
    /// <summary>
    /// 开始时间，按订单创建时间过滤。
    /// </summary>
    /// <remarks>
    /// Gets or sets the start time of the query range, filtering by order creation time.
    /// </remarks>
    /// <value>开始时间 / Start time</value>
    public DateTime StartTime { get; set; }

    /// <summary>
    /// 结束时间，按订单创建时间过滤。
    /// </summary>
    /// <remarks>
    /// Gets or sets the end time of the query range, filtering by order creation time.
    /// </remarks>
    /// <value>结束时间 / End time</value>
    public DateTime EndTime { get; set; }

    /// <summary>
    /// 偏移量。
    /// </summary>
    /// <remarks>
    /// Gets or sets the paging offset.
    /// </remarks>
    /// <value>偏移量 / Paging offset</value>
    public int Offset { get; set; }

    /// <summary>
    /// 每页限制数量，默认 10。
    /// </summary>
    /// <remarks>
    /// Gets or sets the maximum number of records per page; defaults to 10.
    /// </remarks>
    /// <value>每页记录数上限 / Maximum number of records per page</value>
    public int Limit { get; set; } = 10;
}