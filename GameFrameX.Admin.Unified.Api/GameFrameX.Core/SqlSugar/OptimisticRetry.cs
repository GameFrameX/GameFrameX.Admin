using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 乐观并发重试：事务体因并发冲突失败时，回滚后重新执行整个事务，由重新读取到的最新状态决定结果。
/// </summary>
/// <remarks>
/// Optimistic-concurrency retry. A transaction body that fails on a concurrent conflict is rolled back and executed again,
/// so the freshly read state decides the outcome instead of a database lock.
/// <para>只包裹“开启事务 → 执行 → 提交/回滚”的完整一轮；被重试的事务体不得包含数据库之外的副作用。</para>
/// </remarks>
public static class OptimisticRetry
{
    /// <summary>最多执行次数（含首次）。</summary>
    public const int MaxAttempts = 5;

    /// <summary>判断异常是否为可重试的并发冲突：行版本冲突（SqlSugar 乐观锁与 <c>RowVersionGuard</c> 抛出 <see cref="VersionExceptions"/>），
    /// 以及并发写入同一行时的瞬时冲突——PostgreSQL 死锁/序列化失败、SQLite 库被占用。</summary>
    public static bool IsVersionConflict(Exception exception)
    {
        for (var current = exception; current != null; current = current.InnerException!)
        {
            if (current is VersionExceptions
                || current is Npgsql.PostgresException { SqlState: "40P01" or "40001" }
                || current is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 5 or 6 })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>执行可能因并发冲突失败的事务；可重试的异常回滚后重试，其余异常原样抛出。</summary>
    /// <typeparam name="T">事务结果类型</typeparam>
    /// <param name="attempt">完整的一轮事务（开启、执行、提交或回滚）</param>
    /// <param name="retryable">判断异常是否值得重试</param>
    public static async Task<T> ExecuteAsync<T>(Func<Task<T>> attempt, Func<Exception, bool> retryable)
    {
        for (var iteration = 1; ; iteration++)
        {
            try
            {
                return await attempt();
            }
            catch (Exception exception) when (iteration < MaxAttempts && retryable(exception))
            {
                // 错开冲突各方，避免同一批并发请求再次同时进入。
                await Task.Delay(Random.Shared.Next(10, 50));
            }
        }
    }
}
