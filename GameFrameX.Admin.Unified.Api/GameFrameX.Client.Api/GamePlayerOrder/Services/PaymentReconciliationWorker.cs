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
        using (var timer = new PeriodicTimer(TimeSpan.FromSeconds(2)))
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using (var scope = _scopes.CreateAsyncScope())
                    {
                        await scope.ServiceProvider.GetRequiredService<ChannelPaymentExpiry>()
                            .RunAsync(TimeProvider.System.GetUtcNow().ToUnixTimeSeconds(), stoppingToken);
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