using GameFrameX.Core.Service.Base;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// SqlSugar 显式事务执行器。
/// </summary>
/// <remarks>
/// action filter 与内部服务方法共用本执行器；同一异步调用链中已存在事务时直接复用，避免内部方法提前提交外层业务事务。
/// </remarks>
public sealed class SqlSugarTransactionRunner : ITransientDependency
{
    private static readonly AsyncLocal<int> CurrentDepth = new();
    private readonly ISqlSugarClient _sqlSugarClient;

    /// <summary>
    /// 创建事务执行器。
    /// </summary>
    /// <param name="sqlSugarClient">当前 SqlSugar 客户端。</param>
    public SqlSugarTransactionRunner(ISqlSugarClient sqlSugarClient)
    {
        _sqlSugarClient = sqlSugarClient;
    }

    /// <summary>没有返回值的主库写入与返回结果的写入共用相同的事务边界。</summary>
    public static Task ExecuteMainAsync(ISqlSugarClient database, Func<Task> action, Func<Exception, bool> retryable)
    {
        return ExecuteMainAsync(database, async () =>
        {
            await action();
            return true;
        }, retryable);
    }

    /// <summary>在当前主库连接执行一次完整写入。嵌套调用沿用外层事务，只有事务所有者负责提交和重试。</summary>
    public static Task<TResult> ExecuteMainAsync<TResult>(ISqlSugarClient database, Func<Task<TResult>> action,
        Func<Exception, bool> retryable)
    {
        if (database.Ado.Transaction != null)
        {
            return action();
        }

        return OptimisticRetry.ExecuteAsync(async () =>
        {
            using (ParentSnapshots.BeginScope())
            {
                await database.Ado.BeginTranAsync();
                try
                {
                    var result = await action();
                    await ParentSnapshots.ConfirmPendingAsync(database);
                    await database.Ado.CommitTranAsync();
                    return result;
                }
                catch
                {
                    await database.Ado.RollbackTranAsync();
                    throw;
                }
            }
        }, retryable);
    }

    /// <summary>
    /// 在事务中执行异步操作，操作完成即提交，异常时回滚。
    /// </summary>
    /// <param name="action">需要放入事务边界的操作。</param>
    public async Task ExecuteAsync(Func<Task> action)
    {
        await ExecuteAsync(async () =>
        {
            await action();
            return true;
        });
    }

    /// <summary>
    /// 在事务中执行异步操作，返回 false 时回滚但不吞掉调用方后续异常处理。
    /// 自持事务遇到行版本冲突时回滚后重试，由重新读取到的最新状态决定结果，取代数据库行锁的“等待后复查”。
    /// </summary>
    /// <param name="action">返回是否提交事务的操作。</param>
    public async Task ExecuteAsync(Func<Task<bool>> action)
    {
        if (CurrentDepth.Value > 0)
        {
            await action();
            return;
        }

        await OptimisticRetry.ExecuteAsync(async () =>
        {
            using (ParentSnapshots.BeginScope())
            {
                var multiDatabaseClient = _sqlSugarClient.GetMultiDatabaseClient(); // SqlSugar 多库事务客户端：事务操作同步纳入全部已注册连接
                multiDatabaseClient.BeginTran();
                CurrentDepth.Value++;
                try
                {
                    var shouldCommit = await action();
                    // 提交前以版本条件确认本次写入依赖的父行快照未被并发修改。
                    await ParentSnapshots.ConfirmPendingAsync(_sqlSugarClient);
                    if (shouldCommit)
                    {
                        multiDatabaseClient.CommitTran();
                    }
                    else
                    {
                        multiDatabaseClient.RollbackTran();
                    }
                }
                catch
                {
                    multiDatabaseClient.RollbackTran();
                    throw;
                }
                finally
                {
                    CurrentDepth.Value--;
                }
            }

            return true;
        }, OptimisticRetry.IsVersionConflict);
    }
}