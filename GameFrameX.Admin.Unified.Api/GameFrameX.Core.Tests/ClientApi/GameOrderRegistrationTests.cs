using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using GameFrameX.Client.Api.GameOrder;
using GameFrameX.Client.Api.GameOrder.Services;
using GameFrameX.Client.Api.GameOrder.WeChatMiniGame;
using GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class GameOrderRegistrationTests
{
    [Fact]
    public void GameOrderRegistration_ResolvesControllerAndRegistersEachWorkerOnce()
    {
        using (var database = new ClientApiTestDb())
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddSingleton<global::SqlSugar.ISqlSugarClient>(database.MainDb);
            services.AddSingleton<SqlSugarRepository<GameOrderEntity>>(database.Repository<GameOrderEntity>());
            services.AddSingleton(database.Repository<GameRoleEntity>());
            services.AddScoped<IWeChatMiniGameSessionStore, WeChatMiniGameSessionStore>();
            services.AddGameOrder(new ConfigurationBuilder().Build());
            services.AddTransient<GameOrderController>();
            Assert.Single(services, entry => entry.ServiceType == typeof(ISignatureKeyResolver));
            Assert.Single(services, entry => entry.ServiceType == typeof(PurchaseOrderPaymentService));
            Assert.Single(services, entry => entry.ServiceType == typeof(IPurchaseOrderChannelBinding));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentClient));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentIntentService));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentDispatcher));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentRefundService));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentReconciliationService));
            using (var provider = services.BuildServiceProvider(validateScopes: true))
            using (var scope = provider.CreateScope())
            {
                Assert.NotNull(scope.ServiceProvider.GetRequiredService<GameOrderController>());
                var workers = provider.GetServices<IHostedService>().ToArray();
                Assert.Single(workers.OfType<FulfillmentWorker>());
                Assert.Single(workers.OfType<WeChatMiniGameOrderLookupWorker>());
                Assert.Single(scope.ServiceProvider.GetServices<IPurchasePaymentPayloadProvider>());
            }
        }
    }
}
