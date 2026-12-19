using GameFrameX.Foundation.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Core.SignatureAuth;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 分页游标的签发与校验：载荷为快照主键与偏移，附 HMAC-SHA256 签名；任何篡改、非本服务签发或密钥不匹配的游标都判无效。
/// </summary>
/// <remarks>
/// Issues and verifies page cursors. The payload carries the snapshot primary key and an offset with an HMAC-SHA256 signature;
/// any tampered cursor, cursor issued elsewhere or cursor signed with an unknown key is rejected as invalid.
/// </remarks>
public sealed class PurchaseOrderCursorCodec
{
    private const int MinKeyLength = 32;

    private readonly PurchaseOrderContractOptions _options;

    /// <summary>
    /// 以契约配置创建编解码器。
    /// </summary>
    /// <remarks>
    /// Creates the codec with the contract options.
    /// </remarks>
    /// <param name="options">契约配置 / Contract options</param>
    public PurchaseOrderCursorCodec(PurchaseOrderContractOptions options)
    {
        _options = options;
    }

    /// <summary>
    /// 是否配置了可用的签名密钥。
    /// </summary>
    /// <remarks>
    /// Whether a usable signing key is configured.
    /// </remarks>
    public bool IsConfigured => _options.CursorSigningKeys.Any(key => key.Length >= MinKeyLength);

    /// <summary>
    /// 签发游标。
    /// </summary>
    /// <remarks>
    /// Issues a cursor.
    /// </remarks>
    /// <param name="snapshotId">快照主键 / Snapshot primary key</param>
    /// <param name="offset">下一页起始偏移 / Start offset of the next page</param>
    /// <returns>不透明游标 / Opaque cursor</returns>
    public string Encode(long snapshotId, int offset)
    {
        var payload = JsonHelper.SerializeToUtf8Bytes(new CursorPayload { SnapshotId = snapshotId, Offset = offset }, JsonSerializerOptions.Default);
        var signingKey = _options.CursorSigningKeys.Last(key => key.Length >= MinKeyLength);
        return Base64Url(payload) + "." + Base64Url(Hmac(signingKey, payload));
    }

    /// <summary>
    /// 校验并解析游标。
    /// </summary>
    /// <remarks>
    /// Verifies and parses a cursor.
    /// </remarks>
    /// <param name="cursor">不透明游标 / Opaque cursor</param>
    /// <param name="snapshotId">解析出的快照主键 / Parsed snapshot primary key</param>
    /// <param name="offset">解析出的偏移 / Parsed offset</param>
    /// <returns>签名有效且载荷合法返回 <c>true</c>；否则返回 <c>false</c> / <c>true</c> when the signature is valid and the payload is well-formed; otherwise <c>false</c></returns>
    public bool TryDecode(string cursor, out long snapshotId, out int offset)
    {
        snapshotId = 0;
        offset = 0;
        var separator = cursor.LastIndexOf('.');
        if (separator <= 0 || separator == cursor.Length - 1)
        {
            return false;
        }

        byte[] payload;
        byte[] signature;
        try
        {
            payload = FromBase64Url(cursor[..separator]);
            signature = FromBase64Url(cursor[(separator + 1)..]);
        }
        catch (FormatException)
        {
            return false;
        }

        // 轮换期内任一密钥验证通过即可；比较使用固定时间，避免按字节泄露签名。
        var trusted = _options.CursorSigningKeys.Where(key => key.Length >= MinKeyLength)
            .Any(key => CryptographicOperations.FixedTimeEquals(Hmac(key, payload), signature));
        if (!trusted)
        {
            return false;
        }

        try
        {
            var decoded = JsonHelper.DeserializeFromUtf8Bytes<CursorPayload>(payload, JsonSerializerOptions.Default);
            if (decoded == null || decoded.Version != 1 || decoded.SnapshotId <= 0 || decoded.Offset < 0)
            {
                return false;
            }

            snapshotId = decoded.SnapshotId;
            offset = decoded.Offset;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static byte[] Hmac(string key, byte[] payload)
    {
        // HMAC 计算收口到共享的规范化请求构造器，与传输签名同一实现。
        return CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetString(payload));
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] FromBase64Url(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }

    private sealed class CursorPayload
    {
        public int Version { get; set; } = 1;

        public long SnapshotId { get; set; }

        public int Offset { get; set; }
    }
}
