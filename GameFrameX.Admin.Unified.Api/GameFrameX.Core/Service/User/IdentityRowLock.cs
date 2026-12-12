using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.Service.User;

/// <summary>
/// 共享身份主行锁：账号删除与角色模板删除/用途变更在事务内先锁定目标主行再复查，与成员授予使用同一把数据库行锁串行化。
/// </summary>
/// <remarks>
/// Shared identity main-row lock. Account deletion and role template deletion or usage change lock the target main row inside the transaction and then re-check,
/// so they serialize with membership grants on the same database row lock.
/// <para>锁定约定（成员授予方须遵守）：授予成员前在同一事务内按 Id 升序依次锁定目标账号主行（<c>UserEntity</c> 或 <c>SystemUserEntity</c>）与全部角色模板主行（<c>RoleEntity</c>），锁后复查账号存在、模板存在且仍为应用角色模板，再写入成员关系。</para>
/// <para>行锁由数据库提供：PostgreSQL 为 <c>SELECT ... FOR UPDATE</c>，作用于跨节点并发；不在事务内调用时不产生任何保护。</para>
/// </remarks>
internal static class IdentityRowLock
{
    /// <summary>
    /// 锁定并读取指定主行（含软删除行，便于调用方区分“不存在”与“已删除”）。必须在事务内调用。
    /// </summary>
    /// <typeparam name="T">主行实体类型 / Main-row entity type</typeparam>
    /// <param name="database">当前事务所在的数据库客户端 / Database client owning the current transaction</param>
    /// <param name="id">主键 / Primary key</param>
    /// <returns>主行，物理不存在时为 null / The main row, or null when it is physically absent</returns>
    public static async Task<T?> AcquireAsync<T>(ISqlSugarClient database, long id) where T : EntityBase, new()
    {
        // SQLite 不支持 FOR UPDATE，以主行原值写入取得事务写锁；其他数据库锁定同一真实主行。
        if (database.CurrentConnectionConfig.DbType == DbType.Sqlite)
        {
            await database.Updateable<T>().SetColumns(row => row.IsDeleted == row.IsDeleted).Where(row => row.Id == id).ExecuteCommandAsync();
        }

        var query = database.Queryable<T>().Filter(null, true).Where(row => row.Id == id);
        if (database.CurrentConnectionConfig.DbType != DbType.Sqlite)
        {
            query = query.TranLock(DbLockType.Wait);
        }

        return await query.FirstAsync();
    }
}
