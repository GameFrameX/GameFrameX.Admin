namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付的消息推送事件名。事件名只在本处定义，验签与宿主回调共用。
/// </summary>
/// <remarks>
/// WeChat mini-game virtual payment push event names. They are defined here once and shared by signature verification and the host callback.
/// </remarks>
public static class WeChatMiniGameDeliveryEvents
{
    /// <summary>道具直购（游戏内）发货推送事件名。</summary>
    /// <remarks>In-game goods delivery push event name.</remarks>
    public const string InGameDeliveryEvent = "minigame_game_pay_goods_deliver_notify";

    /// <summary>道具直购（商城）发货推送事件名。</summary>
    /// <remarks>Mall goods delivery push event name.</remarks>
    public const string MallDeliveryEvent = "minigame_h5_goods_deliver_notify";
}
