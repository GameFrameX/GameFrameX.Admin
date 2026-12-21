// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text.Json.Serialization;

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 指示要包含在交易历史记录中的产品类型的可选过滤器。
/// </summary>
/// <remarks>
/// An optional filter that indicates the product type to include in the transaction history.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProductType
{
    /// <summary>
    /// 自动续期订阅。
    /// </summary>
    /// <remarks>
    /// An auto-renewable subscription.
    /// </remarks>
    [JsonStringEnumMemberName("AUTO_RENEWABLE")]
    AUTO_RENEWABLE,

    /// <summary>
    /// 非续期订阅。
    /// </summary>
    /// <remarks>
    /// A non-renewable subscription.
    /// </remarks>
    [JsonStringEnumMemberName("NON_RENEWABLE")]
    NON_RENEWABLE,

    /// <summary>
    /// 消耗型应用内购买。
    /// </summary>
    /// <remarks>
    /// A consumable in-app purchase.
    /// </remarks>
    [JsonStringEnumMemberName("CONSUMABLE")]
    CONSUMABLE,

    /// <summary>
    /// 非消耗型应用内购买。
    /// </summary>
    /// <remarks>
    /// A non-consumable in-app purchase.
    /// </remarks>
    [JsonStringEnumMemberName("NON_CONSUMABLE")]
    NON_CONSUMABLE,
}