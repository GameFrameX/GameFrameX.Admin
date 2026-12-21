// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using Google.Apis.AndroidPublisher.v3.Data;

namespace GameFrameX.Payment.Google;

/// <summary>
/// Google Play 已作废（退款/取消）交易查询：封装 Android Publisher API 的 purchases.voidedpurchases.list。
/// </summary>
/// <remarks>
/// Voided (refunded or cancelled) purchase queries for Google Play: wraps the purchases.voidedpurchases.list endpoint of the Android Publisher API.
/// </remarks>
public static partial class GooglePlayApiManager
{
    /// <summary>
    /// 查询已作废（退款/取消）交易列表。这是 Google 官方唯一的退款状态查询端点，Google 未提供商家主动退款接口；
    /// 只返回单页结果，不做翻页，须先调用 <see cref="InitializeAsync"/> 完成初始化。
    /// </summary>
    /// <remarks>
    /// Queries the list of voided (refunded or cancelled) purchases. This is the only official refund status endpoint of Google, which offers no merchant-initiated refund API.
    /// Only one page is returned and no paging is performed; <see cref="InitializeAsync"/> must have been called first.
    /// </remarks>
    /// <param name="packageName">应用包名 / Application package name</param>
    /// <param name="startTimeUnixMilliseconds">过滤起始时间（Unix 毫秒，可选）；为 null 时不限起始时间 / Filter start time (Unix milliseconds, optional); no start limit when null</param>
    /// <param name="endTimeUnixMilliseconds">过滤结束时间（Unix 毫秒，可选）；为 null 时不限结束时间 / Filter end time (Unix milliseconds, optional); no end limit when null</param>
    /// <param name="maxResults">单页最大条数，默认 100 / Maximum number of results per page, 100 by default</param>
    /// <returns>已作废交易列表；没有数据时为空列表。接口调用失败时异常直接向上抛出 / The list of voided purchases, or an empty list when there is none. API failures propagate to the caller</returns>
    public static async Task<IList<VoidedPurchase>> GetVoidedPurchasesAsync(string packageName, long? startTimeUnixMilliseconds = null, long? endTimeUnixMilliseconds = null, int maxResults = 100)
    {
        var request = _androidPublisherService.Purchases.Voidedpurchases.List(packageName);
        request.MaxResults = maxResults;
        if (startTimeUnixMilliseconds.HasValue)
        {
            request.StartTime = startTimeUnixMilliseconds.Value;
        }

        if (endTimeUnixMilliseconds.HasValue)
        {
            request.EndTime = endTimeUnixMilliseconds.Value;
        }

        var response = await request.ExecuteAsync();
        return response.VoidedPurchases ?? new List<VoidedPurchase>();
    }
}
