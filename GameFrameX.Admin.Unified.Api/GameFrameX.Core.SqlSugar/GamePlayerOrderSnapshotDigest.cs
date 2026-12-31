using System.Security.Cryptography;
using System.Text;

namespace GameFrameX.Core.SqlSugar;

/// <summary>建单、履约和存量快照迁移共享相同的原文校验规则。</summary>
public static class GamePlayerOrderSnapshotDigest
{
    public const string Prefix = "v2:";

    public static bool IsVerified(string? content, string? digest)
    {
        var expected = digest?.Trim();
        return !string.IsNullOrWhiteSpace(content) && expected != null &&
               expected.StartsWith(Prefix, StringComparison.Ordinal) &&
               expected.Length == Prefix.Length + 64 &&
               string.Equals(expected[Prefix.Length..], Sha256Hex(content), StringComparison.OrdinalIgnoreCase);
    }

    public static string Compute(string content)
    {
        return Prefix + Sha256Hex(content);
    }

    public static string Sha256Hex(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
