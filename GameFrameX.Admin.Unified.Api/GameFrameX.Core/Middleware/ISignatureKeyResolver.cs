namespace GameFrameX.Core.Middleware;

/// <summary>
/// 按 v2 请求中的密钥编号解析签名凭证。
/// </summary>
public interface ISignatureKeyResolver
{
    /// <summary>
    /// 按 Kid 精确查找密钥，返回含租约/启用判定结果的查找结果（区分 20300002 未知与 20300003 禁用/租约外）。
    /// </summary>
    /// <param name="kid">v2 签名头中的 keyId。</param>
    Task<SignatureKeyLookup> ResolveAsync(string kid);
}
