using GameFrameX.Payment.Abstract;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Payment.WechatMiniGame;

/// <summary>
/// 微信小游戏虚拟支付的依赖注入入口。宿主须先注册 <see cref="IWeChatMiniGameOptionsSource"/>、<see cref="IWeChatMiniGameSessionStore"/>
/// 与 <see cref="IGamePlayerOrderChannelBinding"/> 的宿主实现（配置来源、会话持久化、订单绑定落库），再调用本扩展。
/// </summary>
/// <remarks>
/// Dependency-injection entry of the WeChat mini-game virtual payment channel. The host must first register its own implementations of
/// <see cref="IWeChatMiniGameOptionsSource"/>, <see cref="IWeChatMiniGameSessionStore"/> and <see cref="IGamePlayerOrderChannelBinding"/>
/// (options source, session persistence and order binding persistence) before calling this extension.
/// </remarks>
public static class WechatMiniGamePaymentServiceExtensions
{
    /// <summary>
    /// 注册微信小游戏虚拟支付渠道：配置读取（单例）、身份客户端（作用域）、支付载荷提供者（作用域），以及一个不跟随重定向的具名 HttpClient。
    /// </summary>
    /// <remarks>
    /// Registers the WeChat mini-game virtual payment channel: the options provider (singleton), the identity client (scoped),
    /// the payment payload provider (scoped) and a named <c>HttpClient</c> that never follows redirects.
    /// </remarks>
    /// <param name="services">宿主服务集合 / Host service collection</param>
    /// <returns>便于链式调用的服务集合 / The service collection, for chaining</returns>
    public static IServiceCollection AddWechatMiniGamePayment(this IServiceCollection services)
    {
        services.AddHttpClient(nameof(WeChatMiniGameHttpIdentityClient)).RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IWeChatMiniGameIdentityClient, WeChatMiniGameHttpIdentityClient>();
        services.AddScoped<IPurchasePaymentPayloadProvider, WeChatMiniGamePaymentPayloadProvider>();
        return services;
    }
}