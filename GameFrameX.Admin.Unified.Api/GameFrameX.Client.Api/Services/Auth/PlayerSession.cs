namespace GameFrameX.Client.Api.Services.Auth;

/// <summary>已验签应用内的玩家身份。只有明确支持旧令牌的入口可接受无应用声明的令牌。</summary>
internal sealed record PlayerSession(long ApplicationId, long UserId)
{
    internal static async Task<ClientApiTokenValidationResponse> RequireIdentityAsync(
        HttpContext context, long applicationId, long? userId = null, string? accessToken = null,
        bool allowLegacyToken = false, ClientApiTokenValidationResponse? validatedIdentity = null)
    {
        if (validatedIdentity == null && string.IsNullOrWhiteSpace(accessToken))
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                throw new BadHttpRequestException("缺少玩家身份凭证", StatusCodes.Status403Forbidden);
            }

            accessToken = authorization[7..].Trim();
        }

        var identity = validatedIdentity ?? await context.RequestServices.GetRequiredService<ClientApiTokenIssuer>()
            .ValidateAsync(accessToken!);
        if (!identity.IsValid || identity.UserId <= 0 || (userId.HasValue && identity.UserId != userId.Value) ||
            (identity.ApplicationId != applicationId && !(allowLegacyToken && identity.ApplicationId == 0)))
        {
            throw new BadHttpRequestException("玩家身份或应用不一致", StatusCodes.Status403Forbidden);
        }

        return identity;
    }
}