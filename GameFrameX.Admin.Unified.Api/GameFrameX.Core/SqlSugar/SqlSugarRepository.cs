using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// SqlSugar 实体仓储
/// </summary>
/// <typeparam name="T"></typeparam>
public class SqlSugarRepository<T> : SimpleClient<T> where T : EntityBase, new()
{
    public SqlSugarRepository()
    {
    }

    public SqlSugarRepository(ISqlSugarClient sqlSugarClient)
    {
        ArgumentNullException.ThrowIfNull(sqlSugarClient);
        Context = sqlSugarClient.GetMainDatabaseScope();
    }

    /// <summary>
    /// 根据条件异步获取单个实体（排除已删除的记录）
    /// </summary>
    /// <param name="filter">查询条件表达式</param>
    /// <returns>符合条件的实体对象</returns>
    public async Task<T> GetAsync(Expression<Func<T, bool>> filter)
    {
        return await AsQueryable().Where(m => m.IsDeleted == false).FirstAsync(filter);
    }

    /// <summary>仅写入指定列，保留显式清空字段的语义，并校验读取时的行版本。</summary>
    public Task<int> UpdateColumnsWithOptimisticLockAsync(T entity, Expression<Func<T, object>> columns)
    {
        return AsUpdateable(entity).IncludeVersionedColumns(columns).ExecuteCommandWithOptLockAsync(true);
    }

    /// <summary>
    /// 使用已读取实体的旧版本执行原子更新。
    /// </summary>
    public Task<int> UpdateWithOptimisticLockAsync(T entity)
    {
        return Context.UpdateWithOptimisticLockAsync(entity);
    }

}