using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>独立进行渠道核对，慢渠道查询不会阻塞已确认付款的发货循环。</summary>
public sealed class PaymentReconciliationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PaymentReconciliationWorker> _logger;

    /// <summary>初始化支付渠道核对依赖。</summary>
    public PaymentReconciliationWorker(IServiceScopeFactory scopes, ILogger<PaymentReconciliationWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.WhenAll(
            RunChannelAsync(TimeSpan.FromMinutes(1), (provider, token) => provider.GetRequiredService<WeChatMiniGameOrderLookup>().RunAsync(token), stoppingToken),
            RunChannelAsync(TimeSpan.FromSeconds(2), (provider, token) => provider.GetRequiredService<ChannelPaymentExpiry>().RunAsync(TimeProvider.System.GetUtcNow().ToUnixTimeSeconds(), token), stoppingToken));
    }

    private async Task RunChannelAsync(TimeSpan interval, Func<IServiceProvider, CancellationToken, Task> reconcile, CancellationToken stoppingToken)
    {
        using (var timer = new PeriodicTimer(interval))
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using (var scope = _scopes.CreateAsyncScope())
                    {
                        await reconcile(scope.ServiceProvider, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning("支付订单核对轮次未完成，错误类型 {ExceptionType}", exception.GetType().Name);
                }
            }
        }
    }
}
