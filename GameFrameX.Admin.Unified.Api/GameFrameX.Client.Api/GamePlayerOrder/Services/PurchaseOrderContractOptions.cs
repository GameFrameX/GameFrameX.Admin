using GameFrameX.Payment.WechatMiniGame;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 玩家直连订单契约的宿主配置：分页游标签名密钥、游标有效期与页长边界。
/// </summary>
/// <remarks>
/// Host configuration of the player-direct purchase order contract: cursor signing keys, cursor lifetime and page size bounds.
/// </remarks>
public sealed class PurchaseOrderContractOptions : IWeChatMiniGameOptionsSource
{
    /// <summary>
    /// 配置节名称。
    /// </summary>
    /// <remarks>
    /// Configuration section name.
    /// </remarks>
    public const string SectionName = "PurchaseOrderContract";

    /// <summary>
    /// 游标签名密钥（至少 32 字节熵）。末位为当前签发密钥，其余为轮换期内仍可验证的旧密钥；为空时游标一律无效。
    /// </summary>
    /// <remarks>
    /// Cursor signing keys (at least 32 bytes of entropy each). The last key signs new cursors and the others remain valid for verification
    /// during rotation; cursors are always invalid when the list is empty.
    /// </remarks>
    public List<string> CursorSigningKeys { get; } = new();

    /// <summary>
    /// 游标的有效分钟数。
    /// </summary>
    /// <remarks>
    /// Lifetime of cursors in minutes.
    /// </remarks>
    public int CursorLifetimeMinutes { get; set; } = 15;

    /// <summary>
    /// 省略 limit 时的默认页长。
    /// </summary>
    /// <remarks>
    /// Default page size when <c>limit</c> is omitted.
    /// </remarks>
    public int DefaultPageLimit { get; set; } = 20;

    /// <summary>
    /// 允许的最大页长。
    /// </summary>
    /// <remarks>
    /// Maximum allowed page size.
    /// </remarks>
    public int MaxPageLimit { get; set; } = 100;

    /// <summary>首次到期未收到渠道金额证据的订单所分配的运营队列。</summary>
    public string PaymentReviewQueue { get; set; } = "payments-reconciliation";

    /// <summary>从订单到期至首次人工支付核对的秒数。</summary>
    public int PaymentReviewAfterSeconds { get; set; } = 86400;

    /// <summary>
    /// 微信小游戏虚拟支付配置（按应用与环境）。凭据只来自服务端配置；缺项时该渠道按不可用处理。
    /// </summary>
    /// <remarks>
    /// WeChat mini-game virtual payment options per application and environment. Credentials come only from server configuration;
    /// an incomplete entry makes the channel unavailable.
    /// </remarks>
    public List<GameFrameX.Payment.WechatMiniGame.WeChatMiniGameOptions> WeChatMiniGames { get; } = new();

    /// <summary>
    /// 渠道程序集经 <see cref="IWeChatMiniGameOptionsSource"/> 读取同一份配置列表；显式桥接，公共属性的类型与配置绑定保持不变。
    /// </summary>
    /// <remarks>
    /// Lets the channel assembly read the same option list through <see cref="IWeChatMiniGameOptionsSource"/>; an explicit bridge that keeps the public property type and configuration binding unchanged.
    /// </remarks>
    IReadOnlyList<WeChatMiniGameOptions> IWeChatMiniGameOptionsSource.WeChatMiniGames => WeChatMiniGames;
}
