using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Core.Localization.Errors;
using System.Security.Cryptography;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Middleware;

/// <summary>
/// 校验客户端 "Signature" 头的单层 HMAC-SHA256 签名 —— UTF-8 输入、Base64 输出（RFC 2104 + RFC 4648）。
/// <para>v2 头 = "v2;&lt;keyId&gt;;&lt;ts&gt;;&lt;mid&gt;;&lt;base64&gt;"，message = v2 \n METHOD \n path \n <b>canonicalQuery</b> \n keyId \n ts \n mid \n hex(sha256(body))
/// （拼装与 HMAC 计算均委托 <see cref="CanonicalRequestBuilder"/>，规范正文 gfx-doc/dev/signature/spec.md）——
/// keyId 进 message 防「签名挪用」降级攻击（把 A key 的签名配 B 的 keyId 重放必然验签失败），
/// query 按 RFC 3986 canonical（key 字典序 + percent-encoding），前置代理改写参数顺序/编码不再破签，
/// 密钥来自 主库密钥环（<see cref="ISignatureKeyResolver"/>，按 Kid 定位）。</para>
/// <para>启用语义：<see cref="SignatureValidationOptions.IsEnabled"/> 降级为灰度总开关 ——
/// false = 不强制拒签，但仍验证已提供的凭证；true = 验签失败后按运行配置
/// <see cref="RiskEnforcementModeEnum"/> 分流：FailClosed 拒绝（默认安全），AuditOnly/FailOpen 记录后放行。</para>
/// <para>拒签信封码分级（HTTP 401 + camelCase 小写信封，与 同形态）：20300001 签名不符（含缺头/格式/时间窗/重放）、
/// 20300002 keyId 未知、20300003 key 禁用或租约到期。</para>
/// <para>双端测试向量：canting 仓 gfx-doc/dev/hmac-signature/changes/-sig-keyring-server/test-vectors.json。</para>
/// </summary>
public sealed class SignatureValidationMiddleware
{
    /// <summary>
    /// cola 客户端实际使用的签名头名（注意与 GlobalConst.SignatureHeader = "GameFrameX-Signature" 是两个不同的头）。
    ///  起与 Hub OpenAccess 单头统一，常量收敛到 <see cref="SignatureSpec.SignatureHeader"/>。
    /// </summary>
    public const string ColaSignatureHeader = SignatureSpec.SignatureHeader;

    private readonly RequestDelegate _next;

