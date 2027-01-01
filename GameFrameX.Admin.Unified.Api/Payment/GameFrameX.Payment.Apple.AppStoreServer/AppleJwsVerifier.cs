using GameFrameX.Foundation.Json;
using System.Collections.Concurrent;
using System.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Text.Json;

namespace GameFrameX.Payment.Apple.AppStoreServer;

/// <summary>
/// Apple App Store Server JWS 签名验证器。
/// 从 JWS header 提取 x5c 证书链，校验到 Apple Root CA，再验证 ECDSA 签名。
/// </summary>
/// <remarks>
/// Apple App Store Server JWS signature verifier.
/// Extracts the x5c certificate chain from the JWS header, validates it up to the Apple Root CA, and then verifies the ECDSA signature.
/// </remarks>
public static class AppleJwsVerifier
{
    internal static readonly JsonSerializerOptions ProtocolOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    static AppleJwsVerifier()
    {
        ProtocolOptions.MakeReadOnly(true);
    }

    /// <summary>
    /// 已解析的 Root CA 证书缓存，key 为原始证书内容字符串
    /// </summary>
    /// <remarks>
    /// Cache of parsed Root CA certificates, keyed by the raw certificate content string.
    /// </remarks>
    /// <value>已解析的 Root CA 证书缓存 / Cache of parsed Root CA certificates</value>
    private static readonly ConcurrentDictionary<string, X509Certificate2> _rootCaCache = new();

    /// <summary>
    /// 验证 Apple JWS 签名并返回解码后的 payload JSON 字符串（接受 PEM/Base64 DER 格式的 Root CA）。
    /// </summary>
    /// <remarks>
    /// Verifies the Apple JWS signature and returns the decoded payload JSON string (accepts the Root CA in PEM or Base64 DER format).
    /// <para>Passing the certificate content as <c>null</c> or whitespace throws <see cref="SecurityException"/>; the parsed certificate is cached, so the same content is parsed only once.</para>
    /// </remarks>
    /// <param name="jws">JWS 字符串（header.payload.signature） / JWS string (header.payload.signature)</param>
    /// <param name="rootCaContent">Apple Root CA 证书内容（PEM 格式或 Base64 编码 DER） / Apple Root CA certificate content (PEM format or Base64-encoded DER)</param>
    /// <returns>解码后的 payload JSON 字符串 / The decoded payload JSON string</returns>
    /// <exception cref="SecurityException">JWS 为空、格式非法、证书链校验失败或签名验证失败时抛出 / Thrown when the JWS is empty or malformed, the certificate chain validation fails, or the signature verification fails</exception>
    /// <exception cref="FormatException">证书内容既不含 PEM 头又不是合法 Base64 时抛出 / Thrown when the certificate content has no PEM header and is not valid Base64</exception>
    public static string VerifyAndDecode(string jws, string rootCaContent)
    {
        if (string.IsNullOrWhiteSpace(rootCaContent))
        {
            throw new SecurityException("Apple Root CA certificate content is empty");
        }

        var rootCa = _rootCaCache.GetOrAdd(rootCaContent, LoadCertificate);
        return VerifyAndDecode(jws, rootCa);
    }

