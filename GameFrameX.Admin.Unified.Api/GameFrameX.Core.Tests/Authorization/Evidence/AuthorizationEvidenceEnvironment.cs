using System.Text;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 授权证据导出的环境约定与制表工具。所有导出都由环境变量显式开启；未配置时调用方必须跳过，绝不回退到默认库或默认目录。
/// </summary>
internal static class AuthorizationEvidenceEnvironment
{
    /// <summary>证据输出目录（报告根，分 baseline/ 与 candidate/ 由调用方指定）。</summary>
    public const string DirectoryVariable = "GFX_C418_EVIDENCE_DIR";

    /// <summary>已由正式宿主完成目录同步的 PostgreSQL 库连接串；只读查询，禁止指向非本任务创建的库。</summary>
    public const string DatabaseVariable = "GFX_C418_EVIDENCE_DATABASE";

    /// <summary>正式宿主监听地址，用于决策与副作用样本。</summary>
    public const string HostVariable = "GFX_C418_EVIDENCE_HOST";

    /// <summary>本轮阶段标签（如 首启、二次启动、更新后），写入每行证据。</summary>
    public const string PhaseVariable = "GFX_C418_EVIDENCE_PHASE";

    /// <summary>首个业务管理员口令（与宿主启动环境变量同值），只用于登录，不写入任何证据文件。</summary>
    public const string PasswordVariable = "C418_PASSWORD";

    /// <summary>超管初始口令（与宿主启动环境变量同值），只用于登录，不写入任何证据文件。</summary>
    public const string SuperAdministratorPasswordVariable = "GFX_SUPERADMIN_INITIAL_PASSWORD";

    /// <summary>
    /// 取得证据目录；未配置时返回 null，调用方据此跳过。
    /// </summary>
    public static string? ResolveDirectory()
    {
        var value = Environment.GetEnvironmentVariable(DirectoryVariable);
        return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
    }

    public static string Require(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("缺少环境变量 " + variable + "。");
        }

        return value;
    }

    public static string Phase => Environment.GetEnvironmentVariable(PhaseVariable) ?? string.Empty;

    /// <summary>
    /// 把任意值写成单行制表符安全文本：制表符、换行与回车替换为可见转义。
    /// </summary>
    public static string Cell(object? value)
    {
        var text = value switch
        {
            null => string.Empty,
            IFormattable formattable => formattable.ToString(null, global::System.Globalization.CultureInfo.InvariantCulture),
            _ => value.ToString()!,
        };
        return text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
    }

    /// <summary>
    /// 以 UTF-8 无 BOM 写出制表符分隔文件；行序由调用方保证。
    /// </summary>
    public static void WriteTsv(string path, IEnumerable<IEnumerable<object?>> rows)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var builder = new StringBuilder();
        foreach (var row in rows)
        {
            var first = true;
            foreach (var cell in row)
            {
                if (!first)
                {
                    builder.Append('\t');
                }

                builder.Append(Cell(cell));
                first = false;
            }

            builder.Append('\n');
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    /// <summary>
    /// 对整份目录计算 SHA-256 清单，供 manifest 引用。
    /// </summary>
    public static Dictionary<string, string> HashDirectory(string directory)
    {
        using var sha = global::System.Security.Cryptography.SHA256.Create();
        return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                       .OrderBy(path => path, StringComparer.Ordinal)
                       .ToDictionary(
                           path => Path.GetRelativePath(directory, path),
                           path => Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path))).ToLowerInvariant());
    }
}
