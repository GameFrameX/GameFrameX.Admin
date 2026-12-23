using GameFrameX.Entity.Enum;
using System.Linq.Expressions;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>在事件范围和来源权限之内，普通账号不能读取或清理超级管理员及其历史登录记录。</summary>
internal static class AuditActorVisibility
{
    internal static Expression<Func<TLog, bool>> For<TLog>(ISqlSugarClient database, CurrentUserContext actor) where TLog : EntityBase, new()
    {
        if (actor.SuperAdmin)
        {
            return row => true;
        }

        // 包含软删账号，防止账号退场后旧日志重新对普通运营可见。
        var administrators = database.Queryable<SystemUserEntity>()
            .ClearFilter().Where(user => user.AccountType == AccountTypeEnum.SuperAdmin)
            .Select(user => new { user.Id, user.Account }).ToList();
        var identities = administrators.Select(user => (long?)user.Id).ToArray();
        var accounts = administrators.Select(user => user.Account).Append("superadmin").Distinct().ToArray();
        var parameter = Expression.Parameter(typeof(TLog), "row");
        var createdId = Expression.Convert(Expression.Property(parameter, nameof(EntityBase.CreatedId)), typeof(long?));
        var containsIdentity = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { typeof(long?) }, Expression.Constant(identities), createdId);
        Expression body = Expression.OrElse(Expression.Equal(createdId, Expression.Constant(null, typeof(long?))), Expression.Not(containsIdentity));
        var accountProperty = typeof(TLog).GetProperty(nameof(GameFrameX.Entity.Log.LogVisitFields.Account));
        if (accountProperty != null)
        {
            var account = Expression.Property(parameter, accountProperty);
            var containsAccount = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { typeof(string) }, Expression.Constant(accounts), account);
            body = Expression.AndAlso(body, Expression.OrElse(Expression.Equal(account, Expression.Constant(null, typeof(string))), Expression.Not(containsAccount)));
        }

        return Expression.Lambda<Func<TLog, bool>>(body, parameter);
    }
}
