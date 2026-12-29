using GameFrameX.Foundation.Json;
// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using System.Text.Json;
using GameFrameX.Core.Serialization;

namespace GameFrameX.Payment.Apple.Models.Receipt;

/// <summary>
/// Apple 收据信息（StoreKit 1 收据中的应用内信息）。可通过 <see cref="Parse"/> 从 JSON 反序列化得到，属性名按小写下划线命名映射。
/// </summary>
/// <remarks>
/// Apple receipt information (the in-app information of a StoreKit 1 receipt). It can be deserialized from JSON with <see cref="Parse"/>; property names are mapped from snake_case.
/// </remarks>
public class AppleReceipt
{
    /// <summary>
    /// 将 JSON 文本反序列化为 <see cref="AppleReceipt"/>，属性名按小写下划线命名匹配。
    /// </summary>
    /// <remarks>
    /// Deserializes JSON text into an <see cref="AppleReceipt"/>, matching property names in snake_case.
    /// </remarks>
    /// <param name="json">收据 JSON 文本 / Receipt JSON text</param>
    /// <returns>反序列化得到的收据信息；JSON 为 <c>null</c> 时为 null / The deserialized receipt; null when the JSON is <c>null</c></returns>
    /// <exception cref="JsonException">当 <paramref name="json"/> 不是合法 JSON 或无法转换为收据信息时抛出 / Thrown when <paramref name="json"/> is not valid JSON or cannot be converted to the receipt</exception>
    /// <exception cref="ArgumentNullException">当 <paramref name="json"/> 为 null 时抛出 / Thrown when <paramref name="json"/> is null</exception>
    public static AppleReceipt? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonHelper.DeserializeFromUtf8Bytes<AppleReceipt>(System.Text.Encoding.UTF8.GetBytes(json), JsonSerializerOptionsProvider.PlainSnakeCaseLower);
    }

    /// <summary>
    /// 获取或设置收据所属应用的 Bundle ID；收据未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the bundle ID of the application the receipt belongs to; null when the receipt does not contain it.
    /// </remarks>
    /// <value>应用 Bundle ID / Application bundle ID</value>
    public string? BundleId { get; set; }

    /// <summary>
    /// 获取或设置购买时的应用版本；收据未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the application version at the time of purchase; null when the receipt does not contain it.
    /// </remarks>
    /// <value>应用版本 / Application version</value>
    public string? ApplicationVersion { get; set; }

    /// <summary>
    /// 获取或设置收据中的应用内购买记录列表；收据未包含时为 null。
    /// </summary>
    /// <remarks>
    /// Gets or sets the in-app purchase records in the receipt; null when the receipt does not contain them.
    /// </remarks>
    /// <value>应用内购买记录列表 / In-app purchase record list</value>
    public List<AppleReceiptInfo>? InApp { get; set; }
}