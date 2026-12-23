using System.Diagnostics;
using System.Text.RegularExpressions;

namespace GameFrameX.Core.Tests.Architecture;

//  阻断测试：租户与 AppId 作用域全面物理清除后，防止残留回潮。
// 依据：parallel-contract.md -、 R2/R3/R4 与 evidence-audit/residual-scan.py 同口径。
//
// 扫描范围：
// 1. GameFrameX.Admin.Unified.Api/**（生产代码、实体、数据库模型、测试源码、slnx/csproj/props）；
// 2. GameFrameX.Admin.Unified.Vue/src/** 与 openapi.json；
// 3. 运行时配置：.env.example、docker-compose*.yml、appsettings*.json、Database.json、launchSettings.json。
//
// 白名单机制：本目录 LegacyScopeResidualWhitelist.tsv，每行 path_glob<TAB>token<TAB>reason；
// 命中必须同时满足路径 glob 与 token 全字匹配（：按 token 精确匹配，不允许整行或整目录放行）。
// 只允许 .5 第三方原生名称、 断代说明、 游戏服协议镜像、 旧字段/旧路径负向测试。
//
// R4：除文件内容外，还扫描 git 跟踪文件路径——路径含 tenant 即失败（白名单除外）。
// ：正则先匹配最长 token（GameAppId 先于 AppId），GameApp* 其它产品名不命中本正则。
public sealed class LegacyScopeResidualGuardTests
{
    private static readonly Regex ResidualTokenRegex = new(
        "AsTenant|ITenant|TenantTable|GameAppId|gameAppId|AppId|appId|app_id|tenant_|Tenant|tenant",
        RegexOptions.Compiled);

    [Fact]
    public void InScopeSources_ContainNoUnwhitelistedTenantOrAppIdResiduals()
    {
        var repositoryRoot = GetGitRepositoryRoot();
        var whitelist = LoadWhitelist(GetWhitelistPath(repositoryRoot));
        // 全量计数，诊断仅保留有限位置。超长压缩文件不能被每个匹配重复拼接进断言。
        var contracts = LoadContracts(repositoryRoot);
        long violationCount = 0;
        var violations = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var file in EnumerateInScopeFiles(repositoryRoot))
        {
            var relativePath = Path.GetRelativePath(repositoryRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                foreach (Match match in ResidualTokenRegex.Matches(lines[index]))
                {
                    if (!IsWhitelisted(relativePath, match.Value, whitelist) &&
                        !ConsumeContract(contracts, relativePath, index + 1, match.Value, lines[index]))
                    {
                        violationCount++;
                        var group = $"{relativePath} {match.Value}";
                        counts[group] = counts.GetValueOrDefault(group) + 1;
                        if (violations.Count < 200)
                            { violations.Add($"{relativePath}:{index + 1}:{match.Index + 1}: {match.Value}"); }
                    }
                }
            }
        }

        Assert.Empty(contracts);
        Assert.True(violationCount == 0, $"发现 {violationCount} 处未登记的 Tenant/AppId 残留，最多显示 200 处：\n" + string.Join("\n", counts.OrderByDescending(x => x.Value).Take(100)) + "\n" + string.Join("\n", violations));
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

