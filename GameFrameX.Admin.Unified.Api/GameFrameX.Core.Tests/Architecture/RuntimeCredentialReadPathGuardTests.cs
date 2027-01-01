using System.Text.RegularExpressions;

namespace GameFrameX.Core.Tests.Architecture;

// 这里只检查日志和异常中的敏感字段。实际解密行为由各凭证读取器的测试覆盖。
public sealed partial class RuntimeCredentialReadPathGuardTests
{
    private static readonly string[] GuardedReadPaths =
    {
        "GameFrameX.Core/Middleware/SignatureKeyResolver.cs",
        "GameFrameX.Core/Middleware/SessionKeyResolver.cs",
        "GameFrameX.Core/Middleware/RuntimeKeyMaterialCache.cs",
        "GameFrameX.Client.Api/Services/GameLoginTicket/GameLoginTicketKeyResolver.cs",
        "GameFrameX.Client.Api/Services/ClientApiOptions/ClientApiOptionsProvider.cs",
        "GameFrameX.Client.Api/Services/Email/EmailSender.cs",
        "GameFrameX.Client.Api/Integrations/Payment/PaymentOptionSettingProvider.cs",
        "GameFrameX.Hub.Api/Middleware/GameAppOpenAccessAuthMiddleware.cs",
        "GameFrameX.Application/Platform/OpenAccess/SystemOpenAccessService.cs"
    };

    /// <summary>
    /// 明文零泄漏扫描的敏感字段名（读取点内解密操作的目标列）。
    /// </summary>
    private static readonly string[] SensitiveFieldNames =
    {
        "FromEmailSecretId", "FromEmailSecretKey", "AccessSecret", "SigningSecret", "VerificationKeys", "PrivateKeyPem", "SigningKey"
    };

    /// <summary>
    /// 日志 / 异常语句捕获（粗粒度）：LogHelper.Xxx(...) / Console.WriteLine(...) / throw new XxxException(...) 的参数区段。
    /// </summary>
    [GeneratedRegex(@"(?:LogHelper\.\w+|Console\.WriteLine|throw new \w+Exception)\s*\((?<arguments>[^;]*?)\)", RegexOptions.ExplicitCapture)]
    private static partial Regex LogOrThrowStatementRegex();

    [Fact]
    public void CredentialReadPaths_DecryptedFieldsNeverReachLogOrThrowStatements()
    {
        var repositoryRoot = GetRepositoryRoot();
        var violations = new List<string>();
        foreach (var relativePath in GuardedReadPaths)
        {
            var source = File.ReadAllText(Path.Combine(repositoryRoot, relativePath));
            foreach (Match statement in LogOrThrowStatementRegex().Matches(source))
            {
                foreach (var fieldName in SensitiveFieldNames)
                {
                    if (statement.Groups["arguments"].Value.Contains(fieldName, StringComparison.Ordinal))
                    {
                        violations.Add($"{relativePath} 日志/异常语句携带敏感字段 {fieldName}。");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, "解密后的敏感凭证泄漏进日志/异常语句：\n" + string.Join("\n", violations));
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