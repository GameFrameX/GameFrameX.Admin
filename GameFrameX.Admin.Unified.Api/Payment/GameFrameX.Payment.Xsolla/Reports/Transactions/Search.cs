// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Xsolla.Option;

namespace GameFrameX.Payment.Xsolla.Reports.Transactions;

/// <summary>
/// Xsolla 交易报表查询：按条件搜索商户下指定项目的交易记录。
/// </summary>
/// <remarks>
/// Xsolla transaction report search: searches the transactions of a project under a merchant by the given conditions.
/// </remarks>
public static class Search
{
    /// <summary>
    /// 交易搜索参数。为默认值或空字符串的字段不会作为查询条件发送。
    /// </summary>
    /// <remarks>
    /// Transaction search parameters. A field that is a default value or an empty string is not sent as a query condition.
    /// </remarks>
    public sealed class FindRequest
    {
        /// <summary>
        /// 获取或设置日期范围的开始时间，按 yyyy-MM-dd 发送。
        /// </summary>
        /// <remarks>
        /// Gets or sets the start of the date range, sent in yyyy-MM-dd format.
        /// </remarks>
        /// <value>日期范围的开始时间 / Start of the date range</value>
        public DateTime DatetimeFrom { get; set; }

        /// <summary>
        /// 获取或设置日期范围的结束时间，按 yyyy-MM-dd 发送。
        /// </summary>
        /// <remarks>
        /// Gets or sets the end of the date range, sent in yyyy-MM-dd format.
        /// </remarks>
        /// <value>日期范围的结束时间 / End of the date range</value>
        public DateTime DatetimeTo { get; set; }

        /// <summary>
        /// 获取或设置交易 ID。
        /// </summary>
        /// <remarks>
        /// Gets or sets the transaction ID.
        /// </remarks>
        /// <value>交易 ID / Transaction ID</value>
        public string TransactionId { get; set; } = null!;

        /// <summary>
        /// 获取或设置在搜索结果中显示的交易类型：
        /// all 表示所有交易；canceled 表示已取消的交易（测试交易除外）；test 表示测试交易；transferred 表示成功的交易（测试交易除外）。
        /// </summary>
        /// <remarks>
        /// Gets or sets the transaction types shown in the search results:
        /// all for every transaction, canceled for canceled transactions (except test ones), test for test transactions and transferred for successful transactions (except test ones).
        /// </remarks>
        /// <value>交易类型 / Transaction type</value>
        public string Type { get; set; } = null!;

        /// <summary>
        /// 获取或设置用户电话号码（采用国际格式）。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user phone number in international format.
        /// </remarks>
        /// <value>用户电话号码 / User phone number</value>
        public string Phone { get; set; } = null!;

        /// <summary>
        /// 获取或设置游戏内唯一用户 ID，必须是已存在的用户。
        /// </summary>
        /// <remarks>
        /// Gets or sets the unique in-game user ID, which must belong to an existing user.
        /// </remarks>
        /// <value>游戏内唯一用户 ID / Unique in-game user ID</value>
        public string UserId { get; set; } = null!;

        /// <summary>
        /// 获取或设置用户名。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user name.
        /// </remarks>
        /// <value>用户名 / User name</value>
        public string UserName { get; set; } = null!;

        /// <summary>
        /// 获取或设置用户标识的自定义参数。
        /// </summary>
        /// <remarks>
        /// Gets or sets the custom parameter identifying the user.
        /// </remarks>
        /// <value>用户标识的自定义参数 / Custom parameter identifying the user</value>
        public string UserCustom { get; set; } = null!;

        /// <summary>
        /// 获取或设置用户电子邮件。
        /// </summary>
        /// <remarks>
        /// Gets or sets the user email address.
        /// </remarks>
        /// <value>用户电子邮件 / User email address</value>
        public string Email { get; set; } = null!;

        /// <summary>
        /// 获取或设置游戏中的交易 ID，对每次用户付款必须唯一。
        /// </summary>
        /// <remarks>
        /// Gets or sets the transaction ID in the game, which must be unique for each user payment.
        /// </remarks>
        /// <value>游戏中的交易 ID / Transaction ID in the game</value>
        public string ExternalId { get; set; } = null!;

        /// <summary>
        /// 获取或设置元素编号，从该元素开始生成列表（从 0 开始）。
        /// </summary>
        /// <remarks>
        /// Gets or sets the index of the element from which the list is generated, starting from 0.
        /// </remarks>
        /// <value>分页偏移量 / Paging offset</value>
        public int Offset { get; set; }

        /// <summary>
        /// 获取或设置页面上元素数量的限制。
        /// </summary>
        /// <remarks>
        /// Gets or sets the maximum number of elements in the page.
        /// </remarks>
        /// <value>每页记录数上限 / Maximum number of records per page</value>
        public int Limit { get; set; }

        /// <summary>
        /// 获取或设置交易状态。
        /// <para>awaitingRefund：交易正在等待退款决定，用户申请退款后由 Xsolla 客户支持人工处理。</para>
        /// <para>canceled：交易被支付系统侧取消（例如用户账户资金不足），或已对用户退款。</para>
        /// <para>created：用户发起了交易但尚未被处理。done：交易已成功处理。error：处理交易时发生了错误。</para>
        /// <para>partiallyRefunded：用户收到了部分退款。processing：交易正在处理中。refunded：退款已退回用户的 Xsolla 余额。review：交易被反欺诈系统暂停，正在额外验核。</para>
        ///
        /// </summary>
        /// <remarks>
        /// Gets or sets the transaction status.
        /// <para>awaitingRefund: the transaction is awaiting a refund decision, handled manually by Xsolla customer support after the user requests a refund.</para>
        /// <para>canceled: the transaction was canceled by the payment system (for example, insufficient funds in the user account), or the user was refunded.</para>
        /// <para>created: the user started the transaction but it has not been processed yet. done: the transaction was processed successfully. error: an error occurred while processing the transaction.</para>
        /// <para>partiallyRefunded: the user received a partial refund. processing: the transaction is being processed. refunded: the refund was returned to the user's Xsolla balance. review: the transaction was put on hold by the anti-fraud system and is under additional review.</para>
        /// </remarks>
        /// <value>交易状态 / Transaction status</value>
        public string Status { get; set; } = null!;
    }

