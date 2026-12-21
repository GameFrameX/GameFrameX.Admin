using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏身份服务：用 code 换取 openid 与 session_key。实现可替换，离线测试用假实现，不触达微信线上接口。
/// </summary>
/// <remarks>
/// WeChat mini-game identity service: exchanges a code for the openid and the session key. The implementation is replaceable, and offline tests use a fake one that never reaches the live WeChat API.
/// </remarks>
public interface IWeChatMiniGameIdentityClient
{
    /// <summary>
    /// 用登录 code 换取会话。
    /// </summary>
    /// <remarks>
    /// Exchanges the login code for a session.
    /// </remarks>
    /// <param name="options">该应用与环境的虚拟支付配置 / Virtual payment options</param>
    /// <param name="code">wx.login 返回的 code / Code returned by wx.login</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>会话结果 / Session result</returns>
    Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken);
}
