using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;

/// <summary>
/// Admin → 游戏服履约通知协议 v1 的常量、线格式与签名字串。两端（Admin 与游戏服）都按本定义实现，签名覆盖原始请求体字节。
/// </summary>
/// <remarks>
/// Constants, wire formats and the signing string of the Admin → game-server fulfillment protocol v1.
/// Both sides (Admin and the game server) implement this definition, and the signature covers the raw request body bytes.
/// </remarks>
public static class PurchaseOrderFulfillmentProtocol
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public const string Version = "1";

    /// <summary>履约通知路径（游戏服 HTTP 路由 purchase_order_fulfill）。</summary>
    /// <remarks>Fulfillment notification path (game-server HTTP route purchase_order_fulfill).</remarks>
    public const string FulfillPath = "/game/api/purchase_order_fulfill";

    /// <summary>回执查询路径（游戏服 HTTP 路由 purchase_order_receipt）。</summary>
    /// <remarks>Receipt query path (game-server HTTP route purchase_order_receipt).</remarks>
    public const string ReceiptPath = "/game/api/purchase_order_receipt";

    /// <summary>协议头：版本。</summary>
    /// <remarks>Header: version.</remarks>
    public const string ProtocolHeader = "X-Fulfill-Protocol";

    /// <summary>协议头：签名密钥标识。</summary>
    /// <remarks>Header: signing key identifier.</remarks>
    public const string KidHeader = "X-Fulfill-Kid";

    /// <summary>协议头：时间戳（UTC Unix 秒）。</summary>
    /// <remarks>Header: timestamp (UTC Unix seconds).</remarks>
    public const string TimestampHeader = "X-Fulfill-Timestamp";

    /// <summary>协议头：随机数（32 位十六进制）。</summary>
    /// <remarks>Header: nonce (32 hex characters).</remarks>
    public const string NonceHeader = "X-Fulfill-Nonce";

    /// <summary>协议头：目标作用域 applicationId:areaId:env。</summary>
    /// <remarks>Header: target scope applicationId:areaId:env.</remarks>
    public const string TargetHeader = "X-Fulfill-Target";

    /// <summary>协议头：Base64 编码的 DER ECDSA P-256 签名。</summary>
    /// <remarks>Header: Base64-encoded DER ECDSA P-256 signature.</remarks>
    public const string SignatureHeader = "X-Fulfill-Signature";

    /// <summary>应答码：已持久授予（首次）。</summary>
    /// <remarks>Response code: persisted grant (first time).</remarks>
    public const int CodeGranted = 0;

    /// <summary>应答码：此前已持久授予，返回同一回执（幂等重放）。</summary>
    /// <remarks>Response code: already persisted earlier, same receipt returned (idempotent replay).</remarks>
    public const int CodeAlreadyGranted = 1;

    /// <summary>应答码：查无记录；不是终局未发，调用方须稍后重试或核对。</summary>
    /// <remarks>Response code: no record; not a final negative, the caller must retry or verify later.</remarks>
    public const int CodeUnknown = 2;

    /// <summary>应答码：通知未通过校验（签名、目标、金额、摘要等），未授予。</summary>
    /// <remarks>Response code: notification rejected by validation (signature, target, amount, digest), nothing granted.</remarks>
    public const int CodeRejected = 3;

    /// <summary>应答码：需人工核对（过季、互斥占位、目录缺失等），已付意图保留。</summary>
    /// <remarks>Response code: needs manual review (expired season, exclusive placeholder, missing catalog); the paid intent is kept.</remarks>
    public const int CodeNeedsReview = 4;

    /// <summary>
    /// 组装待签名字串：v1、kid、时间戳、随机数、目标、方法、路径与请求体 SHA-256 逐行排列。
    /// </summary>
    /// <remarks>
    /// Builds the string to sign: v1, kid, timestamp, nonce, target, method, path and the body SHA-256, one per line.
    /// </remarks>
    /// <param name="kid">密钥标识 / Key identifier</param>
    /// <param name="timestamp">UTC Unix 秒 / UTC Unix seconds</param>
    /// <param name="nonce">随机数 / Nonce</param>
    /// <param name="target">目标作用域 / Target scope</param>
    /// <param name="method">HTTP 方法 / HTTP method</param>
    /// <param name="path">请求路径 / Request path</param>
    /// <param name="body">原始请求体字节 / Raw request body bytes</param>
    /// <returns>待签名字串 / String to sign</returns>
    public static string BuildSigningString(string kid, long timestamp, string nonce, string target, string method, string path, ReadOnlySpan<byte> body)
    {
        var builder = new StringBuilder();
        builder.Append(Version).Append('\n');
        builder.Append(kid).Append('\n');
        builder.Append(timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        builder.Append(nonce).Append('\n');
        builder.Append(target).Append('\n');
        builder.Append(method).Append('\n');
        builder.Append(path).Append('\n');
        builder.Append(Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant());
        return builder.ToString();
    }

    /// <summary>
    /// 组装目标作用域 applicationId:areaId:env。
    /// </summary>
    /// <remarks>
    /// Builds the target scope applicationId:areaId:env.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="areaId">区服主键 / Area primary key</param>
    /// <param name="environment">交易环境 / Trade environment</param>
    /// <returns>目标作用域字符串 / Target scope string</returns>
    public static string BuildTarget(long applicationId, long areaId, string environment)
    {
        return applicationId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
               + areaId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + environment;
    }

    /// <summary>
    /// 生成 16 字节随机数的 32 位十六进制表示。
    /// </summary>
    /// <remarks>
    /// Generates a 32-character hex nonce from 16 random bytes.
    /// </remarks>
    /// <returns>随机数 / Nonce</returns>
    public static string NewNonce()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    // 游戏服按签名原文读取 camelCase，回执禁止重复字段、未知字段和数字字符串。
    private static readonly JsonSerializerOptions WireJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>读取游戏服回执。</summary>
    public static PurchaseOrderFulfillAcknowledgement? ReadAcknowledgement(string body) =>
        JsonSerializer.Deserialize<PurchaseOrderFulfillAcknowledgement>(body, WireJson);

    /// <summary>
    /// 把对象序列化为紧凑 JSON 字节（按 Web 规则命名，null 值省略）。
    /// </summary>
    /// <remarks>
    /// Serializes an object into compact JSON bytes (Web naming policy, null values omitted).
    /// </remarks>
    /// <param name="value">待序列化对象 / Object to serialize</param>
    /// <returns>JSON 字节 / JSON bytes</returns>
    public static byte[] Serialize(object value)
    {
        return JsonSerializer.SerializeToUtf8Bytes(value, WireJson);
    }
}
