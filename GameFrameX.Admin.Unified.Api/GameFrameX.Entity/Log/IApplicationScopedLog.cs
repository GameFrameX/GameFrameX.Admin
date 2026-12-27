namespace GameFrameX.Entity.Log;

/// <summary>
/// 按事件范围分域的日志公共字段：已确认的应用、来源模块与事件范围，供日志查询以强类型条件限定范围。
/// </summary>
/// <remarks>
/// Event-scoped log fields shared by the platform and application log tables: the owning application, the source module and the event scope.
/// Log queries constrain their scope through these members instead of hand-written column names.
/// </remarks>
public interface IApplicationScopedLog
{
    /// <summary>已确认的事件所属应用；未知历史行保留空值并隔离。</summary>
    long? ApplicationId { get; }

    /// <summary>事件来源业务模块，应用审计的敏感载荷按此模块二次授权。</summary>
    string? SourceModule { get; }

    /// <summary>事件归属：Unknown、Global 或 Application；未知历史绝不能自动进入全局审计。</summary>
    string? EventScope { get; }
}
