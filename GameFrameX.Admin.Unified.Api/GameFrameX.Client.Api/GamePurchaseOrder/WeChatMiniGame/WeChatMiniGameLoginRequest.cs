using System.Text.Json.Serialization;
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
/// 微信小游戏登录请求。
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class WeChatMiniGameLoginRequest
{
    /// <summary>
    /// 契约协议版本，当前为 "1"。
    /// </summary>
    public string ProtocolVersion { get; set; } = string.Empty;

    /// <summary>
    /// 登录分包，必须大于 0 且属于已验签应用；写入令牌分包声明与登录会话绑定，之后的支付请求必须携带同一分包。
    /// </summary>
    public long PackageId { get; set; }

    /// <summary>显式申请绑定时还须以已认证的独立账号会话提供同一账号的证明。</summary>
    public bool BindVerifiedAccount { get; set; }

    /// <summary>
    /// wx.login 返回的临时登录凭证。
    /// </summary>
    public string Code { get; set; } = string.Empty;
}