    public SignatureValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IOptions<SignatureValidationOptions> optionsAccessor, ICache cache, ISignatureKeyResolver keyResolver, ILogger<SignatureValidationMiddleware> logger)
    {
        ClientRequestTrace.Current?.Step("传输签名检查");
        var options = optionsAccessor.Value;
        // 第三方 provider 回调（PublicCallbackResolutionMiddleware 已打标）没有我们的签名，豁免
        if (context.Items.ContainsKey(PublicCallbackRouteContext.ItemKey))
        {
            await _next(context);
            return;
        }

        // 公开启动端点保留独立映射及无签名例外；实际提供的凭证仍须验证才能建立归属。
        var optional = !options.IsEnabled || context.GetEndpoint()?.Metadata.GetMetadata<PublicStartupEndpointAttribute>() != null;
        if (optional && !context.Request.Headers.ContainsKey(ColaSignatureHeader))
        {
            await _next(context);
            return;
        }

        context.Items.Remove(ApplicationRuntimeResolver.VerifiedSignatureKeyItem);
        var rejection = await TryValidateAsync(context, options, cache, keyResolver);
        if (rejection == null)
        {
            await _next(context);
            return;
        }

        if (optional)
        {
            await _next(context);
            return;
        }

        // 仅在验签失败后读取风险模式，公开端点和成功请求不需要访问策略表。
        var riskEnforcementModeResolver = context.RequestServices.GetRequiredService<IGameAppRiskEnforcementModeResolver>();
        var mode = ResolveEnforcementMode(riskEnforcementModeResolver);
        if (mode != RiskEnforcementModeEnum.FailClosed)
        {
            // AuditOnly / FailOpen：灰度观察期 —— 校验失败只记录不阻断，业务照常执行
            logger.LogWarning("传输签名校验未通过，按运行策略放行：mode={Mode} code={Code} reason={Reason} path={Path}",
                mode, rejection.Code, rejection.Message, context.Request.Path);
            await _next(context);
            return;
        }

        await MiddlewareResponseWriter.WriteEnvelopeAsync(context, StatusCodes.Status401Unauthorized,
            HttpJsonResultData<object>.Error(rejection.Code, ErrorLocalizer.Localize(rejection.Code)));
    }

    /// <summary>
    /// 执行验签；返回 null 表示通过，否则返回 (信封 code, 原因)。
    /// </summary>
    private static async Task<SignatureRejection?> TryValidateAsync(HttpContext context, SignatureValidationOptions options, ICache cache, ISignatureKeyResolver keyResolver)
    {
        var headerValue = context.Request.Headers[ColaSignatureHeader].FirstOrDefault();
        if (string.IsNullOrEmpty(headerValue))
        {
            return new SignatureRejection(TransportErrorCode.SignatureInvalid, "缺少签名头");
        }

        var parts = headerValue.Split(';');
        if (parts.Length != 5 || parts[0] != "v2" || string.IsNullOrWhiteSpace(parts[1]) ||
            !long.TryParse(parts[2], out var ts) || !ulong.TryParse(parts[3], out var mid))
        {
            return new SignatureRejection(TransportErrorCode.SignatureInvalid, "签名头格式非法");
        }

        var keyId = parts[1];

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (ts < now - options.TimestampToleranceSeconds || ts > now + options.TimestampToleranceSeconds)
        {
            return new SignatureRejection(TransportErrorCode.SignatureInvalid, "签名时间戳超出容忍窗口");
        }

        // 字节级读取 body（EnableBuffering 后回卷，供下游 MVC 重新绑定）
        context.Request.EnableBuffering();
        byte[] bodyBytes;
        using (var buffer = new MemoryStream())
        {
            await context.Request.Body.CopyToAsync(buffer);
            bodyBytes = buffer.ToArray();
        }

        context.Request.Body.Position = 0;

        var signatureBase64 = parts[^1];
        byte[] provided;
        try
        {
            provided = Convert.FromBase64String(signatureBase64);
        }
        catch (FormatException)
        {
            return new SignatureRejection(TransportErrorCode.SignatureInvalid, "签名 Base64 非法");
        }

        var method = context.Request.Method;
        var path = context.Request.Path.Value?.TrimEnd('/') ?? string.Empty;
        var canonicalQuery = CanonicalRequestBuilder.CanonicalQuery(context.Request.Query);

        ClientRequestTrace.Current?.Step("解析签名凭据");
        var lookup = await keyResolver.ResolveAsync(keyId);
        if (lookup.Result == SignatureKeyLookupResult.NotFound)
        {
            return new SignatureRejection(TransportErrorCode.SigningKeyUnknown, "签名 keyId 未知");
        }

        if (lookup.Result != SignatureKeyLookupResult.Active || lookup.Secret == null)
        {
            return new SignatureRejection(TransportErrorCode.SigningKeyInactive, "签名密钥已禁用或租约未生效/已到期");
        }

        var v2Message = CanonicalRequestBuilder.BuildV2Message(method, path, canonicalQuery, keyId, ts, mid.ToString(), bodyBytes);
        if (!VerifyHmac(Encoding.UTF8.GetBytes(lookup.Secret), v2Message, provided))
        {
            return new SignatureRejection(TransportErrorCode.SignatureInvalid, "签名不匹配");
        }

        var replayKey = "sig:mid:v2:" + keyId + ":" + mid.ToString();
        ClientRequestTrace.Current?.Step("检查请求重放");
        var claim = keyResolver is IPurchaseRequestReplayGuard purchaseGuard
            ? await purchaseGuard.ClaimAsync(replayKey, Math.Max(now + options.ReplayTtlSeconds, ts + options.TimestampToleranceSeconds + 1L))
            : null;
        var rejection = claim switch
        {
            true => null,
            false => new SignatureRejection(TransportErrorCode.SignatureInvalid, "消息 ID 已使用"),
            null => RegisterReplayGuard(cache, replayKey, options, TransportErrorCode.SignatureInvalid)
        };
        if (rejection == null)
        {
            context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] = new VerifiedSignatureKey(lookup.KeyId, lookup.ApplicationId, lookup.Kid) { IsPlayerSession = lookup.IsPlayerSession };
        }

        return rejection;
    }

    /// <summary>
    /// 验签通过后记账 mid：避免垃圾请求预占未来的 MessageId 空间。
    /// <para>replay key 按版本 + keyId 分域：v2 的 message 串含 keyId，同 mid 不同 key 的两条签名本就是不同消息，
    /// 不能让一把 key 的记账误伤另一把 key 的合法请求。</para>
    /// <para>ponytail: ContainsKey+Set 非原子（微秒级竞态窗口）且为进程内缓存，多实例部署不共享；
    /// 纵深防御由恒时 HMAC 比较兜底。</para>
    /// </summary>
    private static SignatureRejection? RegisterReplayGuard(ICache cache, string replayKey, SignatureValidationOptions options, TransportErrorCode rejectedCode)
    {
        if (cache.ContainsKey(replayKey))
        {
            return new SignatureRejection(rejectedCode, "消息 ID 已使用（疑似重放）");
        }

        cache.Set(replayKey, true, TimeSpan.FromSeconds(options.ReplayTtlSeconds));
        return null;
    }

    /// <summary>
    /// 解析运行风险生效模式；解析器异常（如主库不可达）按默认安全 FailClosed 处理。
    /// </summary>
    private static RiskEnforcementModeEnum ResolveEnforcementMode(IGameAppRiskEnforcementModeResolver resolver)
    {
        try
        {
            return resolver.Resolve();
        }
        catch (Exception)
        {
            return RiskEnforcementModeEnum.FailClosed;
        }
    }

    /// <summary>
    /// HMAC-SHA256 重算 + 恒时比较（先比长度再 FixedTimeEquals，避免长度差异短路泄露计时信号）。
    /// <para>计算走 <see cref="CanonicalRequestBuilder.HmacSha256(byte[], string)"/> —— 全仓唯一 HMAC 实现。</para>
    /// </summary>
    private static bool VerifyHmac(byte[] secret, string message, byte[] provided)
    {
        var actual = CanonicalRequestBuilder.HmacSha256(secret, message);
        return provided.Length == actual.Length && CryptographicOperations.FixedTimeEquals(provided, actual);
    }

    /// <summary>
    /// 验签拒绝结论（信封 code + 原因）；null 表示验签通过。
    /// </summary>
    private sealed record SignatureRejection(TransportErrorCode Code, string Message);
}