using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Entity.Business;

/// <summary>
/// 应用成员授权表：后台账号在指定应用中担任的应用角色模板。
/// </summary>
/// <remarks>
/// Application membership table: which application role templates a back-office account holds in a given application.
/// </remarks>
[SugarTable(null, "应用成员授权表")]
[SugarIndex("ux_application_member", nameof(ApplicationId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc, true)]
[BusinessTable]
[IncrementTable]
public class ApplicationMemberEntity : EntityBase
{
    /// <summary>
    /// 应用Id。
    /// </summary>
    /// <remarks>
    /// Application identifier.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }

    /// <summary>
    /// 后台账号Id。业务管理员取自后台账号表，超管取自平台超管身份表。
    /// </summary>
    /// <remarks>
    /// Back-office account identifier. Business administrators come from the account table and super administrators come from the platform super administrator table.
    /// </remarks>
    [SugarColumn(ColumnDescription = "后台账号Id", DefaultValue = "0")]
    public long UserId { get; set; }

    /// <summary>
    /// 应用角色模板Id。平台角色不得出现在成员授权中。
    /// </summary>
    /// <remarks>
    /// Application role template identifier. Platform roles must never appear in memberships.
    /// </remarks>
    [SugarColumn(ColumnDescription = "应用角色模板Id", DefaultValue = "0")]
    public long RoleId { get; set; }
}
