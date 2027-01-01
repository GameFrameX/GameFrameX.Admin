using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

public static class FulfillmentSetup
{
    public static void AddOrderFulfillment(this IServiceCollection services)
    {
        // 保留宿主已绑定的配置，测试宿主未提供配置时使用默认值。
        services.TryAddSingleton(new FulfillmentOptions());
        FulfillmentClient.RegisterTransport(services);
    }
}
