using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Enum;
using GameFrameX.Core.Localization.Errors;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.Integrations.Payment;

/// <summary>
/// 支付与准支付请求的可信包身份核对。分包只从签名覆盖的请求体读取，必须大于 0，属于已验签应用、启用且未删除；
/// 带玩家会话的请求还必须等于会话登录时绑定的分包（小游戏令牌另须等于其分包声明）。
/// 任何一点不成立都在入口边界以 <see cref="PaymentErrorCode.PackageIdentityRequired"/> 拒绝，不进入业务分支。
/// </summary>
/// <remarks>
/// Trusted package identity for payment and quasi-payment requests. The package is read only from the signed request body;
/// it must be greater than zero, belong to the verified-signature application, and be enabled and not deleted. Requests carrying
/// a player session must also match the package bound at login (mini-game tokens must additionally match their package claim).
/// Any failure is rejected at the entry boundary with <see cref="PaymentErrorCode.PackageIdentityRequired"/> before business logic.
/// </remarks>
internal static class PaymentPackageScope
{
    /// <summary>包身份被拒时的统一文案，取自错误码上的双语声明。</summary>
    internal static string RejectedMessage => ErrorLocalizer.Localize(PaymentErrorCode.PackageIdentityRequired);

    /// <summary>已通过包身份核对的调用方：验签应用与玩家令牌身份。</summary>
    internal sealed record Caller(long ApplicationId, ClientApiTokenValidationResponse Identity);

    /// <summary>
    /// 核对分包归属：分包必须大于 0，存在、启用、未删除且属于已验签应用；请求区服必须同属该应用。
    /// </summary>
    /// <remarks>
    /// Validates package ownership: the package must be greater than zero, exist, be enabled and not deleted and belong to the
    /// verified-signature application; the requested area must belong to the same application.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="context">当前 HTTP 上下文 / Current HTTP context</param>
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <param name="areaId">请求区服，可为 null / Requested area, may be null</param>
    /// <returns>分包所属的已验签应用；分包不成立时为 null / The verified application owning the package; null when the package does not hold</returns>
    /// <exception cref="BadHttpRequestException">缺少可信应用上下文、应用归属不可判定或区服归属不一致时抛出 / Thrown when the trusted application context is missing, the application ownership cannot be determined or the area ownership does not match</exception>
    internal static async Task<long?> RequireApplicationAsync(ISqlSugarClient database, HttpContext context, long packageId, long? areaId = null)
    {
        if (packageId <= 0)
        {
            return null;
        }

        // 应用可信：缺可信上下文或应用不可用按归属不可判定拒绝（403/404）。
        var applicationId = await new ApplicationRuntimeResolver(database).RequireAsync(context);
        // 分包归属：存在、启用、未删除且属于该应用；不成立即包身份不可信。
        if (!await database.Queryable<GameAppPackageEntity>()
                .AnyAsync(x => x.Id == packageId && x.ApplicationId == applicationId && x.IsEnabled == true && x.IsDeleted == false))
        {
            return null;
        }

        // 区服归属：区服必须属于该应用。
        if (areaId.HasValue && !await database.Queryable<GameAreaEntity>()
                .AnyAsync(x => x.Id == areaId.Value && x.ApplicationId == applicationId && x.IsEnabled == true && x.IsDeleted == false))
        {
            throw new BadHttpRequestException("区服归属不一致", StatusCodes.Status404NotFound);
        }

        return applicationId;
    }

    /// <summary>
    /// 核对不带玩家会话的请求（登录、商城列表）：分包必须属于已验签应用。
    /// </summary>
    /// <remarks>
    /// Validates requests without a player session (login, shop listing): the package must belong to the verified-signature application.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="context">当前 HTTP 上下文，可为 null / Current HTTP context, may be null</param>
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <returns>分包属于已验签应用时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when the package belongs to the verified application; otherwise <c>false</c></returns>
    internal static async Task<bool> IsApplicationPackageAsync(ISqlSugarClient database, HttpContext? context, long packageId)
    {
        return context != null && await RequireApplicationAsync(database, context, packageId) != null;
    }

    /// <summary>
    /// 核对带玩家会话的支付与准支付请求：分包属于已验签应用（含区服归属），Bearer 令牌有效且属于该应用，
    /// 并且令牌对应的会话已绑定同一分包。
    /// </summary>
    /// <remarks>
    /// Validates payment and quasi-payment requests carrying a player session: the package belongs to the verified-signature
    /// application (including the area scope), the Bearer token is valid and belongs to that application, and the session
    /// behind the token is bound to the same package.
    /// </remarks>
    /// <param name="controller">当前控制器 / Current controller</param>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <param name="areaId">请求区服，可为 null / Requested area, may be null</param>
    /// <returns>已核对的调用方；包身份不成立时为 null，令牌不可信时抛出 403 / The verified caller; null when the package identity fails, 403 when the token is untrusted</returns>
    /// <exception cref="BadHttpRequestException">缺少玩家身份凭证，或令牌无效、不属于已验签应用时抛出 / Thrown when the player credential is missing or the token is invalid or belongs to another application</exception>
    internal static async Task<Caller?> RequireAsync(Controller controller, ISqlSugarClient database, long packageId, long? areaId = null)
    {
        var context = controller.HttpContext;
        var applicationId = await RequireApplicationAsync(database, context, packageId, areaId);
        if (applicationId == null)
        {
            return null;
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadHttpRequestException("缺少玩家身份凭证", StatusCodes.Status403Forbidden);
        }

        // 旧令牌只证明全局身份，应用仍必须由唯一有效的验签凭证确定。
        var identity = await context.RequestServices.GetRequiredService<ClientApiTokenIssuer>().ValidateAsync(authorization[7..].Trim());
        if (!identity.IsValid || (identity.ApplicationId > 0 && identity.ApplicationId != applicationId.Value))
        {
            throw new BadHttpRequestException("玩家身份或应用不一致", StatusCodes.Status403Forbidden);
        }

        return await IsSessionPackageAsync(database, identity, applicationId.Value, packageId) ? new Caller(applicationId.Value, identity) : null;
    }

    /// <summary>
    /// 会话绑定核对：令牌会话标识对应的会话密钥行必须属于该应用、在租约内有效，且绑定的分包等于请求分包；
    /// 小游戏令牌另须携带相同的分包声明。
    /// </summary>
    /// <remarks>
    /// Session binding check: the session key row addressed by the token session id must belong to the application, be within
    /// its lease and be bound to the requested package; mini-game tokens must additionally carry the same package claim.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="identity">已验证的访问令牌身份 / Verified access token identity</param>
    /// <param name="applicationId">已验签应用 / Verified-signature application</param>
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <returns>会话已绑定该分包时为 <c>true</c>；否则为 <c>false</c> / <c>true</c> when the session is bound to the package; otherwise <c>false</c></returns>
    internal static async Task<bool> IsSessionPackageAsync(ISqlSugarClient database, ClientApiTokenValidationResponse identity, long applicationId, long packageId)
    {
        // 没有会话记录（启用前登录）或小游戏令牌的分包声明与请求分包不同，都不能证明请求来源。
        if (string.IsNullOrEmpty(identity.SessionKeyId) || (identity.PurchasePackageId.HasValue && identity.PurchasePackageId != packageId))
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var session = await database.Queryable<SessionKeyEntity>()
            .Where(k => k.ApplicationId == applicationId && k.Kid == identity.SessionKeyId
                && k.IsEnabled == true && k.IsDeleted == false && k.NotBeforeTime <= now && k.ExpireTime > now)
            .FirstAsync();
        return session != null && session.PackageId == packageId;
    }
}
