using GameFrameX.Core.SignatureAuth;
using GameFrameX.Foundation.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 在途订单分页游标：签名并编码上一页末条订单的创建时间、主键与签发时刻。游标不绑定任何服务端状态，
/// 只在配置的有效期内可被验证；换账号、角色、区、应用或环境后由作用域查询自然过滤，不需要在游标里携带身份。
/// </summary>
public sealed class GamePlayerOrderCursorCodec
{
    private const int MinKeyLength = 32;

    private readonly GamePlayerOrderOptions _options;
    private readonly TimeProvider _clock;

    public GamePlayerOrderCursorCodec(GamePlayerOrderOptions options, TimeProvider clock)
    {
        _options = options;
        _clock = clock;
    }

    public bool IsConfigured => _options.CursorSigningKeys.Any(key => key.Length >= MinKeyLength);

    /// <summary>把上一页末条订单的排序键编码为游标。</summary>
    public string Encode(long createdTime, long orderId)
    {
        var payload = JsonHelper.SerializeToUtf8Bytes(new CursorPayload { CreatedTime = createdTime, OrderId = orderId, IssuedAt = _clock.GetUtcNow().ToUnixTimeSeconds() }, JsonSerializerOptions.Default);
        var signingKey = _options.CursorSigningKeys.Last(key => key.Length >= MinKeyLength);
        return Base64Url(payload) + "." + Base64Url(Hmac(signingKey, payload));
    }

    public bool TryDecode(string cursor, out long createdTime, out long orderId)
    {
        createdTime = 0;
        orderId = 0;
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

        // 只接受编码器生成的标准形式，拒绝同一游标的其他文本表示。
        if (!string.Equals(cursor[..separator], Base64Url(payload), StringComparison.Ordinal) ||
            !string.Equals(cursor[(separator + 1)..], Base64Url(signature), StringComparison.Ordinal))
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
            if (decoded == null || decoded.Version != 1 || decoded.OrderId <= 0)
            {
                return false;
            }

            var now = _clock.GetUtcNow().ToUnixTimeSeconds();
            if (decoded.IssuedAt <= 0 || now - decoded.IssuedAt > Math.Max(1, _options.CursorLifetimeMinutes) * 60L)
            {
                return false;
            }

            createdTime = decoded.CreatedTime;
            orderId = decoded.OrderId;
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

        public long CreatedTime { get; set; }

        public long OrderId { get; set; }

        public long IssuedAt { get; set; }
    }
}
