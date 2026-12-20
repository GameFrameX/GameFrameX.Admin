// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Abstract.Interface;

/// <summary>
/// 渠道交易数据契约（标记接口）。各渠道实现类承载自己的回执或交易凭证，验票时传给
/// <see cref="IPaymentChannelHandler.VerifyReceiptAsync"/>，由处理器按渠道具体类型读取。
/// </summary>
/// <remarks>
/// Channel transaction data contract (marker interface). Each channel implementation carries its own receipt or transaction credentials and is passed to
/// <see cref="IPaymentChannelHandler.VerifyReceiptAsync"/> for receipt verification, where the handler reads it as its concrete channel type.
/// </remarks>
public interface ITransactionData
{
}