using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Middleware;

/// <summary>仅为已认证玩家建立可信应用档案，永久保留停用和处罚证据。</summary>
/// <remarks>Creates an application association only after identity and application attribution are verified; historical disabled rows are never restored.</remarks>
public sealed class ApplicationPlayerProfileService : ITransientDependency
{
    private readonly ISqlSugarClient database;

    public ApplicationPlayerProfileService(ISqlSugarClient database)
    {
        this.database = database;
    }

    /// <summary>只读核对应用、账号、处罚与已有档案。无档案时返回空，不建立玩家关联。</summary>
    /// <remarks>Checks admission without creating a profile. Callers must independently verify ownership.</remarks>
    public async Task<GameAppPlayerProfileEntity?> FindEligibleProfileAsync(long applicationId, long userId)
    {
        if (applicationId <= 0 || userId <= 0)
        {
            throw new BadHttpRequestException("归属或身份无效", 403);
        }

        if (!await database.Queryable<ApplicationEntity>().AnyAsync(x => x.Id == applicationId && x.IsEnabled == true && x.IsDeleted == false))
        {
            throw new BadHttpRequestException("应用不可用", 404);
        }

        var user = await database.Queryable<GameUserEntity>().FirstAsync(x => x.Id == userId && x.IsDeleted == false);
        if (user == null || user.Status != GameUserStatus.Active)
        {
            throw new BadHttpRequestException("账号不可用", 403);
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (await database.Queryable<GamePenaltyEntity>().AnyAsync(x => x.ApplicationId == applicationId
                                                                        && x.TargetType == PenaltyTargetTypeEnum.Account && x.TargetId == userId.ToString()
                                                                        && x.Status == PenaltyStatusEnum.Active && (x.ExpireTime == null || x.ExpireTime > now)
                                                                        && (x.ActionType == PenaltyActionTypeEnum.Ban || x.ActionType == PenaltyActionTypeEnum.RestrictLogin)))
        {
            throw new BadHttpRequestException("应用玩家已受限制", 403);
        }

        // 普通查询的软删过滤不能用于首次建档判定，停用行仍占有唯一身份。
        var profile = await FindAsync(applicationId, userId);
        if (profile != null && (profile.IsDeleted == true || profile.Status != 0))
        {
            throw new BadHttpRequestException("应用玩家档案不可用", 403);
        }

        return profile;
    }

    /// <summary>校验共享账号与应用档案；唯一冲突后读取原行，绝不重新激活历史档案。</summary>
    /// <remarks>Existing deleted or restricted profiles deny admission. A concurrent unique-key conflict is resolved by reading the original row, without changing its lifecycle evidence.</remarks>
    /// <param name="applicationId">调用方已通过可信归属解析确认的应用 / Application established by trusted attribution.</param>
    /// <param name="userId">调用方已验证凭证且与请求目标一致的全局玩家 / Authenticated global player matching the requested subject.</param>
    /// <returns>准入并完成首次建联的异步任务 / Admission and first-association task.</returns>
    public async Task EnsureAsync(long applicationId, long userId)
    {
        var profile = await FindEligibleProfileAsync(applicationId, userId);
        if (profile == null)
        {
            try
            {
                await database.Insertable(new GameAppPlayerProfileEntity
                {
                    ApplicationId = applicationId, UserId = userId, Status = 0
                }).ExecuteCommandAsync();
            }
            catch
            {
                // 只有并发者确实插入同一唯一行才接受冲突；其余数据库错误原样上抛。
                profile = await FindAsync(applicationId, userId);
                if (profile == null)
                {
                    throw;
                }
            }

            profile ??= await FindAsync(applicationId, userId);
        }

        if (profile == null || profile.IsDeleted == true || profile.Status != 0)
        {
            throw new BadHttpRequestException("应用玩家档案不可用", 403);
        }
    }

    private Task<GameAppPlayerProfileEntity> FindAsync(long applicationId, long userId)
    {
        return database.Queryable<GameAppPlayerProfileEntity>().ClearFilter()
            .FirstAsync(x => x.ApplicationId == applicationId && x.UserId == userId);
    }
}