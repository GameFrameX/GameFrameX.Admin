using System.Security.Cryptography;
using System.Text;
using GameFrameX.Core.Service.Business;
using Microsoft.Extensions.Caching.Memory;

namespace GameFrameX.Core.Middleware;

/// <summary>有界缓存解密材料；启用、撤销和租约状态仍由每次定点查询核对。</summary>
internal static class RuntimeKeyMaterialCache
{
    private static readonly MemoryCache Materials = new(new MemoryCacheOptions { SizeLimit = 1024 });

    private static readonly object CacheLock = new();

    internal static string Decrypt(string storedSecret)
    {
        return Decrypt(storedSecret, out _);
    }

    internal static string Decrypt(string storedSecret, out bool cacheHit)
    {
        cacheHit = false;
        if (!SecretCrypto.IsEncrypted(storedSecret))
        {
            return storedSecret;
        }

        var environmentKey = SecretCrypto.RequireEncryptionKey();
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(environmentKey + "\0" + storedSecret)));
        if (Materials.TryGetValue(fingerprint, out Lazy<string>? cached) && cached is { IsValueCreated: true })
        {
            cacheHit = true;
            return cached.Value;
        }

        Lazy<string> material;
        // 只在登记缓存项时持锁。相同凭据共用一次解密，不同凭据可并行解密。
        lock (CacheLock)
        {
            if (Materials.TryGetValue(fingerprint, out Lazy<string>? existing) && existing != null)
            {
                material = existing;
                cacheHit = existing.IsValueCreated;
            }
            else
            {
                material = new Lazy<string>(() => SecretCrypto.DecryptEncryptedValue(storedSecret, environmentKey));
                Materials.Set(fingerprint, material, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    SlidingExpiration = TimeSpan.FromMinutes(10)
                });
            }
        }

        try
        {
            return material.Value;
        }
        catch
        {
            // Lazy 会保留异常。只移除本次失败的实例，不影响已经开始的重试。
            lock (CacheLock)
            {
                if (ReferenceEquals(Materials.Get(fingerprint), material))
                {
                    Materials.Remove(fingerprint);
                }
            }

            throw;
        }
    }
}
