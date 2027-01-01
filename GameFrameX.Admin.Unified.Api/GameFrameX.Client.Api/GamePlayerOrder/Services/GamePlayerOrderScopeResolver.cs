using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 玩家直连订单的身份与归属校验：应用来自验签上下文，查询账号来自短期令牌，建单账号由角色归属验证，角色与区服必须属于该账号且落在该应用。
/// </summary>
/// <remarks>
/// Identity and ownership checks for player-direct orders: the application comes from the verified signature context,
/// queries require a player token, and the player and area must belong to that account within that application.
/// </remarks>
internal static class GamePlayerOrderScopeResolver
{
    /// <summary>建单仅接受应用密钥签名，玩家会话密钥不能代表应用为任意账号下单。</summary>
    internal static async Task<GamePlayerOrderCaller?> RequireCreationAsync(HttpContext context, ISqlSugarClient database,
        GamePlayerOrderIntent intent, long packageId)
    {
        if (!context.Items.TryGetValue(ApplicationRuntimeResolver.VerifiedSignatureKeyItem, out var verified) ||
            verified is not VerifiedSignatureKey { IsPlayerSession: false } proof || proof.ApplicationId != intent.ApplicationId)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        var owner = await RequireOwnerAsync(context, database, packageId, intent.AreaId);
        if (owner == null)
        {
            return null;
        }

        if (owner.Value != intent.ApplicationId)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        return new GamePlayerOrderCaller
        {
            ApplicationId = owner.Value,
            SourcePackageId = packageId,
            UserId = intent.AccountId,
            PlayerId = intent.PlayerId,
            AreaId = intent.AreaId
        };
    }

    /// <summary>
    /// 校验调用方身份并解析角色与区服归属。
    /// </summary>
    /// <remarks>
    /// Verifies the caller identity and resolves the player and area ownership.
    /// </remarks>
    /// <param name="controller">当前控制器 / Current controller</param>
    /// <param name="database">主库连接 / Main database connection</param>
    /// <param name="playerId">请求角色主键 / Requested player primary key</param>
    /// <param name="areaId">请求区服主键 / Requested area primary key</param>
    /// <param name="packageId">请求体声明的分包 / Package declared in the request body</param>
    /// <returns>已认证的调用方；包身份不成立时为 null / Authenticated caller; null when the package identity fails</returns>
    /// <exception cref="GamePlayerOrderException">会话缺失或过期、归属不一致时抛出 / Thrown when the session is missing or expired or the ownership does not match</exception>
    internal static async Task<GamePlayerOrderCaller?> RequireAsync(ControllerBase controller, ISqlSugarClient database, long playerId, long areaId, long packageId)
    {
        var context = controller.HttpContext;
        var services = context.RequestServices;
        var owner = await RequireOwnerAsync(context, database, packageId, areaId);
        if (owner == null)
        {
            return null;
        }

        var applicationId = owner.Value;

        // 传输签名只证明应用与包；玩家本人必须另由短期 Bearer 令牌证明。
        GamePlayerOrderException Unauthenticated()
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return new GamePlayerOrderException(GamePlayerOrderErrorCode.AuthExpired);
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
        {
            throw Unauthenticated();
        }

        // 会话绑定：令牌对应的会话必须已绑定同一分包，否则请求来源不可信。
        if (!await PaymentPackageScope.IsSessionPackageAsync(database, identity, applicationId, packageId))
        {
            return null;
        }

        await services.GetRequiredService<ApplicationPlayerProfileService>().EnsureAsync(applicationId, identity.UserId);

        var player = await database.Queryable<GamePlayerEntity>().FirstAsync(row => row.Id == playerId);
        if (player == null || player.UserId != identity.UserId || player.AreaId != areaId)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }

        return new GamePlayerOrderCaller
        {
            ApplicationId = applicationId,
            SourcePackageId = packageId,
            UserId = identity.UserId,
            PlayerId = playerId,
            AreaId = areaId,
            PlayerRegisterTime = player.CreatedTime
        };
    }

    private static async Task<long?> RequireOwnerAsync(HttpContext context, ISqlSugarClient database, long packageId, long areaId)
    {
        try
        {
            return await PaymentPackageScope.RequireApplicationAsync(database, context, packageId, areaId);
        }
        catch (BadHttpRequestException)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ScopeMismatch);
        }
    }

    /// <summary>
    /// 解析请求中的规范十进制标识；格式非法按无效请求拒绝。
    /// </summary>
    /// <remarks>
    /// Parses a canonical decimal identifier from the request; malformed values are rejected as invalid requests.
    /// </remarks>
    /// <param name="text">标识文本 / Identifier text</param>
    /// <returns>解析后的主键 / Parsed primary key</returns>
    /// <exception cref="GamePlayerOrderException">格式非法时抛出 / Thrown when the format is invalid</exception>
    internal static long ReadCanonicalId(string? text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0 ||
            !string.Equals(text, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        return value;
    }
}