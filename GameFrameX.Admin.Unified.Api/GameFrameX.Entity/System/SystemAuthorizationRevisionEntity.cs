using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Entity.System;

/// <summary>
/// 平台授权代次。单行计数器：授权相关表的语句级触发器在每次授权变更时推进修订号，宿主以修订号判定客户端缓存的授权是否过期。
/// </summary>
/// <remarks>
/// Platform authorization revision. A single-row counter: statement triggers on the authorization tables advance it on every change,
/// and hosts compare it to decide whether a client's cached grants expired.
/// </remarks>
[SugarTable(null, "平台授权代次")]
public sealed class SystemAuthorizationRevisionEntity : EntityBase
{
    /// <summary>
    /// 授权修订号，每次授权变更由数据库触发器递增。
    /// </summary>
    /// <remarks>
    /// Authorization revision, incremented by a database trigger on every authorization change.
    /// </remarks>
    [SugarColumn(ColumnDescription = "授权修订号", DefaultValue = "0")]
    public long Revision { get; set; }
}
