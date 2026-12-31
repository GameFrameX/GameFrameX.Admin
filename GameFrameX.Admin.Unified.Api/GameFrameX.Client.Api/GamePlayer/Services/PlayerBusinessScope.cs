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
        var identity = await PlayerSession.RequireIdentityAsync(context, applicationId, userId, accessToken,
            allowLegacyToken: true, validatedIdentity: validatedIdentity);
        await services.GetRequiredService<ApplicationPlayerProfileService>().EnsureAsync(applicationId, identity.UserId);
        return applicationId;
    }
}
