using System.Globalization;
using GameFrameX.Client.Api.GameRole.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 玩家直连订单的身份与归属校验：应用来自验签上下文，账号来自短期令牌，角色与区服必须属于该账号且落在该应用。
/// </summary>
/// <remarks>
/// Identity and ownership checks for player-direct orders: the application comes from the verified signature context,
/// the account from the short-lived token, and the role and area must belong to that account within that application.
/// </remarks>
internal static class PurchaseOrderPlayerScope
{
    /// <summary>
    /// 校验调用方身份并解析角色与区服归属。
    /// </summary>
    /// <remarks>
    /// Verifies the caller identity and resolves the role and area ownership.
    /// </remarks>
    /// <param name="controller">当前控制器 / Current controller</param>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="playerId">请求角色主键 / Requested role primary key</param>
    /// <param name="areaId">请求区服主键 / Requested area primary key</param>
    /// <returns>已认证的调用方 / Authenticated caller</returns>
    /// <exception cref="PurchaseOrderException">会话缺失或过期、归属不一致时抛出 / Thrown when the session is missing or expired or the ownership does not match</exception>
    internal static async Task<PurchaseOrderCaller> RequireAsync(Controller controller, ISqlSugarClient database, long playerId, long areaId)
    {
        var context = controller.HttpContext;
        var services = context.RequestServices;
        long applicationId;
        try
        {
            applicationId = await services.GetRequiredService<ApplicationRuntimeResolver>()
                .RequireAsync(context, PaymentOptionSettingProvider.GetCurrentPackageId(context), areaId);
        }
        catch (BadHttpRequestException)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
        }

        // 传输签名只证明应用与包；玩家本人必须另由短期 Bearer 令牌证明。
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.AuthExpired);
        }

        var identity = await services.GetRequiredService<ClientApiTokenIssuer>().ValidateAsync(authorization[7..].Trim());
        if (!identity.IsValid || (identity.ApplicationId > 0 && identity.ApplicationId != applicationId))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.AuthExpired);
        }

        if (identity.SessionKeyId?.StartsWith("u2-session-", StringComparison.Ordinal) == true &&
            (!context.Items.TryGetValue(ApplicationRuntimeResolver.VerifiedSignatureKeyItem, out var verified) ||
             verified is not VerifiedSignatureKey { IsPlayerSession: true } session || session.Kid != identity.SessionKeyId))
            throw new PurchaseOrderException(PurchaseOrderErrorCode.AuthExpired);

        await services.GetRequiredService<ApplicationPlayerProfileService>().EnsureAsync(applicationId, identity.UserId);

        var role = await database.Queryable<GameRoleEntity>().FirstAsync(row => row.Id == playerId);
        if (role == null || role.UserId != identity.UserId || role.AreaId != areaId)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
        }

        return new PurchaseOrderCaller
        {
            PurchaseEnvironment = identity.PurchaseEnvironment,
            ApplicationId = applicationId,
            UserId = identity.UserId,
            PlayerId = playerId,
            AreaId = areaId,
            RoleRegisterTime = role.CreatedTime,
        };
    }

    /// <summary>
    /// 解析请求中的规范十进制标识；格式非法按无效请求拒绝。
    /// </summary>
    /// <remarks>
    /// Parses a canonical decimal identifier from the request; malformed values are rejected as invalid requests.
    /// </remarks>
    /// <param name="text">标识文本 / Identifier text</param>
    /// <returns>解析后的主键 / Parsed primary key</returns>
    /// <exception cref="PurchaseOrderException">格式非法时抛出 / Thrown when the format is invalid</exception>
    internal static long ReadCanonicalId(string? text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0 ||
            !string.Equals(text, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        return value;
    }
}
