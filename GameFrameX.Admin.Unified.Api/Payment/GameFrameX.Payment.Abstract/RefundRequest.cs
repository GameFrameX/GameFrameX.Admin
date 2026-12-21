// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using GameFrameX.Foundation.Json;

namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 退款参数类
/// </summary>
/// <remarks>
/// Refund request parameters.
/// </remarks>
public sealed class RefundRequest
{
    /// <summary>
    /// 初始化退款参数类的新实例
    /// </summary>
    /// <remarks>
    /// Initializes a new instance of the <see cref="RefundRequest"/> class.
    /// </remarks>
    /// <param name="description">退款说明；为 null 时按空字符串处理 / Refund description; treated as an empty string when null</param>
    public RefundRequest(string description)
    {
        Description = description ?? string.Empty;
    }

    /// <summary>
    /// 获取或设置退款说明
    /// </summary>
    /// <remarks>
    /// Gets or sets the refund description.
    /// </remarks>
    /// <value>退款说明 / Refund description</value>
    [System.Text.Json.Serialization.JsonPropertyName("description")]
    public string Description { get; set; }

    /// <summary>
    /// 将对象转换为JSON字符串
    /// </summary>
    /// <remarks>
    /// Converts the object to a JSON string.
    /// </remarks>
    /// <returns>该对象的 JSON 字符串 / The JSON string of the object</returns>
    public override string ToString()
    {
        return JsonHelper.Serialize(this);
    }
}