    /// <summary>
    /// 验证 Apple JWS 签名并返回解码后的 payload JSON 字符串。
    /// </summary>
    /// <remarks>
    /// Verifies the Apple JWS signature and returns the decoded payload JSON string.
    /// <para>The header algorithm must be ES256 when present. The chain is built from the x5c leaf certificate with the remaining x5c entries as intermediates, trusted only against <paramref name="rootCa"/>, without checking revocation. Issuer, audience and lifetime of the token are not validated; only the signature is.</para>
    /// </remarks>
    /// <param name="jws">JWS 字符串（header.payload.signature） / JWS string (header.payload.signature)</param>
    /// <param name="rootCa">受信任的 Apple Root CA 证书 / Trusted Apple Root CA certificate</param>
    /// <returns>解码后的 payload JSON 字符串 / The decoded payload JSON string</returns>
    /// <exception cref="SecurityException">JWS 为空、格式非法、证书链校验失败或签名验证失败时抛出 / Thrown when the JWS is empty or malformed, the certificate chain validation fails, or the signature verification fails</exception>
    public static string VerifyAndDecode(string jws, X509Certificate2 rootCa)
    {
        if (string.IsNullOrWhiteSpace(jws))
        {
            throw new SecurityException("JWS is null or empty");
        }

        var parts = jws.Split('.');
        if (parts.Length != 3)
        {
            throw new SecurityException("Invalid JWS format: expected 3 parts");
        }

        // 1. 解码 header，提取 x5c 证书链
        string headerJson;
        try
        {
            headerJson = Base64UrlEncoder.Decode(parts[0]);
        }
        catch (Exception ex)
        {
            throw new SecurityException("Failed to decode JWS header", ex);
        }

        JwsHeader? header;
        try
        {
            header = JsonHelper.Deserialize<JwsHeader>(headerJson, ProtocolOptions);
        }
        catch (Exception ex)
        {
            throw new SecurityException("Failed to parse JWS header JSON", ex);
        }

        if (header?.X5c == null || header.X5c.Count == 0)
        {
            throw new SecurityException("No x5c certificate chain in JWS header");
        }

        if (!string.IsNullOrEmpty(header.Alg) && header.Alg != "ES256")
        {
            throw new SecurityException($"Unexpected JWS algorithm: {header.Alg}, expected ES256");
        }

        // 2. 从 x5c 加载证书
        List<X509Certificate2> certificates;
        try
        {
            certificates = header.X5c
                .Select(b64 => new X509Certificate2(Convert.FromBase64String(b64)))
                .ToList();
        }
        catch (Exception ex)
        {
            throw new SecurityException("Failed to parse x5c certificates", ex);
        }

        var leafCert = certificates[0];

        // 3. 校验证书链是否信任到 Apple Root CA
        try
        {
            using (var chain = new X509Chain())
            {
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(rootCa);

                // 自定义根信任模式下系统证书库被忽略；x5c 中除叶子外的证书只作为中间证书候选提供，不被视为受信任根。
                for (var i = 1; i < certificates.Count; i++)
                {
                    chain.ChainPolicy.ExtraStore.Add(certificates[i]);
                }

                if (!chain.Build(leafCert))
                {
                    var errors = string.Join("; ", chain.ChainStatus.Select(s => s.StatusInformation));
                    throw new SecurityException($"Certificate chain validation failed: {errors}");
                }
            }
        }
        finally
        {
            // 清理临时证书（leafCert 在签名验证后清理）
            for (var i = 1; i < certificates.Count; i++)
            {
                certificates[i].Dispose();
            }
        }

        // 4. 使用叶子证书公钥验证 JWS 签名
        try
        {
            using (var ecdsa = leafCert.GetECDsaPublicKey())
            {
                if (ecdsa == null)
                {
                    throw new SecurityException("Leaf certificate does not contain an ECDSA public key");
                }

                var securityKey = new ECDsaSecurityKey(ecdsa)
                {
                    CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
                };
                var parameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = false,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = securityKey
                };

                var handler = new JsonWebTokenHandler();
                var result = handler.ValidateToken(jws, parameters);

                if (!result.IsValid)
                {
                    throw new SecurityException("JWS signature verification failed", result.Exception);
                }
            }
        }
        finally
        {
            leafCert.Dispose();
        }

        // 5. 返回解码后的 payload
        return Base64UrlEncoder.Decode(parts[1]);
    }

    /// <summary>
    /// 自动识别格式并加载证书（PEM 或 Base64 DER）。
    /// </summary>
    /// <remarks>
    /// Detects the format and loads the certificate (PEM or Base64 DER).
    /// <para>Content containing a BEGIN CERTIFICATE marker is read as PEM; anything else is treated as Base64 DER.</para>
    /// </remarks>
    /// <param name="content">证书内容 / Certificate content</param>
    /// <returns>已加载的证书 / The loaded certificate</returns>
    /// <exception cref="FormatException">内容不含 PEM 标记且不是合法 Base64 时抛出 / Thrown when the content has no PEM marker and is not valid Base64</exception>
    private static X509Certificate2 LoadCertificate(string content)
    {
        var trimmed = content.Trim();

        if (trimmed.Contains("BEGIN CERTIFICATE"))
        {
            return X509Certificate2.CreateFromPem(trimmed);
        }

        return X509CertificateLoader.LoadCertificate(Convert.FromBase64String(trimmed));
    }

    private class JwsHeader
    {
        public string Alg { get; set; } = null!;

        public List<string> X5c { get; set; } = null!;
    }
}