using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Core.Middleware;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.WechatMiniGame;

namespace GameFrameX.Client.Api.GamePlayerOrder;

/// <summary>统一注册普通订单和直购的渠道、支付确认、发货投递与后台任务。</summary>
internal static class GamePlayerOrderServiceExtensions
{
    internal static void AddGamePlayerOrder(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ISignatureKeyResolver, GamePlayerOrderSignatureResolver>();
        // 注册支付渠道服务
        services.AddPaymentChannels();

        //  支付域（原 Game.Api， 合并迁入）：游戏内支付收据验真通道
        // （依赖 AddPaymentChannels 的 IPaymentChannelFactory + IHttpClientFactory，均已具备）
        services.AddScoped<IPayReceiptVerifier, GamePayReceiptVerifier>();
        // 玩家直连订单契约：分页游标签名密钥与页长边界；支付载荷提供者按渠道另行注册，未注册渠道在建单阶段判定为不可用
        services.Configure<GamePlayerOrderOptions>(configuration.GetSection(GamePlayerOrderOptions.SectionName));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<GamePlayerOrderOptions>>().Value);

        services.AddScoped<IGamePlayerOrderChannelBinding, GamePlayerOrderChannelBinding>();
        // 微信小游戏渠道程序集：配置读取 / 身份与订单查询客户端 / 支付载荷提供者 / 两个具名 HttpClient 由渠道自行注册；
        // 配置来源、会话持久化与订单绑定落库是宿主职责，已在上方登记
        services.AddWechatMiniGamePayment();
        services.AddScoped<IWeChatMiniGameOptionsProvider, DatabaseMiniGameOptions>();
        // 发货：账本占位、投递、退款登记与对账都是请求作用域服务，回调内联投递与后台循环共用同一套；
        // 后台循环每轮新建作用域领取到期账本行
        // 配置节 Fulfillment；签名密钥为空时回退环境变量 GAMEFRAMEX_GAME_HTTP_SIGN_SECRET（缺省不发送）
        services.AddSingleton(FulfillmentOptions.FromConfiguration(configuration));
        services.AddScoped<FulfillmentClient>();
        services.AddScoped<GamePlayerOrderFulfillmentIntentService>();
        services.AddScoped<GamePlayerOrderFulfillmentDispatcher>();
        services.AddScoped<GamePlayerOrderRefundService>();
        services.AddScoped<GamePlayerOrderFulfillmentReconciliationService>();
        services.AddScoped<GamePlayerOrderPaymentService>();
        services.AddTransient<LegacyPaymentExpiry>();
        services.AddHostedService<FulfillmentWorker>();
        services.AddScoped<WeChatMiniGameOrderLookup>();
        services.AddHostedService<WeChatMiniGameOrderLookupWorker>();
    }
}
