// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 退款交易的原因。
/// </summary>
/// <remarks>
/// The reason for a refunded transaction.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/revocationreason</para>
/// </remarks>
public enum RevocationReason
{
    /// <summary>
    /// App Store 代表客户出于其他原因（例如意外购买）退款了交易。
    /// </summary>
    /// <remarks>
    /// The App Store refunded the transaction on behalf of the customer for other reasons, for example, an accidental purchase.
    /// </remarks>
    REFUNDED_FOR_OTHER_REASON = 0,

    /// <summary>
    /// 由于您的应用内存在实际或感知到的问题，App Store 代表客户退款了交易。
    /// </summary>
    /// <remarks>
    /// The App Store refunded the transaction on behalf of the customer due to an actual or perceived issue within your app.
    /// </remarks>
    REFUNDED_DUE_TO_ISSUE = 1,
}