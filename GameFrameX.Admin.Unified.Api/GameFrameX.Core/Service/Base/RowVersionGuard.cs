using System.Collections.Concurrent;
using System.Data;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

public sealed record RowKey(Type EntityType, long Id);

/// <summary>
/// 主行乐观并发守卫：以版本条件写入取代数据库行锁，项目中禁止使用任何显式数据库锁。
/// </summary>
/// <remarks>
/// Main-row optimistic concurrency guard. It replaces database row locks with version-conditional writes.
/// <para>约定：调用方在同一事务内先以 <see cref="ReadAsync{T}"/> 取得主行快照，完成从属写入后对每个快照调用
/// <see cref="ConfirmUnchangedAsync{T}"/>；若事务本身就以 <c>ExecuteCommandWithOptLockAsync(true)</c> 条件更新了该主行，则无需再次确认。</para>
/// <para>确认按快照版本做条件更新并递增版本：并发修改同一主行时只有一方能通过条件，另一方抛出 <see cref="VersionExceptions"/>，
/// 由事务执行器回滚后重试或返回 409。递增使“读取校验 + 确认”的事务之间也互斥（如成员授予与模板停用），这正是被取代的行锁所保证的。
/// 同一事务内按同一快照重复确认同一主行是幂等的。</para>
/// </remarks>
public static class RowVersionGuard
{
    /// <summary>每个事务里已确认过的主行及其确认前的版本，使嵌套校验对同一快照的重复确认保持幂等。</summary>
    private static readonly ConditionalWeakTable<IDbTransaction, ConcurrentDictionary<RowKey, long?>> Confirmed = new();

    /// <summary>按实体运行时类型编译的确认委托，供静态类型为 <see cref="EntityBase"/> 的快照使用。</summary>
    private static readonly ConcurrentDictionary<Type, Func<ISqlSugarClient, EntityBase, Task>> Confirmers = new();

    /// <summary>读取主行快照（含软删除行，便于调用方区分“不存在”与“已删除”）。不持有任何数据库锁。</summary>
    /// <typeparam name="T">主行实体类型</typeparam>
    /// <param name="database">当前事务所在的数据库客户端</param>
    /// <param name="id">主键</param>
    /// <returns>主行快照，物理不存在时为 null</returns>
    public static async Task<T?> ReadAsync<T>(ISqlSugarClient database, long id) where T : EntityBase, new()
    {
        return await database.Queryable<T>().Filter(null, true).Where(row => row.Id == id).FirstAsync();
    }

    /// <summary>确认快照未被并发修改：按快照版本条件递增主行版本，影响行数不为 1 即为并发冲突。必须与读取快照处于同一事务。</summary>
    /// <typeparam name="T">主行实体类型</typeparam>
    /// <param name="database">当前事务所在的数据库客户端</param>
    /// <param name="snapshot">同一事务内读取到的主行快照；确认后其 <c>RowVersion</c> 更新为递增后的版本，供同一事务内后续比对</param>
    /// <exception cref="InvalidOperationException">不在事务内调用时抛出</exception>
    /// <exception cref="VersionExceptions">主行已被并发修改时抛出</exception>
    public static async Task ConfirmUnchangedAsync<T>(ISqlSugarClient database, T snapshot) where T : EntityBase, new()
    {
        var transaction = database.Ado.Transaction ?? throw new InvalidOperationException("主行版本确认必须在事务内调用。");
        var id = snapshot.Id;
        var version = snapshot.RowVersion;
        var key = new RowKey(typeof(T), id);
        var confirmed = Confirmed.GetOrCreateValue(transaction);
        if (confirmed.TryGetValue(key, out var confirmedFrom) && confirmedFrom == version) { return; }

        // 实体形式的条件更新不受全局过滤器影响，停用行同样可以确认；存量空版本行读出为 0，按 0 或 NULL 匹配后写为 1。
        snapshot.RowVersion = (version ?? 0) + 1;
        var update = database.Updateable(snapshot).UpdateColumns(row => new { row.RowVersion }).Where(row => row.Id == id);
        update = (version ?? 0) == 0
            ? update.Where(row => row.RowVersion == 0 || row.RowVersion == null)
            : update.Where(row => row.RowVersion == version!.Value);
        if (await update.ExecuteCommandAsync() != 1)
        {
            snapshot.RowVersion = version;
            throw new VersionExceptions($"主行 {typeof(T).Name} {id} 已被并发修改");
        }

        confirmed[key] = version;
    }

    /// <summary>按实体运行时类型确认主行快照；快照的静态类型为 <see cref="EntityBase"/> 时使用。</summary>
    /// <param name="database">当前事务所在的数据库客户端</param>
    /// <param name="snapshot">同一事务内读取到的主行快照</param>
    public static Task ConfirmUnchangedAsync(ISqlSugarClient database, EntityBase snapshot)
    {
        return Confirmers.GetOrAdd(snapshot.GetType(), BuildConfirmer)(database, snapshot);
    }

    private static Func<ISqlSugarClient, EntityBase, Task> BuildConfirmer(Type entityType)
    {
        var method = typeof(RowVersionGuard).GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .Single(candidate => candidate.Name == nameof(ConfirmUnchangedAsync) && candidate.IsGenericMethodDefinition)
                        .MakeGenericMethod(entityType);
        var database = Expression.Parameter(typeof(ISqlSugarClient), "database");
        var snapshot = Expression.Parameter(typeof(EntityBase), "snapshot");
        return Expression.Lambda<Func<ISqlSugarClient, EntityBase, Task>>(
            Expression.Call(method, database, Expression.Convert(snapshot, entityType)), database, snapshot).Compile();
    }
}
