using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GameFrameX.Core.Tests.Architecture;

// C267：传输签名规范统一守护测试。规范正文：gfx-doc/dev/signature/spec.md（唯一权威 spec）。
// 四条守护（防回潮）：
//   G1 HmacSignatureHelper 全部符号清零（规范 B 旧算法核心已随文件删除，不得复活）
//   G2 new HMACSHA256/HMACSHA1 构造仅允许 CanonicalRequestBuilder（全仓唯一 HMAC 实现）；
//      豁免：SignatureValidationMiddlewareTests（W 向量既有签名 helper，历史事实源）。
//      扫描范围：解决方案目录下名字以 GameFrameX. 开头的顶层产品目录，加上 Payment/（支付渠道工程；
//      C420 起微信小游戏签名源码位于其中的 GameFrameX.Payment.WechatMiniGame）。ObjectStorage/ 下腾讯云 COS v5
//      协议要求的 HMAC-SHA1（ObjectStorageSignHelper）按 C267 期外声明豁免，仍不在扫描域内；其余期外目录见
//      OutOfScopeDirectories。扫描域本身由 ScanScope_* 与 SolutionProjects_* 两条断言锁定，防再次漏扫。
//   G3 SignatureAuthentication* 整条 OpenAccess authentication scheme 链路清零（8 文件已删）
//   G4 禁止字符串序数比较签名（serverSign ==/!= sign 形态；字节级 FixedTimeEquals 是唯一比较方式）
public sealed class HmacSignatureGuardTests
{
    private static readonly string RepositoryRoot = GetRepositoryRoot();

    // G2 豁免：唯一实现 + 向量测试 helper
    private static readonly HashSet<string> HmacConstructorExemptions = new(StringComparer.Ordinal)
    {
        "GameFrameX.Core/SignatureAuth/CanonicalRequestBuilder.cs",
        "GameFrameX.Core.Tests/ClientApi/SignatureValidationMiddlewareTests.cs",
    };

    // 守护测试自身需要书写被守护的关键字（G1/G3），自引用豁免
    private const string GuardSelfPath = "GameFrameX.Core.Tests/Architecture/HmacSignatureGuardTests.cs";

    // 除 GameFrameX.* 顶层目录外，唯一按目录名纳入扫描域的顶层目录（支付渠道工程不带 GameFrameX. 前缀）
    private const string PaymentScopeDirectory = "Payment";

    // 小游戏签名源码自 C420 起位于 Payment/；按路径点名，文件改名或迁移时断言失败，提示同步更新
    private const string WeChatMiniGameSignaturePath = "Payment/GameFrameX.Payment.WechatMiniGame/WeChatMiniGameSignature.cs";
    private const string WeChatMiniGameOrderQueryClientPath = "Payment/GameFrameX.Payment.WechatMiniGame/WeChatMiniGameHttpOrderQueryClient.cs";

    // 期外目录：slnx 里不在扫描域内的顶层工程目录。新增顶层工程目录时，目录名要么以 GameFrameX. 开头自动进入扫描域，
    // 要么在这里显式登记并写明理由，否则 SolutionProjects_AreEitherScannedOrDeclaredOutOfScope 失败。
    // 登记只表示当前不扫描，是否日后纳入由主理人另行决定。
    private static readonly HashSet<string> OutOfScopeDirectories = new(StringComparer.Ordinal)
    {
        // 腾讯云 COS v5 协议要求的 HMAC-SHA1（ObjectStorageSignHelper），沿用 C267 期外声明豁免。
        "ObjectStorage",
        // AdMob 与 UnityAds 第三方回调的签名串格式各异；HMAC 计算已收口到 CanonicalRequestBuilder，目录内不自带 HMAC 实现。
        "Advertisement",
        // 签名在 SMTP 与腾讯云 SES 的 SDK 内完成，不在 C267 守护范围。
        "Email",
    };

    [Fact]
    public void G1_HmacSignatureHelper_AllReferencesRemoved()
    {
        var offenders = EnumerateProductSources()
                        .Where(f => f != GuardSelfPath)
                        .Where(f => File.ReadAllText(Path.Combine(RepositoryRoot, f)).Contains("HmacSignatureHelper"))
                        .ToList();
        AssertNoOffenders(offenders, "G1 HmacSignatureHelper 不得复活");
    }

    [Fact]
    public void G2_HmacConstructor_OnlyAllowedInCanonicalRequestBuilder()
    {
        var pattern = new Regex(@"new\s+HMACSHA(256|1)?\s*\(", RegexOptions.Compiled);
        var offenders = EnumerateProductSources()
                        .Where(f => !HmacConstructorExemptions.Contains(f))
                        .Where(f => pattern.IsMatch(File.ReadAllText(Path.Combine(RepositoryRoot, f))))
                        .ToList();
        AssertNoOffenders(offenders, "G2 HMAC 构造只允许出现在豁免清单内的文件");
    }

