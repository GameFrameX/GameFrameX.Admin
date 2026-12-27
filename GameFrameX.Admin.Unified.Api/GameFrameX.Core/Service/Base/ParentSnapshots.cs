using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.Service.Base;

/// <summary>一张父行快照及其确认动作；同一事务内按实体类型与主键去重。</summary>
public sealed class ParentSnapshot
{
    private ParentSnapshot(Type entityType, long id, Func<ISqlSugarClient, Task> confirm)
    {
        EntityType = entityType;
        Id = id;
        Confirm = confirm;
    }

    /// <summary>父行实体运行时类型。</summary>
    public Type EntityType { get; }

    /// <summary>父行主键。</summary>
    public long Id { get; }

    /// <summary>以快照版本确认父行未被并发修改。</summary>
    public Func<ISqlSugarClient, Task> Confirm { get; }

    /// <summary>按实体运行时类型包装快照。</summary>
    /// <param name="snapshot">同一事务内读取到的父行快照</param>
    public static ParentSnapshot Of(EntityBase snapshot) =>
        new(snapshot.GetType(), snapshot.Id, database => RowVersionGuard.ConfirmUnchangedAsync(database, snapshot));
}

/// <summary>
/// 事务内读取到的父行快照集合。经父链校验或显式登记的快照由事务执行器在提交前以版本条件统一确认，任一父行被并发修改即冲突回滚重试，取代数据库行锁。
/// </summary>
/// <remarks>
/// Parent-row snapshots read inside a transaction. The transaction owner opens a scope (<see cref="BeginScope"/>), validation and callers register
/// the rows they relied on (<see cref="Track"/>), and before committing the owner confirms every snapshot with a version-conditional write
/// (<see cref="ConfirmPendingAsync"/>). A parent moved or removed by a concurrent transaction therefore makes this transaction conflict and retry.
/// </remarks>
public sealed class ParentSnapshots
{
    private static readonly AsyncLocal<ParentSnapshots?> Current = new();
    private readonly List<ParentSnapshot> _rows = new();

    /// <summary>开启事务级快照作用域：作用域内登记的快照在提交前统一确认；已有外层作用域时共用外层集合。返回的对象在事务结束时释放。</summary>
    /// <returns>释放时恢复外层作用域的句柄</returns>
    public static IDisposable BeginScope()
    {
        if (Current.Value != null) { return new Restore(null); }
        var scope = new ParentSnapshots();
        Current.Value = scope;
        return new Restore(() => Current.Value = null);
    }

    /// <summary>登记一张快照到当前事务作用域；没有作用域（或同一行已登记）时忽略。同一事务内重复读取同一行只确认一次，以首次读取的版本为准。</summary>
    /// <param name="snapshot">同一事务内读取到的父行快照</param>
    public static void Track(EntityBase snapshot)
    {
        Current.Value?.Add(ParentSnapshot.Of(snapshot));
    }

    /// <summary>事务提交前调用：确认当前作用域登记的全部快照。没有作用域时无操作。</summary>
    /// <param name="database">当前事务所在的数据库客户端</param>
    public static async Task ConfirmPendingAsync(ISqlSugarClient database)
    {
        if (Current.Value is { } pending) { await pending.ConfirmAsync(database); }
    }

    /// <summary>记录一张快照；同一事务内重复读取同一行只确认一次，以首次读取的版本为准。</summary>
    /// <param name="snapshot">同一事务内读取到的父行快照</param>
    public void Add(EntityBase snapshot)
    {
        Add(ParentSnapshot.Of(snapshot));
    }

    /// <summary>记录一张快照；同一事务内重复读取同一行只确认一次，以首次读取的版本为准。</summary>
    /// <typeparam name="T">父行实体类型</typeparam>
    /// <param name="snapshot">同一事务内读取到的父行快照</param>
    public void Add<T>(T snapshot) where T : EntityBase, new()
    {
        Add(ParentSnapshot.Of(snapshot));
    }

    /// <summary>合并同一事务内的另一组快照。</summary>
    /// <param name="other">另一次校验得到的快照</param>
    /// <returns>合并后的本集合</returns>
    public ParentSnapshots Merge(ParentSnapshots other)
    {
        foreach (var row in other._rows)
        {
            if (!_rows.Any(existing => existing.EntityType == row.EntityType && existing.Id == row.Id)) { _rows.Add(row); }
        }

        return this;
    }

    /// <summary>按登记顺序逐行确认；任一父行已被并发修改即抛出 <see cref="VersionExceptions"/>，由事务执行器回滚后重试或返回 409。</summary>
    /// <param name="database">当前事务所在的数据库客户端</param>
    public async Task ConfirmAsync(ISqlSugarClient database)
    {
        foreach (var row in _rows)
        {
            await row.Confirm(database);
        }

        _rows.Clear();
    }

    private void Add(ParentSnapshot snapshot)
    {
        if (_rows.Any(row => row.EntityType == snapshot.EntityType && row.Id == snapshot.Id)) { return; }
        _rows.Add(snapshot);
    }

    private sealed class Restore : IDisposable
    {
        private readonly Action? _restore;

        public Restore(Action? restore) { _restore = restore; }

        public void Dispose() { _restore?.Invoke(); }
    }
}
