using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services.PublicCallback;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Result;
using GameFrameX.Core.Service;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>
/// 微信小游戏登录应答：访问令牌、会话密钥标识与玩家账号。
/// </summary>
public sealed class WeChatMiniGameLoginResponse
{
    /// <summary>已验证的应用主键。</summary>
    public string ApplicationId { get; set; } = "";
    /// <summary>由可信包和渠道配置确定的环境。</summary>
    public string Environment { get; set; } = "";
    /// <summary>当前账号在应用中的购买角色。</summary>
    public List<WeChatPurchaseRoleOption> Roles { get; set; } = new();

    /// <summary>
    /// Admin 访问令牌（短期有效）。
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>
    /// 令牌过期时间（UTC Unix 秒）。
    /// </summary>
    public long ExpireAt { get; set; }

    /// <summary>
    /// 会话密钥标识。
    /// </summary>
    public string SessionKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 玩家账号主键。
    /// </summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// Admin 传输会话密钥，仅在登录时返回。
    /// </summary>
    public string SessionKeySecret { get; set; } = string.Empty;
}
