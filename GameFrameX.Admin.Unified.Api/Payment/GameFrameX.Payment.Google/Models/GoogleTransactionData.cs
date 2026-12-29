// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Payment.Abstract.Interface;

namespace GameFrameX.Payment.Google.Models;

/// <summary>
/// Google Play 交易数据，实现 <see cref="ITransactionData"/> 接口，是验票时客户端上报的购买凭据。
/// </summary>
/// <remarks>
/// Google Play transaction data, which implements <see cref="ITransactionData"/> and is the purchase credential reported by the client when verifying a receipt.
/// </remarks>
public class GoogleTransactionData : ITransactionData
{
    /// <summary>
    /// 购买令牌（必需）。为空时验票失败。
    /// </summary>
    /// <remarks>
    /// Gets or sets the purchase token (required). Verification fails when it is empty.
    /// </remarks>
    /// <value>购买令牌 / Purchase token</value>
    public string PurchaseToken { get; set; } = string.Empty;

    /// <summary>
    /// 商品编号（业务唯一编号，与 Google Play 产品 ID 同一字符串；必需）。为空时验票失败，且必须与 Google 返回的产品及订单商品一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the product id (the business-unique product identifier, the same string as the Google Play product ID; required). Verification fails when it is empty, and it must match the product returned by Google and the product of the order.
    /// </remarks>
    /// <value>商品的产品 ID / Product ID of the product</value>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>
    /// 应用包名（可选）。为空时使用支付配置里的应用包名。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application package name (optional). The package name from the payment option setting is used when it is empty.
    /// </remarks>
    /// <value>应用包名 / Application package name</value>
    public string PackageName { get; set; } = string.Empty;

    /// <summary>
    /// Google 订单 ID（可选）。提供时必须与 Google 返回的订单 ID 一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the Google order ID (optional). When provided it must match the order ID returned by Google.
    /// </remarks>
    /// <value>Google 订单 ID / Google order ID</value>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>
    /// 用户 ID（可选）。提供时必须与订单实体的角色 ID 一致，并作为用户归属比对的默认值。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user ID (optional). When provided it must match the player ID of the order entity and is the default value of the user ownership check.
    /// </remarks>
    /// <value>用户 ID / User ID</value>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// 混淆的外部账号 ID（可选）。提供时作为订单归属的期望值；为空时改用订单主键。购买记录必须带该值且完全一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the obfuscated external account ID (optional). When provided it is the expected value of the order ownership check, otherwise the order primary key is used.
    /// The purchase must carry this value and match it exactly.
    /// </remarks>
    /// <value>混淆的外部账号 ID / Obfuscated external account ID</value>
    public string ObfuscatedExternalAccountId { get; set; } = string.Empty;

    /// <summary>
    /// 混淆的外部配置文件 ID（可选）。提供时作为用户归属的期望值；为空时改用用户 ID，期望值仍为空则跳过比对。
    /// </summary>
    /// <remarks>
    /// Gets or sets the obfuscated external profile ID (optional). When provided it is the expected value of the user ownership check, otherwise the user ID is used,
    /// and the check is skipped when the expected value is still empty.
    /// </remarks>
    /// <value>混淆的外部配置文件 ID / Obfuscated external profile ID</value>
    public string ObfuscatedExternalProfileId { get; set; } = string.Empty;

    /// <summary>
    /// 期望的购买状态。当前验票流程不读取该值，购买状态固定按“已购买（0）”判定。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected purchase state. The receipt verification flow does not read this value; the purchase state is always required to be purchased (0).
    /// </remarks>
    /// <value>期望的购买状态 / Expected purchase state</value>
    public int ExpectedPurchaseState { get; set; } = 0;

    /// <summary>
    /// 期望的消耗状态（可选）。为 null 时不校验；有值时必须与 Google 返回的消耗状态一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected consumption state (optional). It is not checked when null; otherwise it must match the consumption state returned by Google.
    /// </remarks>
    /// <value>期望的消耗状态 / Expected consumption state</value>
    public int? ExpectedConsumptionState { get; set; }

    /// <summary>
    /// 期望的确认状态（可选）。为 null 时不校验；有值时必须与 Google 返回的确认状态一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the expected acknowledgement state (optional). It is not checked when null; otherwise it must match the acknowledgement state returned by Google.
    /// </remarks>
    /// <value>期望的确认状态 / Expected acknowledgement state</value>
    public int? ExpectedAcknowledgementState { get; set; }

    /// <summary>
    /// 开发者载荷（可选）。提供时必须与 Google 返回的开发者载荷一致。
    /// </summary>
    /// <remarks>
    /// Gets or sets the developer payload (optional). When provided it must match the developer payload returned by Google.
    /// </remarks>
    /// <value>开发者载荷 / Developer payload</value>
    public string DeveloperPayload { get; set; } = string.Empty;

    /// <summary>
    /// 是否为沙盒环境，默认为 true。仅原样写入验证结果，不影响校验逻辑。
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether this is the sandbox environment; true by default. It is only copied into the verification result and does not affect the checks.
    /// </remarks>
    /// <value>沙盒环境为 <c>true</c>；否则为 <c>false</c> / <c>true</c> for the sandbox environment; otherwise <c>false</c></value>
    public bool IsSandbox { get; set; } = true;
}