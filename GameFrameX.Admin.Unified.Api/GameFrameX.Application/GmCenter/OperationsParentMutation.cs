using GameFrameX.Foundation.Json;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.GmCenter;

/// <summary>远程动作在父链锁事务内持久化已校验请求，网络调用在提交后进行。未知结果保留占位，不回滚为可重试。</summary>
internal static class OperationsParentMutation
{
    /// <summary>调用方持有原目标与权威父链锁；保存快照之前拒绝未核对结果和一次性动作的重复执行。</summary>
    internal static async Task<OperationsParentMutationEntity> ClaimAsync(ISqlSugarClient database, long applicationId,
        long targetId, string route, object snapshot, bool once = false)
    {
        if (database.Ado.Transaction == null)
        {
            throw new InvalidOperationException("Operation claim requires a transaction.");
        }

        if (await database.Queryable<OperationsParentMutationEntity>().ClearFilter()
                .AnyAsync(row => row.ApplicationId == applicationId && row.TargetId == targetId && (row.Completed == false || (once && row.Route == route))))
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        var operation = new OperationsParentMutationEntity
        {
            ApplicationId = applicationId, TargetId = targetId, Route = route,
            SnapshotJson = JsonHelper.Serialize(snapshot, JsonSerializerOptions.Default), Completed = false
        };
        OperationsApplicationReferences.RequireSingleRow(await database.Insertable(operation).ExecuteCommandAsync());
        return operation;
    }

    /// <summary>与本地业务结果同事务确认操作，禁止先清理占位后写业务状态。</summary>
    internal static async Task CompleteAsync(ISqlSugarClient database, OperationsParentMutationEntity operation)
    {
        if (database.Ado.Transaction == null)
        {
            throw new InvalidOperationException("Operation completion requires a transaction.");
        }

        OperationsApplicationReferences.RequireSingleRow(await database.Updateable<OperationsParentMutationEntity>()
            .SetColumns(row => row.Completed == true)
            .Where(row => row.Id == operation.Id && row.ApplicationId == operation.ApplicationId && row.Completed == false)
            .ExecuteCommandAsync());
    }
}