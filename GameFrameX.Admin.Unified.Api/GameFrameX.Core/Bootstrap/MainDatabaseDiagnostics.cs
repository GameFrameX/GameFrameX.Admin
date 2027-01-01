using System.Data.Common;
using GameFrameX.Foundation.Logger;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;

namespace GameFrameX.Core.Bootstrap;

/// <summary>在首次连接前记录主库配置来源和脱敏后的原始格式。</summary>
/// <remarks>Reports effective main database sources and redacted formatting before connecting.</remarks>
internal static class MainDatabaseDiagnostics
{
    internal const string DatabaseTypeKey = DbConnectionConfig.SectionKey + ":" + nameof(DbConnectionConfig.DbType);
    internal const string ConnectionStringKey = DbConnectionConfig.SectionKey + ":" + nameof(DbConnectionConfig.ConnectionString);
    private const string Hidden = "****";

    // 逐项匹配以保留重复键和分隔空白。引号内只接受 ADO.NET 成对引号转义。
    private static readonly Regex Field = new(
        @"\G(?<key>[a-zA-Z][a-zA-Z0-9 _-]*)=\s*(?<value>""(?>[^""]|"""")*""|'(?>[^']|'')*'|[^;'""{}]*?)\s*(?=;|\z)",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly HashSet<string> VisibleKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Server", "Port", "Database", "Initial Catalog", "Data Source", "DataSource",
        "Pooling", "Timeout", "Command Timeout", "Connection Timeout", "SSL Mode", "SslMode",
        "Minimum Pool Size", "Maximum Pool Size", "MinPoolSize", "MaxPoolSize", "Trust Server Certificate",
        "Integrated Security", "Include Error Detail", "Keepalive", "Mode", "Cache", "Charset"
    };

    internal static void Write(IConfiguration configuration, DbConnectionConfig connection)
    {
        var message = Format(configuration, connection);
        LogHelper.Info(message);
        // 容器默认关闭日志框架的控制台输出，启动失败时仍需在标准输出看到诊断。
        if (!LogOptions.Default.IsConsole)
        {
            Console.WriteLine(message);
        }
    }

    internal static string Format(IConfiguration configuration, DbConnectionConfig connection)
    {
        return $"[MainDatabase] DbType={connection.DbType} ConfigId={connection.ConfigId} " +
               $"DbTypeSource={Source(configuration, DatabaseTypeKey)} ConnectionStringSource={Source(configuration, ConnectionStringKey)} " +
               $"ConnectionString=<<<{Redact(connection.ConnectionString)}>>>";
    }

    private static string Source(IConfiguration configuration, string key)
    {
        // 与配置绑定的后写优先顺序保持一致，即使两个提供程序恰好给出了相同值。
        var provider = (configuration as IConfigurationRoot)?.Providers.Reverse().FirstOrDefault(item => item.TryGet(key, out _));
        if (provider is MemoryConfigurationProvider && provider.TryGet(key + LauncherOptionsMainDatabase.SourceSuffix, out var source)
                                                    && source is "--DbType" or "--ConnectionString" or "DBTYPE" or "CONNECTIONSTRING" or "LauncherOptions")
        {
            return source;
        }

        return provider switch
        {
            JsonConfigurationProvider json when string.Equals(Path.GetFileName(json.Source.Path), "Database.json", StringComparison.OrdinalIgnoreCase) => "Database.json",
            CommandLineConfigurationProvider => "DbConnection(command-line)",
            null => "default",
            _ => DbConnectionConfig.SectionKey
        };
    }

    internal static string Redact(string original)
    {
        try
        {
            var content = original.Trim();
            if (content.Length == 0 || original.Any(character => (char.IsControl(character) && character != '\t') || character is '\u2028' or '\u2029'))
            {
                return Hidden;
            }

            // 部署工具可能把整串引号也传入容器。仅在解析时跳过，输出仍沿用原始边界。
            var start = original.Length - original.TrimStart().Length;
            if (content[0] is '"' or '\'')
            {
                if (content.Length < 2 || content[^1] != content[0])
                {
                    return Hidden;
                }

                content = content[1..^1];
                start++;
            }

            var result = new StringBuilder(original, 0, start, original.Length);
            var position = 0;
            while (position < content.Length)
            {
                if (char.IsWhiteSpace(content[position]) || content[position] == ';')
                {
                    result.Append(content[position++]);
                    continue;
                }

                var match = Field.Match(content, position);
                if (!match.Success)
                {
                    return Hidden;
                }

                var key = match.Groups["key"].Value.TrimEnd();
                var value = match.Groups["value"];
                // 每项单独按驱动通用语法解码，避免构建器合并重复密码或重排原文。
                var builder = new DbConnectionStringBuilder { ConnectionString = match.Value };
                // 双等号可被解析为键名中的等号，反斜杠分隔符也存在驱动差异，边界不确定时不输出任何片段。
                if ((!builder.TryGetValue(key, out var parsed) && value.Length != 0)
                    || value.Value.EndsWith('\\') || value.Value.EndsWith("\\\"", StringComparison.Ordinal)
                    || value.Value.EndsWith("\\'", StringComparison.Ordinal))
                {
                    return Hidden;
                }

                var decoded = parsed?.ToString() ?? string.Empty;
                var password = key.Equals("Password", StringComparison.OrdinalIgnoreCase) || key.Equals("Pwd", StringComparison.OrdinalIgnoreCase);
                if (VisibleKeys.Contains(key) && !decoded.Contains('=') && !decoded.Contains('@') && !decoded.Contains("://", StringComparison.Ordinal))
                {
                    result.Append(match.Value);
                }
                else
                {
                    var quoteLength = value.Length >= 2 && value.Value[0] is '"' or '\'' ? 1 : 0;
                    result.Append(content, position, value.Index - position + quoteLength);
                    result.Append(Hidden);
                    if (password)
                    {
                        result.Append($"(len={decoded.Length})");
                    }

                    var end = value.Index + value.Length - quoteLength;
                    result.Append(content, end, position + match.Length - end);
                }

                position += match.Length;
            }

            return result.Append(original.AsSpan(start + content.Length)).ToString();
        }
        catch (Exception exception) when (exception is ArgumentException or RegexMatchTimeoutException or FormatException)
        {
            // 解析异常可能携带输入片段，整串丢弃，禁止记录异常正文。
            return Hidden;
        }
    }
}