// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 交易历史记录的请求体。
/// </summary>
/// <remarks>
/// The request body for transaction history.
/// </remarks>
public class TransactionHistoryRequest
{
    /// <summary>
    /// 您请求的交易历史记录时间跨度的可选开始日期。如果您指定了两个日期，startDate 必须早于 endDate。要包含在结果中，交易的 purchaseDate 必须等于或大于 startDate。
    /// </summary>
    /// <remarks>
    /// An optional start date of the timespan for the transaction history records you’re requesting. The startDate must precede the endDate if you specify both dates. To be included in results, the transaction’s purchaseDate must be equal to or greater than the startDate.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/startdate</para>
    /// </remarks>
    /// <value>您请求的交易历史记录时间跨度的可选开始日期。如果您指定了两个日期，startDate 必须早于 endDate。要包含在结果中，交易的 purchaseDate 必须等于或大于 startDate / An optional start date of the timespan for the transaction history records you’re requesting. The startDate must precede the endDate if you specify both dates. To be included in results, the transaction’s purchaseDate must be equal to or greater than the startDate</value>
    public long? StartDate { get; set; }

    /// <summary>
    /// 您请求的交易历史记录时间跨度的可选结束日期。如果您指定了两个日期，请选择晚于 startDate 的 endDate。使用未来的 endDate 是有效的。要包含在结果中，交易的 purchaseDate 必须小于 endDate。
    /// </summary>
    /// <remarks>
    /// An optional end date of the timespan for the transaction history records you’re requesting. Choose an endDate that’s later than the startDate if you specify both dates. Using an endDate in the future is valid. To be included in results, the transaction’s purchaseDate must be less than the endDate.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/enddate</para>
    /// </remarks>
    /// <value>您请求的交易历史记录时间跨度的可选结束日期。如果您指定了两个日期，请选择晚于 startDate 的 endDate。使用未来的 endDate 是有效的。要包含在结果中，交易的 purchaseDate 必须小于 endDate / An optional end date of the timespan for the transaction history records you’re requesting. Choose an endDate that’s later than the startDate if you specify both dates. Using an endDate in the future is valid. To be included in results, the transaction’s purchaseDate must be less than the endDate</value>
    public long? EndDate { get; set; }

    /// <summary>
    /// 指示要包含在交易历史记录中的产品标识符的可选过滤器。您的查询可以指定多个 productID。
    /// </summary>
    /// <remarks>
    /// An optional filter that indicates the product identifier to include in the transaction history. Your query may specify more than one productID.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/productid</para>
    /// </remarks>
    /// <value>指示要包含在交易历史记录中的产品标识符的可选过滤器。您的查询可以指定多个 productID / An optional filter that indicates the product identifier to include in the transaction history. Your query may specify more than one productID</value>
    public List<string>? ProductIds { get; set; }

    /// <summary>
    /// 指示要包含在交易历史记录中的产品类型的可选过滤器。您的查询可以指定多个 productType。
    /// </summary>
    /// <remarks>
    /// An optional filter that indicates the product type to include in the transaction history. Your query may specify more than one productType.
    /// </remarks>
    /// <value>指示要包含在交易历史记录中的产品类型的可选过滤器。您的查询可以指定多个 productType / An optional filter that indicates the product type to include in the transaction history. Your query may specify more than one productType</value>
    public List<ProductType>? ProductTypes { get; set; }

    /// <summary>
    /// 交易历史记录的可选排序顺序。响应按最近修改日期对交易记录进行排序。默认值为 ASCENDING，因此您首先收到最早的记录。
    /// </summary>
    /// <remarks>
    /// An optional sort order for the transaction history records. The response sorts the transaction records by their recently modified date. The default value is ASCENDING, so you receive the oldest records first.
    /// </remarks>
    /// <value>交易历史记录的可选排序顺序。响应按最近修改日期对交易记录进行排序。默认值为 ASCENDING，因此您首先收到最早的记录 / An optional sort order for the transaction history records. The response sorts the transaction records by their recently modified date. The default value is ASCENDING, so you receive the oldest records first</value>
    public Order? Sort { get; set; }

    /// <summary>
    /// 指示要包含在交易历史记录中的订阅组标识符的可选过滤器。您的查询可以指定多个 subscriptionGroupIdentifier。
    /// </summary>
    /// <remarks>
    /// An optional filter that indicates the subscription group identifier to include in the transaction history. Your query may specify more than one subscriptionGroupIdentifier.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/subscriptiongroupidentifier</para>
    /// </remarks>
    /// <value>指示要包含在交易历史记录中的订阅组标识符的可选过滤器。您的查询可以指定多个 subscriptionGroupIdentifier / An optional filter that indicates the subscription group identifier to include in the transaction history. Your query may specify more than one subscriptionGroupIdentifier</value>
    public List<string>? SubscriptionGroupIdentifiers { get; set; }

    /// <summary>
    /// 按应用内所有权类型限制交易历史记录的可选过滤器。
    /// </summary>
    /// <remarks>
    /// An optional filter that limits the transaction history by the in-app ownership type.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/inappownershiptype</para>
    /// </remarks>
    /// <value>按应用内所有权类型限制交易历史记录的可选过滤器 / An optional filter that limits the transaction history by the in-app ownership type</value>
    public InAppOwnershipType? InAppOwnershipType { get; set; }

    /// <summary>
    /// 一个可选的布尔值，当值为 true 时，指示响应是否仅包含已撤销的交易；当值为 false 时，指示响应是否仅包含未撤销的交易。默认情况下，请求不包含此参数。
    /// </summary>
    /// <remarks>
    /// An optional Boolean value that indicates whether the response includes only revoked transactions when the value is true, or contains only nonrevoked transactions when the value is false. By default, the request doesn't include this parameter.
    /// </remarks>
    /// <value>一个可选的布尔值，当值为 true 时，指示响应是否仅包含已撤销的交易；当值为 false 时，指示响应是否仅包含未撤销的交易。默认情况下，请求不包含此参数 / An optional Boolean value that indicates whether the response includes only revoked transactions when the value is true, or contains only nonrevoked transactions when the value is false. By default, the request doesn't include this parameter</value>
    public bool? Revoked { get; set; }
}