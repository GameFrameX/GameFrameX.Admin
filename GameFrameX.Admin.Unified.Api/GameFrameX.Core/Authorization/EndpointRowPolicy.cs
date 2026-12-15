namespace GameFrameX.Core.Authorization;

/// <summary>
/// 端点行读取策略。不同入口对软删端点的既有口径不同，差异以具名策略保留并由差异用例固定，不按其中任一口径统一其余入口。
/// </summary>
public enum EndpointRowPolicy
{
    /// <summary>只接受未软删的端点行：清除全局过滤器后显式排除软删行（读取复核与混合资源读取沿用）。</summary>
    RequireNotSoftDeleted = 0,

    /// <summary>不检查软删标记：清除全局过滤器后按启用与孤儿标志取行（写前复核与运营读取沿用）。</summary>
    IgnoreSoftDeleted = 1,
}
