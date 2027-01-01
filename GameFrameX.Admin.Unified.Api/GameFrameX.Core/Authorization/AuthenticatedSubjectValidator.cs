using System.Security.Claims;
using GameFrameX.Core.Const;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Authorization;

/// <summary>
/// 已认证主体有效性读取：按令牌声明的账号类型直查账号表，确认账号仍然存在、未删除且未停用。
/// </summary>
/// <remarks>
/// Reads whether an authenticated back-office account is still active. The account row is read on every request and never cached,
/// so deleting or disabling an account rejects the account's existing sessions on their next request, on every node.
/// </remarks>
public static class AuthenticatedSubjectValidator
{
    /// <summary>
    /// 判定令牌对应的主体是否仍然有效。超级管理员账号取平台账号表，其余取业务账号表，与登录时的账号解析口径一致；
    /// 有效条件与登录相同：未删除且未显式停用。启用列为 NULL 表示未停用（与登录及全局启用过滤器一致，存量种子超管即为此形态）。
    /// 查询不做进程内缓存。
    /// </summary>
    /// <param name="sqlSugarClient">主库连接 / Main database connection</param>
    /// <param name="user">已通过令牌校验的登录身份 / The token-validated principal</param>
    /// <returns>账号存在、未删除且未显式停用时为 <c>true</c> / <c>true</c> when the account exists, is not deleted and is not explicitly disabled</returns>
    public static Task<bool> IsActiveAsync(ISqlSugarClient sqlSugarClient, ClaimsPrincipal user)
    {
        long.TryParse(user.FindFirst(ClaimConst.UserId)?.Value, out var userId);
        var superAdministrator = user.FindFirst(ClaimConst.AccountType)?.Value == ((int)AccountTypeEnum.SuperAdmin).ToString();
        return IsActiveAsync(sqlSugarClient, userId, superAdministrator);
    }

    /// <summary>后台任务按持久化账号复查有效状态；未保存账号类型时同时检查两类共享身份表。</summary>
    public static async Task<bool> IsActiveAsync(ISqlSugarClient sqlSugarClient, long userId, bool? superAdministrator = null)
    {
        if (userId <= 0)
        {
            return false;
        }

        if (superAdministrator != false && await sqlSugarClient.Queryable<SystemUserEntity>().ClearFilter()
                .AnyAsync(account => account.Id == userId && (account.IsDeleted == false || account.IsDeleted == null)
                                                          && (account.IsEnabled == true || account.IsEnabled == null)))
        {
            return true;
        }

        if (superAdministrator == true)
        {
            return false;
        }

        return await sqlSugarClient.Queryable<UserEntity>().ClearFilter()
            .AnyAsync(account => account.Id == userId && (account.IsDeleted == false || account.IsDeleted == null)
                                                      && (account.IsEnabled == true || account.IsEnabled == null));
    }
}