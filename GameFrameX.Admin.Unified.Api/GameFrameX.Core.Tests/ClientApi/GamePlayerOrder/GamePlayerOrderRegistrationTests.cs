using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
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

public sealed class GamePlayerOrderRegistrationTests
{
    [Fact]
    public void GamePlayerOrderRegistration_ResolvesControllerAndRegistersEachWorkerOnce()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddSingleton<global::SqlSugar.ISqlSugarClient>(database.MainDb);
            services.AddSingleton<SqlSugarRepository<GamePlayerOrderEntity>>(database.Repository<GamePlayerOrderEntity>());
            services.AddSingleton(database.Repository<GamePlayerEntity>());
            services.AddScoped<IWeChatMiniGameSessionStore, WeChatMiniGameSessionStore>();
            services.AddGamePlayerOrder(new ConfigurationBuilder().Build());
            services.AddTransient<GamePlayerOrderController>();
            Assert.Single(services, entry => entry.ServiceType == typeof(ISignatureKeyResolver));
            Assert.Single(services, entry => entry.ServiceType == typeof(GamePlayerOrderPaymentService));
            Assert.Single(services, entry => entry.ServiceType == typeof(IGamePlayerOrderChannelBinding));
            Assert.Single(services, entry => entry.ServiceType == typeof(FulfillmentClient));
            Assert.Single(services, entry => entry.ServiceType == typeof(GamePlayerOrderFulfillmentIntentService));
            Assert.Single(services, entry => entry.ServiceType == typeof(GamePlayerOrderFulfillmentDispatcher));
            Assert.Single(services, entry => entry.ServiceType == typeof(GamePlayerOrderRefundService));
            Assert.Single(services, entry => entry.ServiceType == typeof(GamePlayerOrderFulfillmentReconciliationService));
            using (var provider = services.BuildServiceProvider(true))
            using (var scope = provider.CreateScope())
            {
                Assert.NotNull(scope.ServiceProvider.GetRequiredService<GamePlayerOrderController>());
                var workers = provider.GetServices<IHostedService>().ToArray();
                Assert.Single(workers.OfType<FulfillmentWorker>());
                Assert.Single(workers.OfType<PaymentReconciliationWorker>());
                Assert.Single(scope.ServiceProvider.GetServices<IPurchasePaymentPayloadProvider>());
            }
        }
    }
}