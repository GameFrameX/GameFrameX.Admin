// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text.Json;
using System.Globalization;
using System.Text;
using GameFrameX.Foundation.Json;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Xsolla.Models;
using GameFrameX.Payment.Xsolla.Option;

namespace GameFrameX.Payment.Xsolla.Order;

/// <summary>
/// Xsolla 订单管理器：创建支付令牌订单，并按订单号或时间范围查询渠道侧订单。
/// </summary>
/// <remarks>
/// Xsolla order manager: creates payment token orders and queries channel-side orders by order number or by time range.
/// <para>All requests go to the store.xsolla.com production endpoints; the sandbox flag only affects order creation.</para>
/// </remarks>
public class OrderManager : IOrderManager
{
    private static readonly JsonSerializerOptions ProtocolOptions = JsonHelper.CreateDefaultOptions();

    static OrderManager()
    {
        ProtocolOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        ProtocolOptions.MakeReadOnly(true);
    }

    /// <summary>
    /// 解析创建订单接口返回的 JSON。
    /// </summary>
    /// <remarks>
    /// Parses the JSON returned by the create order API.
    /// </remarks>
    /// <param name="json">渠道返回的响应正文 / The response body returned by the channel</param>
    /// <returns>支付令牌与 Xsolla 订单 ID / The payment token and the Xsolla order ID</returns>
    /// <exception cref="JsonException">当 JSON 无法反序列化或内容为 null 时抛出 / Thrown when the JSON cannot be deserialized or is null</exception>
    public static OrderParamsCreateResponse ParseCreateResponse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonHelper.DeserializeFromUtf8Bytes<OrderParamsCreateResponse>(Encoding.UTF8.GetBytes(json), ProtocolOptions) ?? throw new JsonException("Empty Xsolla order response.");
    }

    /// <summary>
    /// 创建订单时的购买信息。
    /// </summary>
    /// <remarks>
    /// Purchase information for order creation.
    /// </remarks>
    public class OrderParamsCreatePurchase
    {
        /// <summary>
        /// 获取或设置购买的商品列表。
        /// </summary>
        /// <remarks>
        /// Gets or sets the list of purchased items.
        /// </remarks>
        /// <value>购买的商品列表 / List of purchased items</value>
        public List<OrderParamsCreateItem> Items { get; set; } = new();
    }

    /// <summary>
    /// 创建订单时的订单设置。
    /// </summary>
    /// <remarks>
    /// Order settings for order creation.
    /// </remarks>
    public class OrderParamsCreateSettings
    {
        /// <summary>
        /// 获取或设置展示与支付的货币代码。
        /// </summary>
        /// <remarks>
        /// Gets or sets the currency code used for display and payment.
        /// <para>Supported currencies: https://developers.xsolla.com/zh/doc/pay-station/references/supported-currencies/</para>
        /// </remarks>
        /// <value>展示的货币 / Display currency</value>
        public string Currency { get; set; } = null!;

        /// <summary>
        /// 获取或设置外部订单 ID，即游戏侧的订单号。
        /// </summary>
        /// <remarks>
        /// Gets or sets the external order ID, which is the order number on the game side.
        /// </remarks>
        /// <value>外部订单 ID / External order ID</value>
        public string ExternalId { get; set; } = null!;

        /// <summary>
        /// 获取或设置收据语言。
        /// </summary>
        /// <remarks>
        /// Gets or sets the receipt language.
        /// <para>Supported localizations: https://developers.xsolla.com/zh/doc/pay-station/features/localization/</para>
        /// </remarks>
        /// <value>收据语言 / Receipt language</value>
        public string Language { get; set; } = null!;
    }

    /// <summary>
    /// 创建订单时的用户邮箱。
    /// </summary>
    /// <remarks>
    /// User email for order creation.
    /// </remarks>
    public sealed class OrderParamsCreateEmail
    {
        /// <summary>
        /// 获取或设置邮箱地址。
        /// </summary>
        /// <remarks>
        /// Gets or sets the email address.
        /// </remarks>
        /// <value>邮箱地址 / Email address</value>
        public string Value { get; set; } = null!;
    }

    /// <summary>
    /// 创建订单时的用户 ID。
    /// </summary>
    /// <remarks>
    /// User ID for order creation.
    /// </remarks>
    public sealed class OrderParamsCreateId
    {
        /// <summary>
        /// 获取或设置用户 ID 值。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user ID value.
        /// </remarks>
        /// <value>用户 ID 值 / User ID value</value>
        public string Value { get; set; } = null!;
    }

    /// <summary>
    /// 创建订单时的用户信息。
    /// </summary>
    /// <remarks>
    /// User information for order creation.
    /// </remarks>
    public sealed class OrderParamsCreateUser
    {
        /// <summary>
        /// 获取或设置用户 ID。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user ID.
        /// </remarks>
        /// <value>用户 ID / User ID</value>
        public OrderParamsCreateId Id { get; set; } = new();

        /// <summary>
        /// 获取或设置用户邮箱。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user email.
        /// </remarks>
        /// <value>用户邮箱 / User email</value>
        public OrderParamsCreateEmail Email { get; set; } = new();
    }

    /// <summary>
    /// 创建支付令牌订单的请求参数。
    /// </summary>
    /// <remarks>
    /// Request parameters for creating a payment token order.
    /// </remarks>
    public sealed class OrderParamsCreate
    {
        /// <summary>
        /// 获取或设置购买信息。
        /// </summary>
        /// <remarks>
        /// Gets or sets the purchase information.
        /// </remarks>
        /// <value>购买信息 / Purchase information</value>
        public OrderParamsCreatePurchase Purchase { get; set; } = new();

        /// <summary>
        /// 获取或设置订单设置。
        /// </summary>
        /// <remarks>
        /// Gets or sets the order settings.
        /// </remarks>
        /// <value>订单设置 / Order settings</value>
        public OrderParamsCreateSettings Settings { get; set; } = new();

        /// <summary>
        /// 获取或设置用户信息。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user information.
        /// </remarks>
        /// <value>用户信息 / User information</value>
        public OrderParamsCreateUser User { get; set; } = new();

        /// <summary>
        /// 获取或设置是否使用沙盒环境。
        /// </summary>
        /// <remarks>
        /// Gets or sets a value indicating whether the sandbox environment is used.
        /// </remarks>
        /// <value>为 <c>true</c> 时走沙盒环境，否则走正式环境 / <c>true</c> to use the sandbox environment; otherwise the production environment</value>
        public bool Sandbox { get; set; }

        /// <summary>
        /// 返回请求体的 JSON 字符串。
        /// </summary>
        /// <remarks>
        /// Returns the request body as a JSON string.
        /// </remarks>
        /// <returns>按 snake_case 命名序列化的 JSON 字符串 / The JSON string serialized with snake_case naming</returns>
        public override string ToString()
        {
            return JsonHelper.Serialize(this, ProtocolOptions);
        }
    }

    /// <summary>
    /// 创建订单时的商品项。
    /// </summary>
    /// <remarks>
    /// A purchased item for order creation.
    /// </remarks>
    public sealed class OrderParamsCreateItem
    {
        /// <summary>
        /// 初始化商品项实例。
        /// </summary>
        /// <remarks>
        /// Initializes a purchased item.
        /// </remarks>
        /// <param name="quantity">商品数量 / Item quantity</param>
        /// <param name="sku">Xsolla 令牌请求体的商品 sku（外部渠道字段 sku，仅边界映射） / External channel item sku</param>
        public OrderParamsCreateItem(int quantity, string sku)
        {
            Quantity = quantity;
            Sku = sku;
        }

        /// <summary>
        /// 获取或设置商品数量。
        /// </summary>
        /// <remarks>
        /// Gets or sets the item quantity.
        /// </remarks>
        /// <value>商品数量 / Item quantity</value>
        public int Quantity { get; set; }

        /// <summary>
        /// Xsolla 令牌请求体的商品 sku：序列化为 purchase.items[].sku（FoundationSnakeCaseLower），线上报文键钉为 sku。外部渠道字段 sku，仅边界映射。
        /// </summary>
        /// <remarks>
        /// Gets or sets the item sku serialized as purchase.items[].sku (FoundationSnakeCaseLower) in the Xsolla token request body. External channel field sku, boundary mapping only.
        /// </remarks>
        /// <value>外部渠道 sku / External channel sku</value>
        public string Sku { get; set; }
    }

    /// <summary>
    /// 创建支付令牌订单的响应。
    /// </summary>
    /// <remarks>
    /// The response of creating a payment token order.
    /// </remarks>
    public class OrderParamsCreateResponse
    {
        /// <summary>
        /// 获取或设置支付令牌。
        /// </summary>
        /// <remarks>
        /// Gets or sets the payment token.
        /// </remarks>
        /// <value>支付令牌 / Payment token</value>
        public string Token { get; set; } = null!;

        /// <summary>
        /// 获取或设置 Xsolla 订单 ID。
        /// </summary>
        /// <remarks>
        /// Gets or sets the Xsolla order ID.
        /// </remarks>
        /// <value>Xsolla 订单 ID / Xsolla order ID</value>
        public int OrderId { get; set; }
    }

    /// <summary>
    /// 创建支付令牌订单：调用 Xsolla 管理接口为指定商品生成支付令牌。
    /// </summary>
    /// <remarks>
    /// Creates a payment token order by calling the Xsolla admin API to generate a payment token for the given items.
    /// <para>The Authorization and X-User-Ip headers are written to the default request headers of the client.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端 / HTTP client</param>
    /// <param name="orderParamsCreate">创建订单的请求参数 / Order creation request parameters</param>
    /// <param name="ip">用户 IP，写入 X-User-Ip 请求头 / User IP, written to the X-User-Ip header</param>
    /// <param name="optionSetting">支付配置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>支付令牌与 Xsolla 订单 ID / The payment token and the Xsolla order ID</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="orderParamsCreate"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="orderParamsCreate"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当支付配置不是 <see cref="XsollaPayOptionSetting"/> 时抛出 / Thrown when the option setting is not a <see cref="XsollaPayOptionSetting"/></exception>
    /// <exception cref="Exception">当 Xsolla 返回非成功状态码时抛出，消息为响应正文 / Thrown when Xsolla returns a non-success status code; the message is the response body</exception>
    /// <exception cref="JsonException">当响应正文为 null 或无法反序列化时抛出 / Thrown when the response body is null or cannot be deserialized</exception>
    public async Task<OrderParamsCreateResponse> CreateAsync(HttpClient httpClient, OrderParamsCreate orderParamsCreate, string ip, IPaymentOptionSetting optionSetting)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(orderParamsCreate);

        var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;

        var base64String = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{xsollaPayOptionSetting.XsollaPaymentMerchantId}:{xsollaPayOptionSetting.XsollaPaymentApiKey}"));
        httpClient.DefaultRequestHeaders.Add("Authorization", $"Basic {base64String}");
        httpClient.DefaultRequestHeaders.Add("X-User-Ip", ip);
        // Basic 凭证为 merchantId:apiKey；鉴权头写入的是客户端默认请求头，同一个 HttpClient 重复调用会因重复添加而抛出异常。
        var postData = new StringContent(orderParamsCreate.ToString(), Encoding.UTF8, "application/json");
        var request = await httpClient.PostAsync("https://store.xsolla.com/api/v3/project/" + xsollaPayOptionSetting.XsollaPaymentProjectId + "/admin/payment/token", postData);
        var response = await request.Content.ReadAsStringAsync();
        if (request.IsSuccessStatusCode)
        {
            return ParseCreateResponse(response);
        }

        throw new Exception(response);
    }

    /// <summary>
    /// 异步获取指定订单的详细信息。
    /// </summary>
    /// <remarks>
    /// Asynchronously gets the details of the specified order.
    /// <para>The response body is returned as is, whether or not the request succeeded.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端实例 / HTTP client instance</param>
    /// <param name="orderParamsGet">订单查询参数，须为 <see cref="OrderParamsGet"/>；其 Token 直接作为 Basic 凭证 / Order query parameters; must be an <see cref="OrderParamsGet"/>, whose Token is used as the Basic credential</param>
    /// <param name="optionSetting">支付选项设置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>渠道返回的订单详细信息 JSON 字符串 / The JSON string of the order details returned by the channel</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="orderParamsGet"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="orderParamsGet"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当查询参数或支付配置不是该渠道的具体类型时抛出 / Thrown when the query parameters or the option setting are not the concrete types of the channel</exception>
    public async Task<string> GetAsync(HttpClient httpClient, IOrderParamsGet orderParamsGet, IPaymentOptionSetting optionSetting)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(orderParamsGet);
        var orderParams = (OrderParamsGet)orderParamsGet;
        var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;
        // 订单令牌本身即可作为 Basic 凭证，无需再用商户 ID 与 API 密钥拼装。
        httpClient.DefaultRequestHeaders.Add("Authorization", $"Basic {orderParams.Token}");
        var request = await httpClient.GetAsync("https://store.xsolla.com/api/v2/project/" + xsollaPayOptionSetting.XsollaPaymentProjectId + "/order/" + orderParamsGet.OrderId);
        var response = await request.Content.ReadAsStringAsync();
        return response;
    }

    /// <summary>
    /// 异步获取指定时间范围内的订单列表。
    /// </summary>
    /// <remarks>
    /// Asynchronously gets the order list within the specified time range.
    /// <para>The response body is returned as is, whether or not the request succeeded.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端实例 / HTTP client instance</param>
    /// <param name="orderParamsGetList">订单列表查询参数，须为 <see cref="OrderParamsGetList"/> / Order list query parameters; must be an <see cref="OrderParamsGetList"/></param>
    /// <param name="optionSetting">支付选项设置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>渠道返回的订单列表 JSON 字符串 / The JSON string of the order list returned by the channel</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="orderParamsGetList"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="orderParamsGetList"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当列表查询参数或支付配置不是该渠道的具体类型时抛出 / Thrown when the list query parameters or the option setting are not the concrete types of the channel</exception>
    public async Task<string> GetListAsync(HttpClient httpClient, IOrderParamsGetList orderParamsGetList, IPaymentOptionSetting optionSetting)
    {
        ArgumentNullException.ThrowIfNull(optionSetting);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(orderParamsGetList);
        var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;
        var orderParams = (OrderParamsGetList)orderParamsGetList;
        var base64String = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{xsollaPayOptionSetting.XsollaPaymentMerchantId}:{xsollaPayOptionSetting.XsollaPaymentApiKey}"));
        httpClient.DefaultRequestHeaders.Add("Authorization", $"Basic {base64String}");
        // 时间按不变文化输出为请求体的 created_date_from / created_date_until，字段名使用 snake_case。
        var param = new { created_date_from = orderParams.StartTime.ToString(CultureInfo.InvariantCulture), created_date_until = orderParams.EndTime.ToString(CultureInfo.InvariantCulture), limit = orderParams.Limit, offset = orderParams.Offset };
        var postData = new StringContent(JsonHelper.Serialize(param), Encoding.UTF8, "application/json");
        var request = await httpClient.PostAsync("https://store.xsolla.com/api/v3/project/" + xsollaPayOptionSetting.XsollaPaymentProjectId + "/admin/order/search", postData);
        var response = await request.Content.ReadAsStringAsync();
        return response;
    }
}