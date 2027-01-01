using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GameFrameX.Core.Logging;

internal static class LoggingJsonOptions
{
    /// <summary>
    /// 裸默认加宽松转义（中文与 &lt; &gt; &amp; ' + 不转义），其余同裸默认。
    /// <para>用于文件日志行的紧凑输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions Compact = Serialization.HostJsonContract.MakeReadOnly(new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });

    /// <summary>
    /// 裸默认加宽松转义与缩进写出。
    /// <para>用于文件日志行按 JsonIndented 格式的输出。</para>
    /// </summary>
    public static readonly JsonSerializerOptions Indented = Serialization.HostJsonContract.MakeReadOnly(new JsonSerializerOptions(Compact)
    {
        WriteIndented = true
    });

    /// <summary>监控日志按运行时忽略规则缓存，不能在不同规则之间共享解析器。</summary>
    public static JsonSerializerOptions CreateMonitorLogging(IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return Serialization.HostJsonContract.MakeReadOnly(new JsonSerializerOptions(Compact)
        {
            ReferenceHandler = ReferenceHandler.IgnoreCycles,
            TypeInfoResolver = resolver
        });
    }
}
