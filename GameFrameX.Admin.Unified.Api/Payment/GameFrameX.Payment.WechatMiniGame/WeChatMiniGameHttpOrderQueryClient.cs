using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于官方 HTTP 接口的 pay_v2.queryOrder 实现：先取 access_token，再按用户登录态签名与 pay_sig 发起查询。
/// </summary>
public sealed class WeChatMiniGameHttpOrderQueryClient : IWeChatMiniGameOrderQueryClient
{
    private const string DefaultBaseAddress = "https://api.weixin.qq.com";
    private const string QueryUri = "/wxa/game/queryorderinfo";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _baseAddress;


    /// <summary>
    /// 创建实现。
    /// </summary>
    /// <param name="httpClientFactory">HTTP 客户端工厂 / HTTP client factory</param>
    /// <param name="baseAddress">接口基地址（离线测试可指向假服务）/ API base address, overridable for offline tests</param>
    public WeChatMiniGameHttpOrderQueryClient(IHttpClientFactory httpClientFactory, string baseAddress = DefaultBaseAddress)
    {
        _httpClientFactory = httpClientFactory;
        _baseAddress = baseAddress.TrimEnd('/');
    }

    /// <inheritdoc />
    public async Task<WeChatMiniGameOrderQueryResult> QueryAsync(WeChatMiniGameOptions options, WeChatMiniGameSession session, string outTradeNo,
        CancellationToken cancellationToken)
    {
        var accessToken = await GetAccessTokenAsync(options, cancellationToken);
        if (string.IsNullOrEmpty(accessToken))
        {
            return new WeChatMiniGameOrderQueryResult { Success = false, ErrorCode = -1, ErrorMessage = "access_token 获取失败" };
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var body = JsonHelper.Serialize(new { openid = session.OpenId, ts = timestamp,
            env = options.Environment == "sandbox" ? 1 : 0, out_trade_no = outTradeNo, offer_id = options.OfferId, zone_id = options.ZoneId, biz_id = 2 }, JsonSerializerOptions.Default);
        var signature = WeChatMiniGameSignature.ComputeClientSignature(session.SessionKey, body);
        var paySig = WeChatMiniGameSignature.ComputePaySig(options.AppKey, QueryUri, body);
        var url = $"{_baseAddress}{QueryUri}?access_token={Uri.EscapeDataString(accessToken)}&signature={Uri.EscapeDataString(signature)}"
                  + $"&sig_method=hmac_sha256&pay_sig={Uri.EscapeDataString(paySig)}";
        using var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpOrderQueryClient));
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        using var response = await client.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;
        var errorCode = root.TryGetProperty("errcode", out var error) && error.TryGetInt32(out var code) ? code : -1;
        if (!response.IsSuccessStatusCode || errorCode != 0)
        {
            return new WeChatMiniGameOrderQueryResult
            {
                Success = false,
                ErrorCode = errorCode,
                ErrorMessage = root.TryGetProperty("errmsg", out var message) ? message.GetString() ?? string.Empty : string.Empty,
            };
        }

        return new WeChatMiniGameOrderQueryResult
        {
            Success = root.TryGetProperty("out_trade_no", out var orderId) && orderId.GetString() == outTradeNo,
            ProductId = root.TryGetProperty("product_id", out var product) ? product.GetString() ?? string.Empty : string.Empty,
            PayState = root.TryGetProperty("pay_state", out var payState) && payState.TryGetInt32(out var pay) ? pay : 0,
            DeliverState = root.TryGetProperty("deliver_state", out var deliverState) && deliverState.TryGetInt32(out var deliver) ? deliver : 0,
            TransactionId = root.TryGetProperty("transaction_id", out var transactionId) ? transactionId.GetString() ?? string.Empty : string.Empty,
            MchOrderNo = root.TryGetProperty("mch_order_no", out var mchOrderNo) ? mchOrderNo.GetString() ?? string.Empty : string.Empty,
            PayFinishTime = root.TryGetProperty("pay_finish_time", out var finishTime) && finishTime.TryGetInt64(out var finish) ? finish : 0,
        };
    }

    private async Task<string> GetAccessTokenAsync(WeChatMiniGameOptions options, CancellationToken cancellationToken)
    {
        using var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpOrderQueryClient));
        var url = $"{_baseAddress}/cgi-bin/token?grant_type=client_credential&appid={Uri.EscapeDataString(options.AppId)}&secret={Uri.EscapeDataString(options.AppSecret)}";
        using var response = await client.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode) return string.Empty;
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.TryGetProperty("access_token", out var token) ? token.GetString() ?? string.Empty : string.Empty;
    }
}
