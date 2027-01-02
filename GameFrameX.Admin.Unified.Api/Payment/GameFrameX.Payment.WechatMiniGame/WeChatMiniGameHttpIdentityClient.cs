using GameFrameX.Core.Logging;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于官方 HTTP 接口的 code2Session 实现：GET /sns/jscode2session。HTTP 状态非成功时返回默认的失败结果；
/// 微信返回错误码时带上错误码与文案；网络异常与非 JSON 响应直接向上抛出。
/// </summary>
/// <remarks>
/// code2Session implementation over the official HTTP API: GET /sns/jscode2session. A non-success HTTP status returns the default failed result,
/// a WeChat error code is reported with its code and message, and network failures and non-JSON responses propagate to the caller.
/// </remarks>
public sealed class WeChatMiniGameHttpIdentityClient : IWeChatMiniGameIdentityClient
{
    private const string DefaultBaseAddress = "https://api.weixin.qq.com";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _baseAddress;

    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <remarks>
    /// Creates the implementation.
    /// </remarks>
    /// <param name="httpClientFactory">HTTP 客户端工厂 / HTTP client factory</param>
    /// <param name="baseAddress">接口基地址（离线测试可指向假服务） / API base address, overridable for offline tests</param>
    public WeChatMiniGameHttpIdentityClient(IHttpClientFactory httpClientFactory, string baseAddress = DefaultBaseAddress)
    {
        _httpClientFactory = httpClientFactory;
        _baseAddress = baseAddress.TrimEnd('/');
    }

    /// <summary>
    /// 用登录 code 换取会话。微信未返回错误码或错误码为 0 时视为成功；否则返回携带错误码与文案的失败结果。
    /// </summary>
    /// <remarks>
    /// Exchanges the login code for a session. A missing WeChat error code or a code of 0 counts as success; otherwise a failed result carrying the error code and message is returned.
    /// </remarks>
    /// <param name="options">该应用与环境的虚拟支付配置 / Virtual payment options of the application and environment</param>
    /// <param name="code">wx.login 返回的 code / Code returned by wx.login</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>会话结果 / The session result</returns>
    public async Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
    {
        using (var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpIdentityClient)))
        {
            // 请求 URL 携带 AppSecret，只能在服务端发起。
            var url = $"{_baseAddress}/sns/jscode2session?appid={Uri.EscapeDataString(options.AppId)}&secret={Uri.EscapeDataString(options.AppSecret)}&js_code={Uri.EscapeDataString(code)}&grant_type=authorization_code";
            var trace = ClientRequestTrace.Current;
            trace?.Step("等待微信 HTTP 响应", $"目标主机={new Uri(_baseAddress).Host}");
            using (var response = await client.GetAsync(url, cancellationToken))
            {
                trace?.Step("读取微信响应", $"HTTP={(int)response.StatusCode} ContentLength={response.Content.Headers.ContentLength} ContentType={response.Content.Headers.ContentType?.MediaType}");
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                // 非 2xx 一律视为失败：默认结果的 Success 为 false、错误码为 0。
                if (!response.IsSuccessStatusCode)
                {
                    return new WeChatMiniGameIdentityResult();
                }

                trace?.Step("解析微信响应", $"响应字符数={body.Length}");
                using (var document = JsonDocument.Parse(body))
                {
                    var root = document.RootElement;
                    // errcode 缺失或为 0 即视为成功。
                    if (root.TryGetProperty(WeChatMiniGameResponseFields.ErrorCode, out var errorCode) && !(errorCode.TryGetInt32(out var codeValue) && codeValue == 0))
                    {
                        return new WeChatMiniGameIdentityResult
                        {
                            Success = false,
                            ErrorCode = errorCode.TryGetInt32(out var value) ? value : 0,
                            ErrorMessage = root.TryGetProperty(WeChatMiniGameResponseFields.ErrorMessage, out var errorMessage) ? errorMessage.GetString() ?? string.Empty : string.Empty
                        };
                    }

                    return new WeChatMiniGameIdentityResult
                    {
                        Success = true,
                        OpenId = root.TryGetProperty(WeChatMiniGameResponseFields.OpenIdentifier, out var openId) ? openId.GetString() ?? string.Empty : string.Empty,
                        SessionKey = root.TryGetProperty(WeChatMiniGameResponseFields.SessionKey, out var sessionKey) ? sessionKey.GetString() ?? string.Empty : string.Empty,
                        UnionId = root.TryGetProperty(WeChatMiniGameResponseFields.UnionIdentifier, out var unionId) ? unionId.GetString() ?? string.Empty : string.Empty
                    };
                }
            }
        }
    }
}