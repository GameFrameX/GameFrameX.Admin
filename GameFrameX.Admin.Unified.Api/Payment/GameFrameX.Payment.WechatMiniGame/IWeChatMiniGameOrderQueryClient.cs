using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 虚拟支付订单查询服务：pay_v2.queryOrder。实现可替换，离线测试用假实现。
/// </summary>
/// <remarks>
/// Virtual payment order query service (pay_v2.queryOrder). The implementation is replaceable, and offline tests use a fake one.
/// </remarks>
public interface IWeChatMiniGameOrderQueryClient
{
    /// <summary>
    /// 查询一笔道具直购订单的支付与发货事实。
    /// </summary>
    /// <remarks>
    /// Queries the payment and delivery facts of one goods order.
    /// </remarks>
    /// <param name="options">该应用与环境的虚拟支付配置 / Virtual payment options</param>
    /// <param name="session">玩家会话，提供 openid 与用于签名的 session_key / Player session supplying the openid and the session key used for signing</param>
    /// <param name="outTradeNo">外部订单号 / External order number</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>订单事实 / Order facts</returns>
    Task<WeChatMiniGameOrderQueryResult> QueryAsync(WeChatMiniGameOptions options, WeChatMiniGameSession session, string outTradeNo, CancellationToken cancellationToken);
}
