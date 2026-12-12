using GameFrameX.Foundation.Orm.Entity;

namespace GameFrameX.Entity.Business.Game;

/// <summary>可信应用玩家档案，集合由应用登录或已核实的业务关联建立，不复制全局登录身份。</summary>
[SugarTable(null, "应用玩家档案")]
[BusinessTable]
[IncrementTable]
[SugarIndex("ux_game_app_player_profile", nameof(ApplicationId), OrderByType.Asc, nameof(UserId), OrderByType.Asc, true)]
public sealed class GameAppPlayerProfileEntity : EntityBase
{
    /// <summary>档案所属应用。</summary>
    [SugarColumn(ColumnDescription = "应用Id")]
    public long ApplicationId { get; set; }

    /// <summary>全系统共享玩家身份，不随应用复制。</summary>
    [SugarColumn(ColumnDescription = "玩家Id")]
    public long UserId { get; set; }

    /// <summary>仅属于本应用的玩家状态，预留正常状态零值，不影响其他应用身份。</summary>
    [SugarColumn(ColumnDescription = "应用玩家状态", DefaultValue = "0")]
    public int Status { get; set; }
}