    [Fact]
    public void WhitelistEntries_HavePathTokenAndReason()
    {
        var entries = LoadWhitelist(GetWhitelistPath(GetGitRepositoryRoot()));
        Assert.NotEmpty(entries);
        Assert.All(entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.PathGlob));
            Assert.False(string.IsNullOrWhiteSpace(entry.TokenPattern));
            Assert.False(string.IsNullOrWhiteSpace(entry.Reason));
        });
    }

    private static IEnumerable<string> EnumerateInScopeFiles(string root)
    {
        var tracked = ListTrackedPaths(root).ToHashSet(StringComparer.Ordinal);
        var excluded = new[] { ".git", ".codegraph", "bin", "obj", "node_modules", "dist", "coverage" };
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".ts", ".tsx", ".vue", ".js", ".mjs", ".json", ".yml", ".yaml", ".props", ".targets",
            ".csproj", ".slnx",
        };
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                              .Any(part => excluded.Contains(part, StringComparer.Ordinal))
                          && (extensions.Contains(Path.GetExtension(path))
                              || Path.GetFileName(path).StartsWith(".env", StringComparison.Ordinal)))
            .Where(path =>
            {
                var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (IsGeneratedScannerInput(relative, tracked)) { return false; }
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
    private static bool IsGeneratedScannerInput(string relative, HashSet<string> tracked) =>
        relative == "GameFrameX.Admin.Unified.Api/.sonarqube/out/ScannerEngineInput.json" && !tracked.Contains(relative);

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
            UseShellExecute = false,
        };
        using (var process = Process.Start(startInfo)!)
        {
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, "git ls-files 执行失败，退出码 " + process.ExitCode);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }

    private static IReadOnlyList<WhitelistEntry> LoadWhitelist(string path)
    {
        return File.ReadAllLines(path)
            .Where(line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith("#", StringComparison.Ordinal))
            .Select(line => line.Split('\t', 3))
            .Select(fields =>
            {
                Assert.Equal(3, fields.Length);
                return new WhitelistEntry(fields[0], fields[1], fields[2]);
            })
            .ToList();
    }

    private static bool IsWhitelisted(string relativePath, string token, IReadOnlyList<WhitelistEntry> whitelist)
    {
        return whitelist.Any(entry =>
            GlobMatch(relativePath, entry.PathGlob)
            && Regex.IsMatch(token, "^(?:" + entry.TokenPattern + ")$", RegexOptions.IgnoreCase));
    }

    private static bool GlobMatch(string value, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern)
            .Replace("\\*\\*/", "(?:.*/)?")
            .Replace("\\*\\*", ".*")
            .Replace("\\*", "[^/]*") + "$";
        return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase);
    }

    private static string GetGitRepositoryRoot()
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "rev-parse --show-toplevel",
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using (var process = Process.Start(startInfo)!)
        {
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0 && output.Length > 0, "git rev-parse --show-toplevel 执行失败");
            return output;
        }
    }

    // 精确位置只可消费一次。移动、改用途、改大小写、超量或已删除均失败。
    private static Dictionary<string, int> LoadContracts(string root)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(Path.Combine(Path.GetDirectoryName(GetWhitelistPath(root))!, "PaymentWireLocations.tsv")))
        {
            if (line.StartsWith("#", StringComparison.Ordinal)) { continue; }
            var parts = line.Split('\t');
            Assert.Equal(6, parts.Length);
            Assert.False(string.IsNullOrWhiteSpace(parts[4]));
            result.Add(ContractKey(parts[0], int.Parse(parts[1]), parts[2], parts[5]), int.Parse(parts[3]));
        }
        return result;
    }

    private const string HistoricalDirectory = "GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/JsonMigration/";

    private static bool IsHistoricalSample(string path) => path is
        HistoricalDirectory + "JsonHelperMigrationParityTests.cs" or
        HistoricalDirectory + "JsonSerializerOptionsConsolidationTests.cs" or
        HistoricalDirectory + "PaymentConfigProtocolTests.cs";

    private static string ContractKey(string path, int line, string token, string source) =>
        $"{path}\t{line}\t{token}\t{(IsHistoricalSample(path) ? source : source.Trim())}";

    private static bool ConsumeContract(Dictionary<string, int> remaining, string path, int line, string token, string source)
    {
        if (source.Length > 2048) { return false; }
        var key = ContractKey(path, line, token, source);
        if (!remaining.TryGetValue(key, out var count) || count <= 0) { return false; }
        if (count == 1) { remaining.Remove(key); }
        else { remaining[key] = count - 1; }
        return true;
    }

    [Fact]
    public void PaymentWireLocations_RejectMovedInternalExtraAndStaleUses()
    {
        var sites = LoadContracts(GetGitRepositoryRoot());
        Assert.NotEmpty(sites);
        foreach (var entry in sites.ToArray())
        {
            var fields = entry.Key.Split('\t');
            var line = int.Parse(fields[1]);
            Assert.False(ConsumeContract(sites, fields[0] + ".cs", line, fields[2], fields[3]));
            Assert.False(ConsumeContract(sites, fields[0], line + 1, fields[2], fields[3]));
            Assert.False(ConsumeContract(sites, fields[0], line, fields[2], "var appId = 1;"));
            Assert.False(ConsumeContract(sites, fields[0], line, fields[2].ToUpperInvariant(), fields[3]));
            Assert.False(ConsumeContract(sites, fields[0], line, fields[2], fields[3] + " appId"));
            Assert.Contains(entry.Key, sites.Keys);
            for (var i = 0; i < entry.Value; ++i)
                { Assert.True(ConsumeContract(sites, fields[0], line, fields[2], fields[3])); }
            Assert.False(ConsumeContract(sites, fields[0], line, fields[2], fields[3]));
        }
        Assert.Empty(sites);
    }

    [Fact]
    public void HistoricalSites_RejectByteTypeAndPositionMutations()
    {
        var sites = LoadContracts(GetGitRepositoryRoot());
        var historical = sites.Keys.Where(key => IsHistoricalSample(key.Split('\t')[0])).ToArray();
        Assert.Equal(5, historical.Length);
        foreach (var key in historical)
        {
            var fields = key.Split('\t');
            var line = int.Parse(fields[1]);
            var source = fields[3];
            Assert.Equal(1, sites[key]);
            Assert.Equal(fields[2], Assert.Single(ResidualTokenRegex.Matches(source).Cast<Match>()).Value);
            var changedType = source.Replace("string", "object").Replace("new[]", "new object[]");
            Assert.NotEqual(source, changedType);
            foreach (var mutation in new[] { changedType, " " + source, source.Replace(fields[2], "ApplicationId"),
                         source.Replace(fields[2], fields[2] + fields[2]), source.Replace(fields[2], fields[2] == "AppId" ? "appId" : "AppId") })
                { Assert.False(ConsumeContract(sites, fields[0], line, fields[2], mutation)); }
            Assert.Equal(1, sites[key]);
        }
    }

    private static string GetWhitelistPath(string repositoryRoot)
    {
        var localPath = Path.Combine(repositoryRoot, "GameFrameX.Admin.Unified.Api", "GameFrameX.Core.Tests", "Architecture", "LegacyScopeResidualWhitelist.tsv");
        return File.Exists(localPath) ? localPath : throw new FileNotFoundException("C406 residual whitelist missing", localPath);
    }

    /// <summary>
    /// 白名单行（嵌套类型遵守 one-type-per-file 例外）。
    /// </summary>
    private sealed record WhitelistEntry(string PathGlob, string TokenPattern, string Reason);
}
