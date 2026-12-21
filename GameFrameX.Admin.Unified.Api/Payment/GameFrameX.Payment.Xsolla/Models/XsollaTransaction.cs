// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 交易信息，对应交易接口返回的单条交易；属性按 snake_case 反序列化。
/// </summary>
/// <remarks>
/// Xsolla transaction information, mapped from a single transaction returned by the transaction API; properties are deserialized in snake_case.
/// </remarks>
public class XsollaTransaction
{
    /// <summary>
    /// 交易 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Xsolla transaction ID.
    /// </remarks>
    /// <value>交易 ID / Transaction ID</value>
    public long TransactionId { get; set; }

    /// <summary>
    /// 外部交易 ID，即游戏侧的订单号。
    /// </summary>
    /// <remarks>
    /// Gets or sets the external transaction ID, which is the order number on the game side.
    /// </remarks>
    /// <value>外部交易 ID / External transaction ID</value>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>
    /// 用户信息。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user information.
    /// </remarks>
    /// <value>用户信息 / User information</value>
    public XsollaTransactionUser User { get; set; } = new();

    /// <summary>
    /// 交易状态，为 Xsolla 的原始状态字符串（如 done、paid、canceled、refunded）。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction status as the raw Xsolla status string (such as done, paid, canceled or refunded).
    /// </remarks>
    /// <value>交易状态 / Transaction status</value>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// 交易金额信息。
    /// </summary>
    /// <remarks>
    /// Gets or sets the transaction amount information.
    /// </remarks>
    /// <value>交易金额信息 / Transaction amount information</value>
    public XsollaTransactionAmount Amount { get; set; } = new();

    /// <summary>
    /// 购买信息。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase information.
    /// </remarks>
    /// <value>购买信息 / Purchase information</value>
    public XsollaTransactionPurchase Purchase { get; set; } = new();

    /// <summary>
    /// 创建时间。
    /// </summary>
    /// <remarks>
    /// Gets or sets the creation time.
    /// </remarks>
    /// <value>创建时间 / Creation time</value>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// 更新时间。
    /// </summary>
    /// <remarks>
    /// Gets or sets the last update time.
    /// </remarks>
    /// <value>更新时间 / Last update time</value>
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// 是否为沙盒环境。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the transaction belongs to the sandbox environment.
    /// </remarks>
    /// <value>是否为沙盒环境 / Whether the transaction belongs to the sandbox environment</value>
    public bool IsSandbox { get; set; }
}