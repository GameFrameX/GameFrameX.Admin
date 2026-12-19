namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>
/// Client API 访问令牌校验结果。
/// </summary>
public sealed record ClientApiTokenValidationResponse(bool IsValid, long UserId, long ApplicationId = 0)
{
    /// <summary>签名令牌中的会话标识；公开标识重登时必须匹配仍有效的源会话密钥。</summary>
    public string? SessionKeyId { get; init; }

    public string? Provider { get; init; }
    public long? PurchasePackageId { get; init; }
    public string? PurchaseEnvironment { get; init; }

    public static readonly ClientApiTokenValidationResponse Fail = new(false, 0);
}