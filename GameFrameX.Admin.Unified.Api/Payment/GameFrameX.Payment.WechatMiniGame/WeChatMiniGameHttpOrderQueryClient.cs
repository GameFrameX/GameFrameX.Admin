using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 基于官方 HTTP 接口的 pay_v2.queryOrder 实现：先取 access_token，再按用户登录态签名与 pay_sig 发起查询。
/// 微信返回错误码时给出失败结果；网络异常与非 JSON 响应直接向上抛出。
/// </summary>
/// <remarks>
/// pay_v2.queryOrder implementation over the official HTTP API: it first obtains an access token and then queries with the user login signature and pay_sig.
/// A WeChat error code yields a failed result; network failures and non-JSON responses propagate to the caller.
/// </remarks>
public sealed class WeChatMiniGameHttpOrderQueryClient : IWeChatMiniGameOrderQueryClient
{
    private const string DefaultBaseAddress = "https://api.weixin.qq.com";
    private const string QueryUri = "/wxa/game/queryorderinfo";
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
    public WeChatMiniGameHttpOrderQueryClient(IHttpClientFactory httpClientFactory, string baseAddress = DefaultBaseAddress)
    {
        _httpClientFactory = httpClientFactory;
        _baseAddress = baseAddress.TrimEnd('/');
    }

    /// <summary>
    /// 查询一笔道具直购订单的支付与发货事实。access_token 获取失败或微信返回错误码时返回失败结果；
    /// 微信返回的外部订单号与查询的不一致时同样视为失败。
    /// </summary>
    /// <remarks>
    /// Queries the payment and delivery facts of one goods order. A failed access token request or a WeChat error code returns a failed result;
    /// the result is also treated as failed when the external order number returned by WeChat differs from the queried one.
    /// </remarks>
    /// <param name="options">该应用与环境的虚拟支付配置 / Virtual payment options of the application and environment</param>
    /// <param name="session">玩家会话，提供 openid 与用于签名的 session_key / Player session supplying the openid and the session key used for signing</param>
    /// <param name="outTradeNo">外部订单号 / External order number</param>
    /// <param name="cancellationToken">取消令牌 / Cancellation token</param>
    /// <returns>订单事实；失败时携带微信错误码与文案 / The order facts, carrying the WeChat error code and message on failure</returns>
    public async Task<WeChatMiniGameOrderQueryResult> QueryAsync(WeChatMiniGameOptions options, WeChatMiniGameSession session, string outTradeNo,
        CancellationToken cancellationToken)
    {
        var accessToken = await GetAccessTokenAsync(options, cancellationToken);
        if (string.IsNullOrEmpty(accessToken))
        {
            return new WeChatMiniGameOrderQueryResult { Success = false, ErrorCode = -1, ErrorMessage = "access_token 获取失败" };
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // 请求体字段固定：env 沙盒为 1、正式为 0，biz_id 固定为 2。
        var body = JsonHelper.Serialize(new
        {
            openid = session.OpenId, ts = timestamp,
            env = options.Environment == "sandbox" ? 1 : 0, out_trade_no = outTradeNo, offer_id = options.OfferId, zone_id = options.ZoneId, biz_id = 2
        }, JsonSerializerOptions.Default);
        // 用户登录态签名与 pay_sig 都基于同一串请求体原文，发送时不得重新序列化。
        var signature = WeChatMiniGameSignature.ComputeClientSignature(session.SessionKey, body);
        var paySig = WeChatMiniGameSignature.ComputePaySig(options.AppKey, QueryUri, body);
        var url = $"{_baseAddress}{QueryUri}?access_token={Uri.EscapeDataString(accessToken)}&signature={Uri.EscapeDataString(signature)}"
                  + $"&sig_method=hmac_sha256&pay_sig={Uri.EscapeDataString(paySig)}";
        using (var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpOrderQueryClient)))
        {
            using (var request = new HttpRequestMessage(HttpMethod.Post, url)
                   {
                       Content = new StringContent(body, Encoding.UTF8, new MediaTypeHeaderValue("application/json"))
                   })
            {
                using (var response = await client.SendAsync(request, cancellationToken))
                {
                    var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                    using (var document = JsonDocument.Parse(responseBody))
                    {
                        var root = document.RootElement;
                        var errorCode = root.TryGetProperty(WeChatMiniGameResponseFields.ErrorCode, out var error) && error.TryGetInt32(out var code) ? code : -1;
                        if (!response.IsSuccessStatusCode || errorCode != 0)
                        {
                            return new WeChatMiniGameOrderQueryResult
                            {
                                Success = false,
                                ErrorCode = errorCode,
                                ErrorMessage = root.TryGetProperty(WeChatMiniGameResponseFields.ErrorMessage, out var message) ? message.GetString() ?? string.Empty : string.Empty
                            };
                        }

                        return new WeChatMiniGameOrderQueryResult
                        {
                            // 微信返回的外部订单号必须与查询的一致，否则不视为取得了订单事实。
                            Success = root.TryGetProperty(WeChatMiniGameResponseFields.ExternalTradeNumber, out var orderId) && orderId.GetString() == outTradeNo,
                            ProductId = root.TryGetProperty(WeChatMiniGameResponseFields.ProductIdentifier, out var product) ? product.GetString() ?? string.Empty : string.Empty,
                            PayState = root.TryGetProperty(WeChatMiniGameResponseFields.PayState, out var payState) && payState.TryGetInt32(out var pay) ? pay : 0,
                            DeliverState = root.TryGetProperty(WeChatMiniGameResponseFields.DeliverState, out var deliverState) && deliverState.TryGetInt32(out var deliver) ? deliver : 0,
                            TransactionId = root.TryGetProperty(WeChatMiniGameResponseFields.TransactionIdentifier, out var transactionId) ? transactionId.GetString() ?? string.Empty : string.Empty,
                            MchOrderNo = root.TryGetProperty(WeChatMiniGameResponseFields.MerchantOrderNumber, out var mchOrderNo) ? mchOrderNo.GetString() ?? string.Empty : string.Empty,
                            PayFinishTime = root.TryGetProperty(WeChatMiniGameResponseFields.PayFinishTime, out var finishTime) && finishTime.TryGetInt64(out var finish) ? finish : 0
                        };
                    }
                }
            }
        }
    }

    private async Task<string> GetAccessTokenAsync(WeChatMiniGameOptions options, CancellationToken cancellationToken)
    {
        using (var client = _httpClientFactory.CreateClient(nameof(WeChatMiniGameHttpOrderQueryClient)))
        {
            var url = $"{_baseAddress}/cgi-bin/token?grant_type=client_credential&appid={Uri.EscapeDataString(options.AppId)}&secret={Uri.EscapeDataString(options.AppSecret)}";
            using (var response = await client.GetAsync(url, cancellationToken))
            {
                if (!response.IsSuccessStatusCode)
                {
                    return string.Empty;
                }

                using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken)))
                {
                    return document.RootElement.TryGetProperty(WeChatMiniGameResponseFields.AccessToken, out var token) ? token.GetString() ?? string.Empty : string.Empty;
                }
            }
        }
    }
}