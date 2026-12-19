using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Entity.Log;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace GameFrameX.Core.Service.User;

/// <summary>
/// 共享后台账号删除的分域留痕：平台事件写入全局操作日志，逐应用撤权记录写入所属应用的操作日志。
/// </summary>
/// <remarks>
/// Domain-separated audit trail for deleting a shared back-office account: the platform event goes to the global operation log and one revocation record per application goes to that application's operation log.
/// <para>隐私边界：全局事件只含被删账号本身，不带应用名称、成员关系或业务载荷；逐应用记录只含该账号在该应用被作废的角色。两类写入都发生在删除账号的同一事务内，任一失败整体回滚。</para>
/// </remarks>
internal static class SharedAccountAuditRecorder
{
    /// <summary>后台账号删除事件名 / Event name of a back-office account deletion</summary>
    public const string AccountDeletedEvent = "BackOfficeAccountDeleted";

    /// <summary>应用成员授权作废事件名 / Event name of a membership revocation</summary>
    public const string MembershipRevokedEvent = "ApplicationMembershipRevoked";

    private const string ControllerName = "User";
    private const string ActionName = "Delete";
    private const string DisplayTitle = "删除用户";

    /// <summary>
    /// 记录平台级删除事件（最小内容：事件名与账号标识）。
    /// </summary>
    /// <param name="database">删除账号所在事务的数据库客户端 / Database client of the deleting transaction</param>
    /// <param name="operatorId">操作者账号Id / Operator account identifier</param>
    /// <param name="operatorAccount">操作者账号名，未登录态为空 / Operator account name, empty without a login state</param>
    /// <param name="operatorRealName">操作者姓名，未登录态为空 / Operator display name, empty without a login state</param>
    /// <param name="userId">被删除的账号Id / Identifier of the deleted account</param>
    /// <param name="account">被删除的账号名 / Name of the deleted account</param>
    public static async Task RecordAccountDeletedAsync(ISqlSugarClient database, long operatorId, string? operatorAccount, string? operatorRealName, long userId, string account)
    {
        var occurredAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var operation = new SystemLogOperationEntity
        {
            EventScope = "Global",
            ControllerName = ControllerName,
            ActionName = ActionName,
            DisplayTitle = DisplayTitle,
            LogLevel = LogLevel.Information,
            LogDateTime = occurredAt,
            CreatedId = operatorId,
            Account = operatorAccount,
            RealName = operatorRealName,
            Message = JsonHelper.Serialize(new { @event = AccountDeletedEvent, userId, account, }, JsonSerializerOptions.Default),
        };
        await database.Insertable(operation).ExecuteCommandAsync();
    }

    /// <summary>
    /// 为一个应用记录该账号在其下的授权作废（每个应用一条，只含该应用内被作废的角色）。
    /// </summary>
    /// <param name="database">删除账号所在事务的数据库客户端 / Database client of the deleting transaction</param>
    /// <param name="operatorId">操作者账号Id / Operator account identifier</param>
    /// <param name="operatorAccount">操作者账号名，未登录态为空 / Operator account name, empty without a login state</param>
    /// <param name="operatorRealName">操作者姓名，未登录态为空 / Operator display name, empty without a login state</param>
    /// <param name="userId">被删除的账号Id / Identifier of the deleted account</param>
    /// <param name="account">被删除的账号名 / Name of the deleted account</param>
    /// <param name="roleIds">在该应用被作废的角色模板Id集合 / Identifiers of the role templates revoked in this application</param>
    public static async Task RecordMembershipRevokedAsync(ISqlSugarClient database, long operatorId, string? operatorAccount, string? operatorRealName, long applicationId, long userId, string account, IReadOnlyCollection<long> roleIds)
    {
        var occurredAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var operation = new LogOperationEntity
        {
            ApplicationId = applicationId,
            SourceModule = "applicationMember",
            EventScope = "Application",
            ControllerName = ControllerName,
            ActionName = ActionName,
            DisplayTitle = DisplayTitle,
            LogLevel = LogLevel.Information,
            LogDateTime = occurredAt,
            CreatedId = operatorId,
            Account = operatorAccount,
            RealName = operatorRealName,
            Message = JsonHelper.Serialize(new { @event = MembershipRevokedEvent, userId, account, roleIds = roleIds.OrderBy(roleId => roleId).ToArray(), }, JsonSerializerOptions.Default),
        };
        await database.Insertable(operation).ExecuteCommandAsync();
    }
}