    /// <summary>
    /// 异步查询交易记录。
    /// </summary>
    /// <remarks>
    /// Asynchronously searches transaction records through the Xsolla transaction report API.
    /// <para>Supported conditions: time range (start and end date), transaction ID, transaction type, user information (phone, ID, user name, custom parameter and email), external ID, paging (offset and limit) and transaction status.</para>
    /// <para>The request always targets the production host. The Authorization header is written to the default request headers of the client, and the response body is returned as is without checking the status code.</para>
    /// </remarks>
    /// <param name="httpClient">HTTP客户端实例 / HTTP client instance</param>
    /// <param name="findParams">查询参数对象 / Query parameter object</param>
    /// <param name="optionSetting">支付选项设置，须为 <see cref="XsollaPayOptionSetting"/> / Payment option setting; must be a <see cref="XsollaPayOptionSetting"/></param>
    /// <returns>JSON 格式的查询结果字符串，请求失败时为错误响应正文 / The JSON string of the query result; the error response body when the request fails</returns>
    /// <exception cref="ArgumentNullException">当 <paramref name="httpClient"/>、<paramref name="findParams"/> 或 <paramref name="optionSetting"/> 为 null 时抛出 / Thrown when <paramref name="httpClient"/>, <paramref name="findParams"/> or <paramref name="optionSetting"/> is null</exception>
    /// <exception cref="InvalidCastException">当支付配置不是 <see cref="XsollaPayOptionSetting"/> 时抛出 / Thrown when the option setting is not a <see cref="XsollaPayOptionSetting"/></exception>
    /// <exception cref="InvalidOperationException">当 <paramref name="httpClient"/> 已带有 Authorization 默认请求头、无法再次添加时抛出 / Thrown when <paramref name="httpClient"/> already has an Authorization default request header and it cannot be added again</exception>
    /// <exception cref="HttpRequestException">当请求因网络或传输错误失败时抛出 / Thrown when the request fails because of a network or transport error</exception>
    public static async Task<string> FindAsync(HttpClient httpClient, FindRequest findParams, IPaymentOptionSetting optionSetting)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(findParams);
        ArgumentNullException.ThrowIfNull(optionSetting);
        var xsollaPayOptionSetting = (XsollaPayOptionSetting)optionSetting;
        var base64String = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{xsollaPayOptionSetting.XsollaPaymentMerchantId}:{xsollaPayOptionSetting.XsollaPaymentApiKey}"));
        httpClient.DefaultRequestHeaders.Add("Authorization", $"Basic {base64String}");
        const string format = "json";
        // 日期按 yyyy-MM-dd 拼接且不做转义；为 default 或空的字段不会出现在查询串中。
        var queryParams = new StringBuilder();

        if (findParams.DatetimeFrom != default)
        {
            queryParams.Append($"datetime_from={findParams.DatetimeFrom:yyyy-MM-dd}&");
        }

        if (findParams.DatetimeTo != default)
        {
            queryParams.Append($"datetime_to={findParams.DatetimeTo:yyyy-MM-dd}&");
        }

        if (!string.IsNullOrEmpty(findParams.TransactionId))
        {
            queryParams.Append($"transaction_id={findParams.TransactionId}&");
        }

        if (!string.IsNullOrEmpty(findParams.Type))
        {
            queryParams.Append($"type={findParams.Type}&");
        }

        if (!string.IsNullOrEmpty(findParams.Phone))
        {
            queryParams.Append($"phone={Uri.EscapeDataString(findParams.Phone)}&");
        }

        if (!string.IsNullOrEmpty(findParams.UserId))
        {
            queryParams.Append($"user_id={Uri.EscapeDataString(findParams.UserId)}&");
        }

        if (!string.IsNullOrEmpty(findParams.UserName))
        {
            queryParams.Append($"user_name={Uri.EscapeDataString(findParams.UserName)}&");
        }

        if (!string.IsNullOrEmpty(findParams.UserCustom))
        {
            queryParams.Append($"user_custom={Uri.EscapeDataString(findParams.UserCustom)}&");
        }

        if (!string.IsNullOrEmpty(findParams.Email))
        {
            queryParams.Append($"email={Uri.EscapeDataString(findParams.Email)}&");
        }

        if (!string.IsNullOrEmpty(findParams.ExternalId))
        {
            queryParams.Append($"external_id={Uri.EscapeDataString(findParams.ExternalId)}&");
        }

        if (findParams.Offset != default)
        {
            queryParams.Append($"offset={findParams.Offset}&");
        }

        if (findParams.Limit != default)
        {
            queryParams.Append($"limit={findParams.Limit}&");
        }

        if (!string.IsNullOrEmpty(findParams.Status))
        {
            queryParams.Append($"status={findParams.Status}&");
        }

        // 移除最后一个&符号
        var finalQueryString = queryParams.ToString().TrimEnd('&');

        var request = await httpClient.GetAsync($"https://api.xsolla.com/merchant/v2/merchants/{xsollaPayOptionSetting.XsollaPaymentMerchantId}/reports/transactions/search.{format}?project_id={xsollaPayOptionSetting.XsollaPaymentProjectId}&{finalQueryString}");
        var response = await request.Content.ReadAsStringAsync();

        return response;
    }
}