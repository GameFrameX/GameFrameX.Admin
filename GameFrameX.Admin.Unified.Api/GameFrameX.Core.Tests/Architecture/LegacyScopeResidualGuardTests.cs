using System.Diagnostics;

namespace GameFrameX.Core.Tests.Architecture;

// 阻断测试：租户与 AppId 作用域全面物理清除后，防止残留回潮（C406 D13）。
// 判定规则在 LegacyScopeResidualRules：租户族按行内 c406-keep 放行；AppId 族只扫生产 C# 的声明与整体标识符字面量；
// 守护自身源文件不参与；生成镜像按来源已放行 token 校验；悬空标记判失败。
// JsonMigration 历史样本用 Roslyn 断言键值类型；固定回调 {appId} 路由闭合集见 LegacyScopeFixedCallbackRouteClosureTests。
//
// 扫描范围：
// 1. GameFrameX.Admin.Unified.Api/**（生产代码、实体、数据库模型、测试源码、slnx/csproj/props）；
// 2. GameFrameX.Admin.Unified.Vue/src/** 与 openapi.json；
// 3. 运行时配置：.env.example、docker-compose*.yml、appsettings*.json、Database.json、launchSettings.json。
//
// R4 路径：git 跟踪文件路径含 tenant 即失败。正则先匹配最长 token（GameAppId 先于 AppId），GameApp* 其它产品名不命中。
public sealed class LegacyScopeResidualGuardTests
{
    private const string HistoricalDirectory = "GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/JsonMigration/";

    private static readonly string[] HistoricalSamples =
    {
        HistoricalDirectory + "JsonHelperMigrationParityTests.cs",
        HistoricalDirectory + "JsonSerializerOptionsConsolidationTests.cs",
        HistoricalDirectory + "PaymentConfigProtocolTests.cs"
    };

    [Fact]
    public void InScopeSources_ResidualTokensRequireInlineKeepMarker()
    {
        var repositoryRoot = GetGitRepositoryRoot();
        var files = EnumerateInScopeFiles(repositoryRoot)
            .Select(file => (RelativePath: Path.GetRelativePath(repositoryRoot, file).Replace(Path.DirectorySeparatorChar, '/'), Text: File.ReadAllText(file)))
            .ToArray();
        var report = LegacyScopeResidualRules.Evaluate(files);
        Assert.True(report.Total == 0, report.Describe());
    }

    [Fact]
    public void HistoricalJsonSamples_KeepAppIdKeysAsString()
    {
        var repositoryRoot = GetGitRepositoryRoot();
        var violations = new List<string>();
        foreach (var relativePath in HistoricalSamples)
        {
            var path = Path.Combine(repositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), "JsonMigration 历史样本缺失：" + relativePath);
            violations.AddRange(LegacyScopeResidualRules.HistoricalSampleViolations(relativePath, File.ReadAllText(path)));
        }

        Assert.True(violations.Count == 0, "JsonMigration 历史样本的 appId / AppId 键与赋值必须是字符串（C426 bdb7fd0e 字节保护）：\n" + string.Join("\n", violations));
    }

    [Fact]
    public void TrackedFilePaths_ContainNoTenantSegment()
    {
        var repositoryRoot = GetGitRepositoryRoot();
        var offenders = ListTrackedPaths(repositoryRoot)
            .Where(path => path.ToLowerInvariant().Contains("tenant"))
            .ToList();

        Assert.True(offenders.Count == 0, "git 跟踪文件路径仍含 tenant（R4）：\n" + string.Join("\n", offenders));
    }

    internal static IEnumerable<string> EnumerateInScopeFiles(string root)
    {
        var tracked = ListTrackedPaths(root).ToHashSet(StringComparer.Ordinal);
        var excluded = new[] { ".git", ".codegraph", "bin", "obj", "node_modules", "dist", "coverage" };
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".ts", ".tsx", ".vue", ".js", ".mjs", ".json", ".yml", ".yaml", ".props", ".targets",
            ".csproj", ".slnx"
        };
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                               .Any(part => excluded.Contains(part, StringComparer.Ordinal))
                           && (extensions.Contains(Path.GetExtension(path))
                               || Path.GetFileName(path).StartsWith(".env", StringComparison.Ordinal)))
            .Where(path =>
            {
                var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (IsGeneratedScannerInput(relative, tracked))
                {
                    return false;
                }

                return relative.StartsWith("GameFrameX.Admin.Unified.Api/", StringComparison.Ordinal)
                       || relative.StartsWith("GameFrameX.Admin.Unified.Vue/src/", StringComparison.Ordinal)
                       || relative.Equals("GameFrameX.Admin.Unified.Vue/openapi.json", StringComparison.Ordinal)
                       || relative.Equals(".env.example", StringComparison.Ordinal)
                       || relative.StartsWith("docker-compose", StringComparison.Ordinal)
                       || relative.Contains("appsettings", StringComparison.OrdinalIgnoreCase)
                       || relative.EndsWith("Database.json", StringComparison.Ordinal)
                       || relative.EndsWith("launchSettings.json", StringComparison.Ordinal);
            });
    }

    // 只识别本仓未跟踪的单一 Sonar 扫描器输入。若该文件纳入版本控制，恢复逐词扫描。
    private static bool IsGeneratedScannerInput(string relative, HashSet<string> tracked)
    {
        return relative == "GameFrameX.Admin.Unified.Api/.sonarqube/out/ScannerEngineInput.json" && !tracked.Contains(relative);
    }

    [Fact]
    public void ScannerInput_OnlyExactUntrackedGeneratedPathIsExcluded()
    {
        const string generated = "GameFrameX.Admin.Unified.Api/.sonarqube/out/ScannerEngineInput.json";
        var tracked = new HashSet<string>(StringComparer.Ordinal);
        Assert.True(IsGeneratedScannerInput(generated, tracked));
        Assert.False(IsGeneratedScannerInput("GameFrameX.Admin.Unified.Api/src/ScannerEngineInput.json", tracked));
        Assert.False(IsGeneratedScannerInput(generated + ".cs", tracked));
        Assert.False(IsGeneratedScannerInput("other/" + generated, tracked));
        tracked.Add(generated);
        Assert.False(IsGeneratedScannerInput(generated, tracked));
    }

    private static IReadOnlyList<string> ListTrackedPaths(string repositoryRoot)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "ls-files",
            WorkingDirectory = repositoryRoot,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using (var process = Process.Start(startInfo)!)
        {
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, "git ls-files 执行失败，退出码 " + process.ExitCode);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }

    internal static string GetGitRepositoryRoot()
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "rev-parse --show-toplevel",
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using (var process = Process.Start(startInfo)!)
        {
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0 && output.Length > 0, "git rev-parse --show-toplevel 执行失败");
            return output;
        }
    }
}