    [Fact]
    public void G3_SignatureAuthenticationScheme_FullyRemoved()
    {
        var offenders = EnumerateProductSources()
                        .Where(f => f != GuardSelfPath)
                        .Where(f => File.ReadAllText(Path.Combine(RepositoryRoot, f)).Contains("SignatureAuthentication"))
                        .ToList();
        AssertNoOffenders(offenders, "G3 SignatureAuthentication 链路不得复活");
    }

    [Fact]
    public void G4_StringOrdinalSignatureCompare_Forbidden()
    {
        var pattern = new Regex(@"serverSign\s*(==|!=)\s*sign", RegexOptions.Compiled);
        var offenders = EnumerateProductSources()
                        .Where(f => pattern.IsMatch(File.ReadAllText(Path.Combine(RepositoryRoot, f))))
                        .ToList();
        AssertNoOffenders(offenders, "G4 禁止用字符串序数比较签名");
    }

    /// <summary>
    /// 断言没有违规文件；逐条输出完整相对路径——Assert.Empty 的集合预览会把长路径截断到 40 个字符，指不出具体文件。
    /// </summary>
    private static void AssertNoOffenders(List<string> offenders, string guard)
    {
        Assert.True(offenders.Count == 0, guard + "：发现违规文件" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void ScanScope_CoversEveryPaymentSourceFile()
    {
        var enumerated = EnumerateProductSources().ToHashSet(StringComparer.Ordinal);
        var onDisk = new DirectoryInfo(Path.Combine(RepositoryRoot, PaymentScopeDirectory))
                     .EnumerateFiles("*.cs", SearchOption.AllDirectories)
                     .Select(file => ToRelativePath(file.FullName))
                     .Where(path => !IsBuildOutput(path))
                     .ToList();

        Assert.NotEmpty(onDisk);
        var missing = onDisk.Where(path => !enumerated.Contains(path)).ToList();
        Assert.True(missing.Count == 0, "Payment/ 下的源文件不在守护扫描域内（G1–G4 会漏扫）：" + string.Join(", ", missing));
        Assert.Contains(WeChatMiniGameSignaturePath, enumerated);
        Assert.Contains(WeChatMiniGameOrderQueryClientPath, enumerated);
    }

    [Fact]
    public void SolutionProjects_AreEitherScannedOrDeclaredOutOfScope()
    {
        var projectDirectories = XDocument.Load(Path.Combine(RepositoryRoot, "GameFrameX.Admin.Unified.slnx"))
                                     .Descendants("Project")
                                     .Select(project => project.Attribute("Path")?.Value)
                                     .Where(path => !string.IsNullOrWhiteSpace(path))
                                     .Select(path => path!.Split('\\', '/')[0])
                                     .ToList();

        Assert.Contains(PaymentScopeDirectory, projectDirectories);
        var unregistered = projectDirectories
                           .Where(directory => !IsScanScopeDirectory(directory) && !OutOfScopeDirectories.Contains(directory))
                           .Distinct(StringComparer.Ordinal)
                           .ToList();
        Assert.True(unregistered.Count == 0,
            "slnx 出现未登记的顶层工程目录，签名守护会漏扫它：让目录名以 GameFrameX. 开头进入扫描域，"
            + "或在 OutOfScopeDirectories 登记并写明理由：" + string.Join(", ", unregistered));
    }

    /// <summary>
    /// 枚举扫描域内的全部 .cs 源文件（相对路径，/ 分隔；排除 obj/bin 构建产物）：
    /// 解决方案目录下名字以 GameFrameX. 开头的顶层产品目录，以及 Payment/。
    /// </summary>
    private static IEnumerable<string> EnumerateProductSources()
    {
        var root = new DirectoryInfo(RepositoryRoot);
        foreach (var projectDir in root.EnumerateDirectories().Where(directory => IsScanScopeDirectory(directory.Name)))
        {
            foreach (var file in projectDir.EnumerateFiles("*.cs", SearchOption.AllDirectories))
            {
                var relative = ToRelativePath(file.FullName);
                if (IsBuildOutput(relative))
                {
                    continue;
                }

                yield return relative;
            }
        }
    }

    /// <summary>扫描域的顶层目录：名字以 GameFrameX. 开头，或是按名纳入的 Payment。</summary>
    private static bool IsScanScopeDirectory(string directoryName)
    {
        return directoryName.StartsWith("GameFrameX.", StringComparison.Ordinal) || directoryName == PaymentScopeDirectory;
    }

    private static string ToRelativePath(string fullPath)
    {
        return Path.GetRelativePath(RepositoryRoot, fullPath).Replace(Path.DirectorySeparatorChar, '/');
    }

    private static bool IsBuildOutput(string relativePath)
    {
        var segments = relativePath.Split('/');
        return segments.Contains("obj") || segments.Contains("bin");
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
    }
}