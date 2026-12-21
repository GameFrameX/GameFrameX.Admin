// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 包含单个交易的签名交易信息的响应。
/// </summary>
/// <remarks>
/// A response that contains signed transaction information for a single transaction.
/// <para>https://developer.apple.com/documentation/appstoreservernotifications/transactioninforesponse</para>
/// </remarks>
public class TransactionInfoResponse
{
    /// <summary>
    /// Apple 签名的客户应用内购买交易，采用 JSON Web 签名 (JWS) 格式。
    /// </summary>
    /// <remarks>
    /// A customer’s in-app purchase transaction, signed by Apple, in JSON Web Signature (JWS) format.
    /// <para>https://developer.apple.com/documentation/appstoreserverapi/jwstransaction</para>
    /// </remarks>
    /// <value>Apple 签名的客户应用内购买交易，采用 JSON Web 签名 (JWS) 格式 / A customer’s in-app purchase transaction, signed by Apple, in JSON Web Signature (JWS) format</value>
    public string? SignedTransactionInfo { get; set; }
}