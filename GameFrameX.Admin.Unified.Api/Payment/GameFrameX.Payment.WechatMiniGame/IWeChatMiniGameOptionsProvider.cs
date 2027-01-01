namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付配置的读取入口。配置来自数据库不可变版本，未配置或不可用的应用一律按渠道不可用处理。
/// </summary>
/// <remarks>
/// Entry point for reading WeChat mini-game virtual payment options. Options come from versioned database entries, and an application without options or with unusable options is always treated as an unavailable channel.
/// </remarks>
public interface IWeChatMiniGameOptionsProvider
{
    /// <summary>只提供来源包的共享登录及消息凭据，不能用返回值选择支付环境。</summary>
    WeChatMiniGameOptions? FindForPackage(long applicationId, long? packageId);

    /// <summary>仅投影路由包可用的共享推送凭据，不返回任何支付密钥。</summary>
    IEnumerable<WeChatMiniGameOptions> PushCredentials(long applicationId, long packageId)
    {
        var current = FindForPackage(applicationId, packageId);
        if (current != null)
        {
            yield return current;
        }
    }

    /// <summary>按订单上绑定的来源包和环境获取支付凭据。</summary>
    WeChatMiniGameOptions? FindPayment(long applicationId, long packageId, string environment);

    /// <summary>取订单已绑定的不可变凭据。</summary>
    WeChatMiniGameOptions? FindBound(long applicationId, long source, long effective, string environment, long? versionId);
}