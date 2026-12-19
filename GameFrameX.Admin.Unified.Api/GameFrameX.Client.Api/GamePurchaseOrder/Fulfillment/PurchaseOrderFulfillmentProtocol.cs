using GameFrameX.Foundation.Json;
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
        JsonHelper.Deserialize<PurchaseOrderFulfillAcknowledgement>(body, WireJson);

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
        return JsonHelper.SerializeToUtf8Bytes(value, WireJson);
    }
}

/// <summary>
/// 履约通知请求体：一笔已确认支付对应的唯一待发意图及其不可变快照。
/// </summary>
/// <remarks>
/// Fulfillment notification body: the unique delivery intent of one confirmed payment and its immutable snapshot.
/// </remarks>
public sealed class PurchaseOrderFulfillNotification
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>稳定事件号，同一意图的每次重投相同。</summary>
    /// <remarks>Stable event identifier, identical on every redelivery of the same intent.</remarks>
    public string EventId { get; set; } = string.Empty;

    /// <summary>操作类型，固定为 purchase。</summary>
    /// <remarks>Operation type, always purchase.</remarks>
    public string Operation { get; set; } = "purchase";

    /// <summary>应用主键（十进制字符串）。</summary>
    /// <remarks>Application primary key as a decimal string.</remarks>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>区服主键（十进制字符串）。</summary>
    /// <remarks>Area primary key as a decimal string.</remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>交易环境。</summary>
    /// <remarks>Trade environment.</remarks>
    public string Env { get; set; } = string.Empty;

    /// <summary>账号（十进制字符串）。</summary>
    /// <remarks>Account as a decimal string.</remarks>
    public string AccountId { get; set; } = string.Empty;

    /// <summary>角色（十进制字符串）。</summary>
    /// <remarks>Role as a decimal string.</remarks>
    public string PlayerId { get; set; } = string.Empty;

    /// <summary>公开单号。</summary>
    /// <remarks>Public order identifier.</remarks>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>待发意图键。</summary>
    /// <remarks>Delivery intent key.</remarks>
    public string FulfillmentKey { get; set; } = string.Empty;

    /// <summary>渠道交易号引用。</summary>
    /// <remarks>Channel transaction reference.</remarks>
    public string? ProviderTransactionRef { get; set; }

    /// <summary>支付渠道。</summary>
    /// <remarks>Payment channel.</remarks>
    public string Channel { get; set; } = string.Empty;

    /// <summary>商品编号。</summary>
    /// <remarks>Product identifier.</remarks>
    public string ProductId { get; set; } = string.Empty;

    /// <summary>报价键。</summary>
    /// <remarks>Offer key.</remarks>
    public string OfferKey { get; set; } = string.Empty;

    /// <summary>商品类型，决定游戏服的发放解释器。</summary>
    /// <remarks>Product type deciding the game-server grant interpreter.</remarks>
    public string ProductType { get; set; } = string.Empty;

    /// <summary>权威金额（整数最小货币单位）。</summary>
    /// <remarks>Authoritative amount in integer minor currency units.</remarks>
    public long AmountMinor { get; set; }

    /// <summary>ISO 4217 币种。</summary>
    /// <remarks>ISO 4217 currency.</remarks>
    public string Currency { get; set; } = string.Empty;

    /// <summary>建单时的目录版本。</summary>
    /// <remarks>Catalog version at creation time.</remarks>
    public string CatalogVersion { get; set; } = string.Empty;

    /// <summary>目录商品清单摘要。</summary>
    /// <remarks>Catalog item list digest.</remarks>
    public string CatalogDigest { get; set; } = string.Empty;

    /// <summary>冻结期次；不分期为空。</summary>
    /// <remarks>Frozen season; null for non-seasonal items.</remarks>
    public string? SeasonId { get; set; }
    public long SeasonStartAt { get; set; }
    public long SeasonEndAt { get; set; }
    public long PaymentObservedAt { get; set; }


    /// <summary>规范化选择项；没有为空。</summary>
    /// <remarks>Canonical selection; null when absent.</remarks>
    public JsonElement? Selection { get; set; }

    /// <summary>不可变发放规格。</summary>
    /// <remarks>Immutable grant specification.</remarks>
    public JsonElement GrantSpec { get; set; }

    /// <summary>发放规格摘要。</summary>
    /// <remarks>Grant specification digest.</remarks>
    public string GrantDigest { get; set; } = string.Empty;

    /// <summary>支付确认时间（UTC Unix 秒）。</summary>
    /// <remarks>Payment confirmation time (UTC Unix seconds).</remarks>
    public long PaidAt { get; set; }
}

