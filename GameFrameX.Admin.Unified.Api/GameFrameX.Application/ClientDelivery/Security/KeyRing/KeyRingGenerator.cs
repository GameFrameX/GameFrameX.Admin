using System.Security.Cryptography;

namespace GameFrameX.Application.ClientDelivery.Security.KeyRing;

public static class KeyRingGenerator
{
    internal static string GenerateKid(string prefix, long now)
    {
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant();
        return $"{prefix}-{TimerHelper.TimestampSecondsToDateTime(now, true):yyyyMMddHHmmss}-{suffix}";
    }

    /// <summary>
    /// 生成密钥明文：32 字节 CSPRNG → 64 位小写 hex（URL/Header 安全，256-bit 熵）。
    /// </summary>
    public static string GenerateSecret()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    }
}
