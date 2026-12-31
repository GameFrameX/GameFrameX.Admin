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
    public static ParentSnapshot Of(EntityBase snapshot)
    {
        return new ParentSnapshot(snapshot.GetType(), snapshot.Id, database => RowVersionGuard.ConfirmUnchangedAsync(database, snapshot));
    }
}