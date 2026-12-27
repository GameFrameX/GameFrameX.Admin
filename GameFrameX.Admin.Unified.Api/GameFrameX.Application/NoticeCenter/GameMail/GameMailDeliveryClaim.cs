using GameFrameX.Core.Service.Base;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.NoticeCenter.GameMail;

/// <summary>同步发送与后台任务共用的数据库发送权；无远端幂等协议，未知结果永久保留占位，须人工核对。</summary>
public static class GameMailDeliveryClaim
{
    /// <summary>仅持久化草稿且快照版本未变化时抢占；不得置于可回滚发送权的外层事务中调用。</summary>
    public static async Task<bool> TryClaimAsync(ISqlSugarClient database, GameMailEntity mail, Func<Task>? validateInstruction = null)
    {
        if (database.Ado.Transaction != null)
            { throw new InvalidOperationException("发送权必须在独立提交后才能调用游戏服。"); }
        if (validateInstruction == null) { return await ClaimDraftAsync(database, mail); }
        // 校验期间登记的指令行快照在提交前以版本条件确认；指令被并发改写时回滚重试，由重新校验的结果决定是否认领。
        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            using var scope = ParentSnapshots.BeginScope();
            await database.Ado.BeginTranAsync();
            try
            {
                await validateInstruction();
                var claimed = await ClaimDraftAsync(database, mail);
                await ParentSnapshots.ConfirmPendingAsync(database);
                await database.Ado.CommitTranAsync();
                return claimed;
            }
            catch
            {
                await database.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);
    }

    private static async Task<bool> ClaimDraftAsync(ISqlSugarClient database, GameMailEntity mail)
    {
        // 旧库空版本首次写入视为零；部分 provider 将读取到的 NULL 映射为实体初始值 0。
        var expected = mail.RowVersion.GetValueOrDefault();
        var claimedVersion = checked(expected + 1);
        return mail.Status == GameMailStatus.Draft && await database.Updateable<GameMailEntity>()
            .SetColumns(row => row.Status == GameMailStatus.Sending)
            .SetColumns(row => row.RowVersion == claimedVersion)
            .Where(row => row.Id == mail.Id && row.ApplicationId == mail.ApplicationId && row.IsDeleted == false
                && row.Status == GameMailStatus.Draft)
            .Where(row => row.RowVersion == expected || (expected == 0 && row.RowVersion == null))
            .ExecuteCommandAsync() == 1;
    }

    /// <summary>明确成功后只落定当前占位；本地失败不释放发送权，后续调用不得再次发送。</summary>
    public static async Task CompleteAsync(ISqlSugarClient database, GameMailEntity mail)
    {
        var claimedVersion = checked(mail.RowVersion.GetValueOrDefault() + 1);
        var rows = await database.Updateable<GameMailEntity>()
            .SetColumns(row => row.Status == GameMailStatus.Sent)
            .SetColumns(row => row.RowVersion == row.RowVersion + 1)
            .Where(row => row.Id == mail.Id && row.ApplicationId == mail.ApplicationId && row.IsDeleted == false
                && row.Status == GameMailStatus.Sending && row.RowVersion == claimedVersion)
            .ExecuteCommandAsync();
        if (rows != 1) { throw new InvalidOperationException("邮件发送结果未能落定，请核对游戏服记录；禁止重复发送。"); }
    }
}
