using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// 履约协议的非对称签名：Admin 持有 ECDSA P-256 私钥签发，游戏服按 kid 保存公钥验证；与平台签名密钥、客户端会话密钥相互独立。
/// </summary>
/// <remarks>
/// Asymmetric signing of the fulfillment protocol: Admin signs with an ECDSA P-256 private key and the game server verifies with the
/// public key of the kid; independent of platform signature keys and client session keys.
/// </remarks>
public static class PurchaseOrderFulfillmentCryptography
{
    /// <summary>
    /// 生成新的 P-256 密钥对（PKCS#8 私钥 PEM 与公钥 PEM）。
    /// </summary>
    /// <remarks>
    /// Generates a new P-256 key pair (PKCS#8 private PEM and public PEM).
    /// </remarks>
    /// <returns>新的密钥对 / New key pair</returns>
    public static PurchaseOrderFulfillmentKeyPair CreateKeyPair()
    {
        using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            return new PurchaseOrderFulfillmentKeyPair(key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
        }
    }

    /// <summary>
    /// 用私钥对 UTF-8 文本签名，返回 Base64 编码的 DER 签名。
    /// </summary>
    /// <remarks>
    /// Signs UTF-8 text with the private key and returns the Base64-encoded DER signature.
    /// </remarks>
    /// <param name="privateKeyPem">PKCS#8 私钥 PEM / PKCS#8 private PEM</param>
    /// <param name="content">待签文本 / Text to sign</param>
    /// <returns>Base64 DER 签名 / Base64 DER signature</returns>
    public static string Sign(string privateKeyPem, string content)
    {
        using (var key = ECDsa.Create())
        {
            key.ImportFromPem(privateKeyPem);
            return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        }
    }

    /// <summary>
    /// 用公钥验证 Base64 DER 签名。
    /// </summary>
    /// <remarks>
    /// Verifies a Base64 DER signature with the public key.
    /// </remarks>
    /// <param name="publicKeyPem">公钥 PEM / Public PEM</param>
    /// <param name="content">被签文本 / Signed text</param>
    /// <param name="signature">Base64 DER 签名 / Base64 DER signature</param>
    /// <returns>签名有效返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when the signature is valid; otherwise <c>false</c></returns>
    public static bool Verify(string publicKeyPem, string content, string signature)
    {
        try
        {
            using (var key = ECDsa.Create())
            {
                key.ImportFromPem(publicKeyPem);
                return key.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(signature), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
            }
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
