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
        // SqlSugar 限列更新必须显式包含版本列，否则旧快照可能重复通过版本条件。
        if (columns.Body is not NewExpression selection || selection.Arguments.Count == 0)
        {
            throw new ArgumentException("请用匿名对象选择实体字段", nameof(columns));
        }

        var names = selection.Arguments.Select(argument =>
        {
            if (argument is not MemberExpression member || member.Expression != columns.Parameters[0])
            {
                throw new ArgumentException("仅允许直接选择实体字段", nameof(columns));
            }
            return member.Member.Name;
        }).Append(nameof(EntityBase.RowVersion)).Distinct().ToArray();
        return AsUpdateable(entity).UpdateColumns(names).ExecuteCommandWithOptLockAsync(true);
    }

    /// <summary>
    /// 使用已读取实体的旧版本执行原子更新。
    /// </summary>
    public Task<int> UpdateWithOptimisticLockAsync(T entity)
    {
        return Context.UpdateWithOptimisticLockAsync(entity);
    }

}