using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Security.Cryptography;
using System.Text;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Mvc.Controllers;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>玩家订单和角色登录的 v2 签名。仅在签名玩家的令牌、会话和应用一致时解析短期密钥。</summary>
public sealed class GamePlayerOrderSignatureResolver : ISignatureKeyResolver, IPurchaseRequestReplayGuard
{
    private readonly SignatureKeyResolver _applicationKeys;
    private readonly IHttpContextAccessor _context;
    private readonly ISqlSugarClient _database;
    private readonly ClientApiTokenIssuer _tokens;

    private readonly IWeChatMiniGameOptionsProvider _options;

    public GamePlayerOrderSignatureResolver(SignatureKeyResolver applicationKeys, IHttpContextAccessor context, ISqlSugarClient database, ClientApiTokenIssuer tokens, IWeChatMiniGameOptionsProvider options)
    {
        _applicationKeys = applicationKeys;
        _context = context;
        _database = database;
        _tokens = tokens;
        _options = options;
    }

    public async Task<bool?> ClaimAsync(string replayKey, long expiresAt)
    {
        var action = _context.HttpContext?.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (action == null || !((action.ControllerTypeInfo == typeof(GamePlayerOrderController) && action.ActionName is nameof(GamePlayerOrderController.Create) or nameof(GamePlayerOrderController.QueryOrder) or nameof(GamePlayerOrderController.ListPendingOrders)) ||
                                (action.ControllerTypeInfo == typeof(GameAccount.Session.GameAccountController) && action.ActionName == nameof(GameAccount.Session.GameAccountController.Login)) ||
                                (action.ControllerName == "GamePlayer" && replayKey.StartsWith("sig:mid:v2:u2-session-", StringComparison.Ordinal))))
        {
            return null;
        }

        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(replayKey)));
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expired = await _database.Queryable<GamePlayerOrderSignatureNonceEntity>().Where(row => row.ExpiresAt < now)
            .OrderBy(row => row.ExpiresAt).Take(32).Select(row => row.Id).ToListAsync();
        if (expired.Count != 0)
        {
            await _database.Deleteable<GamePlayerOrderSignatureNonceEntity>().Where(row => expired.Contains(row.Id) && row.ExpiresAt < now).ExecuteCommandAsync();
        }

        try
        {
            return await _database.Insertable(new GamePlayerOrderSignatureNonceEntity { Digest = digest, ExpiresAt = expiresAt }).ExecuteCommandAsync() == 1;
        }
        catch (Exception ex) when (GamePlayerOrderStorage.IsUniqueViolation(ex))
        {
            return false;
        }
    }

    public async Task<SignatureKeyLookup> ResolveAsync(string kid)
    {
        if (!kid.StartsWith("u2-session-", StringComparison.Ordinal))
        {
            return await _applicationKeys.ResolveAsync(kid);
        }

        var denied = new SignatureKeyLookup(SignatureKeyLookupResult.NotFound, kid, null);
        var context = _context.HttpContext;
        var action = context?.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (context == null || action == null || (!(action.ControllerTypeInfo == typeof(GamePlayerOrderController) && action.ActionName is nameof(GamePlayerOrderController.QueryOrder) or nameof(GamePlayerOrderController.ListPendingOrders)) &&
                                                  !(action.ControllerName == "GamePlayer" && action.ActionName == "Login")))
        {
            return denied;
        }

        var bearer = context.Request.Headers.Authorization.ToString();
        if (!bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return denied;
        }

        var principal = await _tokens.ValidateAsync(bearer[7..].Trim());
        if (!principal.IsValid || principal.ApplicationId <= 0 || principal.SessionKeyId != kid ||
            principal.PurchasePackageId is not > 0)
        {
            return denied;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var policy = _options.FindForPackage(principal.ApplicationId, principal.PurchasePackageId);
        if (policy == null || policy.RequirePurchaseEnvelope)
        {
            return denied;
        }

        var active = await _database.Queryable<SessionKeyEntity>().Where(k => k.ApplicationId == principal.ApplicationId && k.Kid == kid
                                                                                                                         && k.IsEnabled == true && k.IsDeleted == false && k.ExpireTime > now && k.NotBeforeTime <= now).SingleAsync();
        if (active == null)
        {
            return denied;
        }

        // 小游戏令牌声明的分包必须等于会话登录时绑定的分包；请求分包在控制器按同一会话再核对一次。
        if (principal.PurchasePackageId != active.PackageId)
        {
            return denied;
        }

        var secret = SecretCrypto.Decrypt(active.Secret);
        if (string.IsNullOrEmpty(secret))
        {
            return denied;
        }

        var signingKey = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes("GameFrameX/GamePlayerOrder/signature/v1")));
        return new SignatureKeyLookup(SignatureKeyLookupResult.Active, kid, signingKey, active.Id, active.ApplicationId) { IsPlayerSession = true };
    }
}