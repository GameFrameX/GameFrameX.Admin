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
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <param name="deferRole">建单先按账户和请求键查原单，仅新单在事务内核验角色。</param>
    /// <returns>已认证的调用方；包身份不成立时为 null / Authenticated caller; null when the package identity fails</returns>
    /// <exception cref="PurchaseOrderException">会话缺失或过期、归属不一致时抛出 / Thrown when the session is missing or expired or the ownership does not match</exception>
    internal static async Task<PurchaseOrderCaller?> RequireAsync(Controller controller, ISqlSugarClient database, long playerId, long areaId, long packageId, bool deferRole = false)
    {
        var context = controller.HttpContext;
        var services = context.RequestServices;
        long? owner;
        try
        {
            // 包身份与应用可信一次核对：分包必须属于已验签应用并落在请求区服的应用内。
            owner = await PaymentPackageScope.RequireApplicationAsync(database, context, packageId, areaId);
        }
        catch (BadHttpRequestException)
        {
            // 缺可信应用上下文、应用不可用或区服归属不一致：归属不可判定。
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
        }

        if (owner == null)
        {
            // 分包不存在、未启用、已删除或不属该应用：包身份不成立。
            return null;
        }

        var applicationId = owner.Value;

        // 传输签名只证明应用与包；玩家本人必须另由短期 Bearer 令牌证明。
        PurchaseOrderException Unauthenticated()
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return new PurchaseOrderException(PurchaseOrderErrorCode.AuthExpired);
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            throw Unauthenticated();
        }

        var identity = await services.GetRequiredService<ClientApiTokenIssuer>().ValidateAsync(authorization[7..].Trim());
        if (!identity.IsValid || (identity.ApplicationId > 0 && identity.ApplicationId != applicationId))
        {
            throw Unauthenticated();
        }

        if (identity.SessionKeyId?.StartsWith("u2-session-", StringComparison.Ordinal) == true &&
            (!context.Items.TryGetValue(ApplicationRuntimeResolver.VerifiedSignatureKeyItem, out var verified) ||
             verified is not VerifiedSignatureKey { IsPlayerSession: true } session || session.Kid != identity.SessionKeyId))
            { throw Unauthenticated(); }

        // 会话绑定：令牌对应的会话必须已绑定同一分包，否则请求来源不可信。
        if (!await PaymentPackageScope.IsSessionPackageAsync(database, identity, applicationId, packageId))
        {
            return null;
        }

        await services.GetRequiredService<ApplicationPlayerProfileService>().EnsureAsync(applicationId, identity.UserId);

        var role = deferRole ? null : await database.Queryable<GameRoleEntity>().FirstAsync(row => row.Id == playerId);
        if (!deferRole && (role == null || role.UserId != identity.UserId || role.AreaId != areaId))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ScopeMismatch);
        }

        return new PurchaseOrderCaller
        {
            ApplicationId = applicationId,
            SourcePackageId = packageId,
            UserId = identity.UserId,
            PlayerId = playerId,
            AreaId = areaId,
            RoleRegisterTime = role?.CreatedTime ?? 0,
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