/// <summary>
/// 游戏服应答（通知 ACK 与回执查询共用）：只有 code 0/1 且字段匹配才是可结算的持久回执。
/// </summary>
/// <remarks>
/// Game-server response (shared by notification ACK and receipt query): only code 0/1 with matching fields is a settable persistent receipt.
/// </remarks>
public sealed class PurchaseOrderFulfillAcknowledgement
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; }

    /// <summary>应答码。</summary>
    /// <remarks>Response code.</remarks>
    public int Code { get; set; } = -1;

    /// <summary>应答的意图键。</summary>
    /// <remarks>Intent key of the response.</remarks>
    public string? FulfillmentKey { get; set; }

    /// <summary>应答的公开单号。</summary>
    /// <remarks>Public order identifier of the response.</remarks>
    public string? OrderId { get; set; }

    /// <summary>是否已持久授予。</summary>
    /// <remarks>Whether the grant was persisted.</remarks>
    public bool? Granted { get; set; }

    /// <summary>是否终局。</summary>
    /// <remarks>Whether the result is final.</remarks>
    public bool? Final { get; set; }

    /// <summary>持久回执编号。</summary>
    /// <remarks>Persistent receipt identifier.</remarks>
    public string? ReceiptId { get; set; }

    /// <summary>权益版本。</summary>
    /// <remarks>Entitlement revision.</remarks>
    public string? EntitlementRevision { get; set; }

    /// <summary>回执核对过的发放规格摘要。</summary>
    /// <remarks>Grant specification digest verified by the receipt.</remarks>
    public string? GrantDigest { get; set; }

    /// <summary>游戏服提交时间（UTC Unix 秒）。</summary>
    /// <remarks>Game-server commit time (UTC Unix seconds).</remarks>
    public long? CommittedAt { get; set; }

    /// <summary>可选说明。</summary>
    /// <remarks>Optional message.</remarks>
    public string? Message { get; set; }
}

/// <summary>
/// 回执查询请求体：只读，按原单与意图键核对游戏服的持久回执。
/// </summary>
/// <remarks>
/// Receipt query body: read-only, verifies the game-server persistent receipt by the original order and intent key.
/// </remarks>
public sealed class PurchaseOrderReceiptQuery
{
    /// <summary>协议版本。</summary>
    /// <remarks>Protocol version.</remarks>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>应用主键（十进制字符串）。</summary>
    /// <remarks>Application primary key as a decimal string.</remarks>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>区服主键（十进制字符串）。</summary>
    /// <remarks>Area primary key as a decimal string.</remarks>
    public string AreaId { get; set; } = string.Empty;

    /// <summary>交易环境。</summary>
    /// <remarks>Trade environment.</remarks>
    public string Env { get; set; } = string.Empty;

    /// <summary>公开单号。</summary>
    /// <remarks>Public order identifier.</remarks>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>待发意图键。</summary>
    /// <remarks>Delivery intent key.</remarks>
    public string FulfillmentKey { get; set; } = string.Empty;
}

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
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new PurchaseOrderFulfillmentKeyPair(key.ExportPkcs8PrivateKeyPem(), key.ExportSubjectPublicKeyInfoPem());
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
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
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
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            return key.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(signature), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}

/// <summary>
/// 履约协议的一对密钥：Admin 侧私钥 PEM 与下发给游戏服的公钥 PEM。
/// </summary>
/// <remarks>
/// A key pair of the fulfillment protocol: the Admin-side private PEM and the public PEM distributed to game servers.
/// </remarks>
public sealed record PurchaseOrderFulfillmentKeyPair(string PrivateKeyPem, string PublicKeyPem);
