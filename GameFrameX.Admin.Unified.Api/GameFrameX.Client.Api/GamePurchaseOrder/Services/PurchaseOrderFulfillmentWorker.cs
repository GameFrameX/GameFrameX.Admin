namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 履约投递后台循环：周期性领取到期意图。循环本身不承载业务，所有状态推进都在 <see cref="PurchaseOrderFulfillmentDispatcher"/> 中可独立测试。
/// </summary>
/// <remarks>
/// Background loop of fulfillment dispatch: periodically leases due intents. The loop carries no business itself; every state transition lives in
/// <see cref="PurchaseOrderFulfillmentDispatcher"/> and is independently testable.
/// </remarks>
public sealed class PurchaseOrderFulfillmentWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PurchaseOrderFulfillmentWorker> _logger;
    private readonly string _workerId = Environment.MachineName + "-" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>
    /// 创建后台循环。
    /// </summary>
    /// <remarks>
    /// Creates the background loop.
    /// </remarks>
    /// <param name="scopeFactory">作用域工厂，每轮新建数据库作用域 / Scope factory creating a fresh database scope per round</param>
    /// <param name="logger">日志 / Logger</param>
    public PurchaseOrderFulfillmentWorker(IServiceScopeFactory scopeFactory, ILogger<PurchaseOrderFulfillmentWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// 后台执行循环。
    /// </summary>
    /// <remarks>
    /// Runs the background loop.
    /// </remarks>
    /// <param name="stoppingToken">停止令牌 / Stop token</param>
    /// <returns>循环任务 / Loop task</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using (var timer = new PeriodicTimer(Interval))
        {
            var nextReconciliation = DateTimeOffset.MinValue;
            bool backlogReported = false;
            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    await using (var scope = _scopeFactory.CreateAsyncScope())
                    {
                        var dispatcher = scope.ServiceProvider.GetRequiredService<PurchaseOrderFulfillmentDispatcher>();
                        await dispatcher.DispatchDueAsync(_workerId, cancellationToken: stoppingToken).ConfigureAwait(false);
                        var now = TimeProvider.System.GetUtcNow();
                        var legacy = scope.ServiceProvider.GetRequiredService<GameFrameX.Application.CommerceCenter.GameOrder.GameOrderShipService>();
                        await legacy.RetryDueAsync(now.ToUnixTimeSeconds(), stoppingToken);
                        if (now >= nextReconciliation)
                        {
                            nextReconciliation = now.AddMinutes(1);
                            await scope.ServiceProvider.GetRequiredService<LegacyPaymentExpiry>().RunAsync(now.ToUnixTimeSeconds(), stoppingToken);
                            var reconciliation = scope.ServiceProvider.GetRequiredService<PurchaseOrderReconciliationService>();
                            int repaired = await reconciliation.RepairMissingIntentsAsync();
                            if (repaired > 0)
                            {
                                _logger.LogError("支付已确认但缺少履约意图，本轮补建 {RepairedCount} 条", repaired);
                            }

                            var overdue = await reconciliation.FindOverdueAsync(300);
                            bool backlog = overdue.Count > 0;
                            if (backlog && !backlogReported)
                            {
                                _logger.LogWarning("履约已超五分钟，扫描到 {OverdueCount} 条", overdue.Count);
                            }
                            else { if (!backlog && backlogReported)
                            {
                                _logger.LogInformation("超五分钟的履约积压已清空");
                            } }
                            backlogReported = backlog;
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    // 单轮失败不影响后续轮次；日志只含异常类型，不含订单或玩家标识。
                    _logger.LogWarning("履约投递轮次失败：{ExceptionType}", exception.GetType().Name);
                }
            }
        }
    }
}
