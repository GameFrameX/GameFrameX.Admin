using System.Text.Encodings.Web;
using System.Text.Json;
using GameFrameX.Core.Extension;
using GameFrameX.Core.Extension.Json;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Utility;

/// <summary>
/// 提供 Admin Host 统一使用的 JSON 序列化选项。
/// </summary>
public static class JsonSerializerOptionsProvider
{
    /// <summary>
    /// 裸默认（按声明名写出、读大小写敏感、null 照写、枚举数字、默认编码器）加读大小写不敏感。
    /// <para>用于把 PascalCase 属性的配置对象按任意大小写的键名读回：支付渠道 ConfigJson、迁移归类文件等。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainCaseInsensitive = MakeReadOnly(new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
    });

    /// <summary>
    /// Foundation 默认的拷贝加 snake_case 写出：省略 null、枚举写字符串、允许注释与尾逗号、中文不转义、可从字符串读数字。
    /// <para>用于下划线线缆：Grafana Loki 负载、Xsolla 与 TAPD 的 WebHook 请求体。</para>
    /// </summary>
    public static readonly JsonSerializerOptions FoundationSnakeCaseLower = MakeReadOnly(new JsonSerializerOptions(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    });

    /// <summary>
    /// Foundation 默认的拷贝加 camelCase 写出，其余同 <see cref="FoundationSnakeCaseLower"/>。
    /// <para>用于 Google Play WebHook 请求体的读入与回写。</para>
    /// </summary>
    public static readonly JsonSerializerOptions FoundationCamelCase = MakeReadOnly(new JsonSerializerOptions(JsonHelper.DefaultOptions)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    });

    /// <summary>
    /// 内嵌 JSON 列（AttachmentsJson / Contents / ItemsJson 等 string 列内嵌对象集合）的序列化选项。
    /// <para>
    /// C270：HTTP 层的 long→string 契约只作用于响应属性级 long，不覆盖 string 属性内嵌的 JSON 内容；
    /// 内嵌集合里的雪花 Id（如 <c>GamePropItem.Id</c>）经 <see cref="JsonHelper.Serialize(object)"/>
    /// 会以裸 number 落库，前端 <c>JSON.parse</c> 即超 2^53 丢精度。此选项在 <see cref="JsonHelper.DefaultOptions"/>
    /// 拷贝基础上挂 <see cref="ProjectJsonSerializerOptions.ApplyLongIdentifierStringContract"/>，
    /// 写方向 *Id 输出字符串；读方向 JsonHelper 自带 AllowReadingFromString，新旧形态均可读。
    /// </para>
    /// </summary>
    public static readonly JsonSerializerOptions Embedded = MakeReadOnly(ApplyLongIdentifierStringContract(new JsonSerializerOptions(JsonHelper.DefaultOptions)));

    /// <summary>
    /// 裸默认加缩进写出，其余同裸默认。
    /// <para>用于人工阅读的落盘报告（归属迁移报告）。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainIndented = MakeReadOnly(new JsonSerializerOptions
    {
        WriteIndented = true,
    });

    /// <summary>
    /// 裸默认加宽松转义（中文与 &lt; &gt; &amp; ' + 不转义），其余同裸默认。
    /// <para>用于文件日志行的紧凑输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainRelaxedEscaping = MakeReadOnly(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>
    /// 裸默认加宽松转义与缩进写出。
    /// <para>用于文件日志行按 JsonIndented 格式的输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions PlainIndentedRelaxedEscaping = MakeReadOnly(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    });

    /// <summary>
    /// 配置保持既有 Admin JSON 契约的 System.Text.Json 选项。
    /// </summary>
    /// <param name="options">待配置的序列化选项。</param>
    public static void Configure(JsonSerializerOptions options)
    {
        ProjectJsonSerializerOptions.Configure(options);
    }

    /// <summary>
    /// 把刚创建的共享实例锁定为只读；尚未指定解析器的实例由框架补上反射默认解析器，
    /// 与实例首次参与序列化时的自动配置结果相同。
    /// </summary>
    private static JsonSerializerOptions MakeReadOnly(JsonSerializerOptions options)
    {
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }

    /// <summary>
    /// 对刚创建的实例应用"Id 结尾 long 字符串化"契约后原样返回，供字段初始化器内联使用。
    /// </summary>
    private static JsonSerializerOptions ApplyLongIdentifierStringContract(JsonSerializerOptions options)
    {
        ProjectJsonSerializerOptions.ApplyLongIdentifierStringContract(options);
        return options;
    }
}