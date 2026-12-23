namespace GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;

/// <summary>独立进行渠道核对，慢渠道查询不会阻塞已确认付款的发货循环。</summary>
public sealed class WeChatMiniGameOrderLookupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<WeChatMiniGameOrderLookupWorker> _logger;

    /// <summary>初始化微信订单核对依赖。</summary>
    public WeChatMiniGameOrderLookupWorker(IServiceScopeFactory scopes, ILogger<WeChatMiniGameOrderLookupWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var timer = new PeriodicTimer(TimeSpan.FromMinutes(1)))
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using (var scope = _scopes.CreateAsyncScope())
                    {
                        await scope.ServiceProvider.GetRequiredService<WeChatMiniGameOrderLookup>().RunAsync(stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning("微信订单核对轮次未完成，错误类型 {ExceptionType}", exception.GetType().Name);
                }
            }
        }
    }
}
