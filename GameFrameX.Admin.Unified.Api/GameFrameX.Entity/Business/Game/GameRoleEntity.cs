using GameFrameX.Entity.Base;

namespace GameFrameX.Entity.Business.Game;

/// <summary>
/// 游戏角色
/// </summary>
[SugarTable(null, "游戏角色")]
[BusinessTable]
[IncrementTable]
public class GameRoleEntity : EntityBasicSelect
{

    /// <summary>
    /// 用户ID
    /// </summary>
    [SugarColumn(ColumnDescription = "用户ID", DefaultValue = "0")]
    public long UserId { get; set; }

    /// <summary>
    /// 区服Id
    /// </summary>
    [SugarColumn(ColumnDescription = "区服Id", DefaultValue = "0")]
    public long AreaId { get; set; }

    /// <summary>
    /// 等级
    /// </summary>
    [SugarColumn(ColumnDescription = "等级")]
    public int? Level { get; set; }

    /// <summary>
    /// 角色沙盒白名单，仅 true 生效
    /// </summary>
    [SugarColumn(ColumnDescription = "角色沙盒白名单，仅 true 生效", DefaultValue = "false")]
    public bool? IsSandbox { get; set; }

    /// <summary>
    /// 最后一次登录时间。
    /// </summary>
    [SugarColumn(ColumnDescription = "最后一次登录时间", DefaultValue = "0")]
    public long LastLoginTime { get; set; }

    /// <summary>
    /// 角色状态
    /// </summary>
    [SugarColumn(ColumnDescription = "角色状态")]
    public int? State { get; set; }

    /// <summary>
    /// 角色头像
    /// </summary>
    [SugarColumn(ColumnDescription = "角色头像")]
    public uint? Avatar { get; set; }

    /// <summary>
    /// 角色当前经验
    /// </summary>
    [SugarColumn(ColumnDescription = "角色当前经验")]
    public ulong? CurrentExp { get; set; }

    /// <summary>
    /// 当前关卡配置id
    /// </summary>
    [SugarColumn(ColumnDescription = "当前关卡配置id")]
    public int? CurrentLevelConfigId { get; set; }

    /// <summary>
    /// 性别
    /// </summary>
    [SugarColumn(ColumnDescription = "性别")]
    public bool? Gender { get; set; }

    /// <summary>
    /// 角色头像框
    /// </summary>
    [SugarColumn(ColumnDescription = "角色头像框")]
    public uint? AvatarFrame { get; set; }

    /// <summary>
    /// 累充金额(分)
    /// </summary>
    [SugarColumn(ColumnDescription = "累充金额")]
    public int? AllRecharge { get; set; }

    /// <summary>
    /// 在线时间分
    /// </summary>
    [SugarColumn(ColumnDescription = "在线总时长")]
    public long? OnlineTime { get; set; }
}