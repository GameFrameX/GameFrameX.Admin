using System.Linq.Expressions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.Extension;

public static class RepositoryExtension
{
    /// <summary>限列更新时自动写入行版本，保留调用方附加的归属条件和差异日志。</summary>
    public static IUpdateable<T> IncludeVersionedColumns<T>(this IUpdateable<T> update, Expression<Func<T, object>> columns)
        where T : EntityBase, new()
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
        return update.UpdateColumns(names);
    }

    /// <summary>在已限定写入范围的更新上保留创建信息、记录变更并检查行版本。</summary>
    public static Task<int> ExecuteAuditedUpdateAsync<T>(this IUpdateable<T> update) where T : EntityBase, new()
    {
        return update.IgnoreColumns(row => new { row.CreatedTime, row.CreatedId, row.CreatedName })
            .IgnoreColumns(true).EnableDiffLogEvent().ExecuteCommandWithOptLockAsync(true);
    }

    /// <summary>
    /// 实体假删除异步 _repository.FakeDeleteAsync(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="repository"></param>
    /// <param name="entity"></param>
    /// <returns></returns>
    public static Task<int> FakeDeleteAsync<T>(this ISugarRepository repository, T entity) where T : EntityBase, new()
    {
        return repository.Context.FakeDeleteAsync(entity);
    }

    /// <summary>软删除单行并推进版本。应用业务可附加写入时的归属条件。</summary>
    public static Task<int> FakeDeleteAsync<T>(this ISqlSugarClient db, T entity,
        Expression<Func<T, bool>>? ownership = null) where T : EntityBase, new()
    {
        var update = db.Updateable(entity).ReSetValue(row => { row.IsDeleted = true; })
            .Where(row => row.Id == entity.Id && row.IsDeleted == false)
            .IgnoreColumns(true).EnableDiffLogEvent()
            .IncludeVersionedColumns(row => new { row.IsDeleted, row.UpdateTime, row.UpdatedId });
        if (ownership != null)
        {
            update = update.Where(ownership);
        }

        return update.ExecuteCommandWithOptLockAsync(true);
    }

    /*/// <summary>
    /// 更新实体并记录差异日志 _repository.UpdateWithDiffLog(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="repository"></param>
    /// <param name="entity"></param>
    /// <param name="ignoreAllNullColumns"></param>
    /// <returns></returns>
    public static int UpdateWithDiffLog<T>(this ISugarRepository repository, T entity, bool ignoreAllNullColumns = true) where T : EntityBase, new()
    {
        return repository.Context.UpdateWithDiffLog(entity, ignoreAllNullColumns);
    }

    /// <summary>
    /// 更新实体并记录差异日志 _repository.UpdateWithDiffLog(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="db"></param>
    /// <param name="entity"></param>
    /// <param name="ignoreAllNullColumns"></param>
    /// <returns></returns>
    public static int UpdateWithDiffLog<T>(this ISqlSugarClient db, T entity, bool ignoreAllNullColumns = true) where T : EntityBase, new()
    {
        return db.Updateable(entity)
                 .IgnoreColumns(ignoreAllNullColumns)
                 .EnableDiffLogEvent()
                 .ExecuteCommand();
    }
    */

    /// <summary>
    /// 更新实体并记录差异日志 _repository.UpdateWithDiffLogAsync(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="repository"></param>
    /// <param name="entity"></param>
    /// <param name="ignoreAllNullColumns"></param>
    /// <returns></returns>
    public static Task<int> UpdateWithDiffLogAsync<T>(this ISugarRepository repository, T entity, bool ignoreAllNullColumns = true) where T : EntityBase, new()
    {
        return repository.Context.UpdateWithDiffLogAsync(entity, ignoreAllNullColumns);
    }

    /// <summary>
    /// 更新实体并记录差异日志 _repository.UpdateWithDiffLogAsync(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="db"></param>
    /// <param name="entity"></param>
    /// <param name="ignoreAllNullColumns"></param>
    /// <returns></returns>
    public static Task<int> UpdateWithDiffLogAsync<T>(this ISqlSugarClient db, T entity, bool ignoreAllNullColumns = true) where T : EntityBase, new()
    {
        return db.Updateable(entity)
            .IgnoreColumns(ignoreAllNullColumns)
            .EnableDiffLogEvent()
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 使用实体当前版本执行原子更新，版本冲突时抛出 <see cref="VersionExceptions"/>。
    /// </summary>
    /// <typeparam name="T">带版本字段的实体类型。</typeparam>
    /// <param name="db">SqlSugar 客户端。</param>
    /// <param name="entity">包含主键和旧版本的实体快照。</param>
    /// <param name="ignoreAllNullColumns">是否忽略值为 null 的列。</param>
    /// <param name="enableDiffLog">是否记录差异日志。</param>
    /// <returns>受影响行数。</returns>
    public static Task<int> UpdateWithOptimisticLockAsync<T>(this ISqlSugarClient db, T entity, bool ignoreAllNullColumns = true, bool enableDiffLog = false) where T : EntityBase, new()
    {
        var updateable = db.Updateable(entity).IgnoreColumns(ignoreAllNullColumns);
        if (enableDiffLog)
        {
            updateable.EnableDiffLogEvent();
        }

        return updateable.ExecuteCommandWithOptLockAsync(true);
    }

    /// <summary>
    /// 使用实体当前版本执行原子更新，版本冲突时抛出 <see cref="VersionExceptions"/>。
    /// </summary>
    public static Task<int> UpdateWithOptimisticLockAsync<T>(this ISugarRepository repository, T entity, bool ignoreAllNullColumns = true, bool enableDiffLog = false) where T : EntityBase, new()
    {
        return repository.Context.UpdateWithOptimisticLockAsync(entity, ignoreAllNullColumns, enableDiffLog);
    }

    /*
    /// <summary>
    /// 新增实体并记录差异日志 _repository.InsertWithDiffLog(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="repository"></param>
    /// <param name="entity"></param>
    /// <returns></returns>
    public static int InsertWithDiffLog<T>(this ISugarRepository repository, T entity) where T : EntityBase, new()
    {
        return repository.Context.InsertWithDiffLog(entity);
    }

    /// <summary>
    /// 新增实体并记录差异日志 _repository.InsertWithDiffLog(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="db"></param>
    /// <param name="entity"></param>
    /// <returns></returns>
    public static int InsertWithDiffLog<T>(this ISqlSugarClient db, T entity) where T : EntityBase, new()
    {
        return db.Insertable(entity).EnableDiffLogEvent().ExecuteCommand();
    }*/

    /// <summary>
    /// 新增实体并记录差异日志 _repository.InsertWithDiffLogAsync(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="repository"></param>
    /// <param name="entity"></param>
    /// <returns></returns>
    public static Task<int> InsertWithDiffLogAsync<T>(this ISugarRepository repository, T entity) where T : EntityBase, new()
    {
        return repository.Context.InsertWithDiffLogAsync(entity);
    }

    /// <summary>
    /// 新增实体并记录差异日志 _repository.InsertWithDiffLog(entity)
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="db"></param>
    /// <param name="entity"></param>
    /// <returns></returns>
    public static Task<int> InsertWithDiffLogAsync<T>(this ISqlSugarClient db, T entity) where T : EntityBase, new()
    {
        return db.Insertable(entity).EnableDiffLogEvent().ExecuteCommandAsync();
    }

    /// <summary>
    /// 禁用过滤器-适用于更新和删除操作（只对当前请求有效，禁止使用异步）
    /// </summary>
    /// <param name="repository"></param>
    /// <param name="action">禁止异步</param>
    /// <returns></returns>
    public static void RunWithoutFilter(this ISugarRepository repository, Action action)
    {
        repository.Context.QueryFilter.ClearAndBackup(); // 清空并备份过滤器
        action.Invoke();
        repository.Context.QueryFilter.Restore(); // 还原过滤器
    }
}