using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GameFrameX.Payment.Abstractions;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于官方 HTTP 接口的 code2Session 实现：GET /sns/jscode2session。
/// </summary>
public sealed class WeChatMiniGameHttpIdentityClient : IWeChatMiniGameIdentityClient
{
    private const string DefaultBaseAddress = "https://api.weixin.qq.com";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _baseAddress;

    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂 / HTTP client factory</param>
    /// <param name="baseAddress">接口基地址（离线测试可指向假服务）/ API base address, overridable for offline tests</param>
    public WeChatMiniGameHttpIdentityClient(IHttpClientFactory httpClientFactory, string baseAddress = DefaultBaseAddress)
    {
        _httpClientFactory = httpClientFactory;
        _baseAddress = baseAddress.TrimEnd('/');
    }

    /// <inheritdoc />
    public async Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpIdentityClient));
        var url = $"{_baseAddress}/sns/jscode2session?appid={Uri.EscapeDataString(options.AppId)}&secret={Uri.EscapeDataString(options.AppSecret)}&js_code={Uri.EscapeDataString(code)}&grant_type=authorization_code";
        using var response = await client.GetAsync(url, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode) return new WeChatMiniGameIdentityResult();
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.TryGetProperty("errcode", out var errorCode) && !(errorCode.TryGetInt32(out var codeValue) && codeValue == 0))
        {
            return new WeChatMiniGameIdentityResult
            {
                Success = false,
                ErrorCode = errorCode.TryGetInt32(out var value) ? value : 0,
                ErrorMessage = root.TryGetProperty("errmsg", out var errorMessage) ? errorMessage.GetString() ?? string.Empty : string.Empty,
            };
        }

        return new WeChatMiniGameIdentityResult
        {
            Success = true,
            OpenId = root.TryGetProperty("openid", out var openId) ? openId.GetString() ?? string.Empty : string.Empty,
            SessionKey = root.TryGetProperty("session_key", out var sessionKey) ? sessionKey.GetString() ?? string.Empty : string.Empty,
            UnionId = root.TryGetProperty("unionid", out var unionId) ? unionId.GetString() ?? string.Empty : string.Empty,
        };
    }
}
