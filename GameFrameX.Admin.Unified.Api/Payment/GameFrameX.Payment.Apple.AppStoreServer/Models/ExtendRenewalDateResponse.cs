// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 指示单个续期日期延长是否成功以及相关详细信息的响应。
/// </summary>
/// <remarks>
/// A response that indicates whether an individual renewal-date extension succeeded, and related details.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/extendrenewaldateresponse</para>
/// </remarks>
public class ExtendRenewalDateResponse
{
    /// <summary>
    /// 购买的原始交易标识符。
    /// </summary>
    /// <remarks>
    /// The original transaction identifier of a purchase.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/originaltransactionid</para>
    /// </remarks>
    /// <value>购买的原始交易标识符 / The original transaction identifier of a purchase</value>
    public string OriginalTransactionId { get; set; } = null!;

    /// <summary>
    /// 跨设备的订阅购买事件（包括续期）的唯一标识符。
    /// </summary>
    /// <remarks>
    /// The unique identifier of subscription-purchase events across devices, including renewals.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/weborderlineitemid</para>
    /// </remarks>
    /// <value>跨设备的订阅购买事件（包括续期）的唯一标识符 / The unique identifier of subscription-purchase events across devices, including renewals</value>
    public string WebOrderLineItemId { get; set; } = null!;

    /// <summary>
    /// 指示订阅续期日期延长是否成功的布尔值。
    /// <para>命名豁免：Apple App Store Server API 官方契约字段 <c>success</c>，保留原生命名，不改 IsSuccess。</para>
    /// </summary>
    /// <remarks>
    /// A Boolean value that indicates whether the subscription-renewal-date extension succeeded.
    /// <para>Naming exemption: <c>success</c> is the field name of the official Apple App Store Server API contract, so the native name is kept rather than renamed to IsSuccess.</para>
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/success</para>
    /// </remarks>
    /// <value>指示订阅续期日期延长是否成功的布尔值 / A Boolean value that indicates whether the subscription-renewal-date extension succeeded</value>
    public bool? Success { get; set; }

    /// <summary>
    /// 订阅续期延长后的新订阅过期日期。
    /// </summary>
    /// <remarks>
    /// The new subscription expiration date for a subscription-renewal extension.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/effectivedate</para>
    /// </remarks>
    /// <value>订阅续期延长后的新订阅过期日期 / The new subscription expiration date for a subscription-renewal extension</value>
    public long? EffectiveDate { get; set; }
}
