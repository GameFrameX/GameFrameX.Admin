namespace GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

/// <summary>
/// 投递器的租约、退避与转人工时限。回调内联投递与后台循环必须共用同一份配置，否则同一账本行会在两条路径上得到不同的到期判定。
/// </summary>
public sealed class FulfillmentOptions
{
    /// <summary>配置节名称。</summary>
    public const string SectionName = "Fulfillment";

    /// <summary>租约时长（秒），下限 5 秒。持有者崩溃后到期即可被其他实例接管。</summary>
    public int LeaseSeconds { get; set; } = 60;

    /// <summary>首次投递后超过该秒数仍未结算则转人工核对。</summary>
    public int ReviewAfterSeconds { get; set; } = 86400;

    /// <summary>
    /// 重试退避秒数序列，超过长度后沿用最后一项。下标取「已投递次数 - 1」。
    /// </summary>
    public int[] RetrySeconds { get; set; } = { 5, 30, 120 };

    /// <summary>允许的最大投递次数：初次加三次重投。第 4 次仍被明确拒绝即转人工，之后只允许人工补发。</summary>
    public int MaxAttempts => 4;

    /// <summary>实际生效的租约秒数。</summary>
    public int EffectiveLeaseSeconds => Math.Max(5, LeaseSeconds);

    /// <summary>按已投递次数取退避秒数。</summary>
    public int BackoffFor(int attemptCount)
    {
        var retries = RetrySeconds;
        if (retries.Length == 0)
        {
            return 30;
        }

        return retries[Math.Clamp(Math.Max(0, attemptCount - 1), 0, retries.Length - 1)];
    }
}
