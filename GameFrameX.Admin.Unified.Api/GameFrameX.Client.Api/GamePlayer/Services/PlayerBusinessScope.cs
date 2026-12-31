using GameFrameX.Client.Api.Services.Auth;

namespace GameFrameX.Client.Api.GamePlayer.Services;

/// <summary>玩家业务入口先验证本人及应用，再检查应用档案；共享账号不提供应用归属。</summary>
internal static class PlayerBusinessScope
{
    /// <summary>保持旧业务 DTO，使用访问令牌证明本人，使用验签凭证确认应用及区服。</summary>
    internal static async Task<long> RequireAsync(Controller controller, long? userId, long? areaId = null, string? accessToken = null,
        ClientApiTokenValidationResponse? validatedIdentity = null)
    {
        var context = controller.HttpContext;
        var services = context.RequestServices;
        var applicationId = await services.GetRequiredService<ApplicationRuntimeResolver>().RequireAsync(context, areaId: areaId);
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            var authorization = context.Request.Headers.Authorization.ToString();
            if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                { throw new BadHttpRequestException("缺少玩家身份凭证", StatusCodes.Status403Forbidden); }
            accessToken = authorization[7..].Trim();
        }

        var identity = validatedIdentity ?? await services.GetRequiredService<ClientApiTokenIssuer>().ValidateAsync(accessToken);
        // 旧令牌只证明全局身份，应用仍必须由唯一有效的验签凭证确定。
        if (!identity.IsValid || (userId.HasValue && identity.UserId != userId.Value) ||
            (identity.ApplicationId > 0 && identity.ApplicationId != applicationId))
            { throw new BadHttpRequestException("玩家身份或应用不一致", StatusCodes.Status403Forbidden); }
        await services.GetRequiredService<ApplicationPlayerProfileService>().EnsureAsync(applicationId, identity.UserId);
        return applicationId;
    }
}
