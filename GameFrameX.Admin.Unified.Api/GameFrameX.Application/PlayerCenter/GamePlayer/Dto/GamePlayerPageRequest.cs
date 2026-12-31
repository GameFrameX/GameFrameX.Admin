namespace GameFrameX.Application.PlayerCenter.GamePlayer.Dto;

/// <summary>
/// 游戏角色分页查询输入参数
/// </summary>
public class GamePlayerPageRequest : BaseAreaPageRequest
{
    /// <summary>
    /// 用户ID
    /// </summary>
    public long? UserId { get; set; }

    /// <summary>
    /// 角色ID
    /// </summary>
    public long? PlayerId { get; set; }

    /// <summary>
    /// 是否是沙盒账户
    /// </summary>
    public bool? IsSandbox { get; set; }

    /// <summary>
    /// 名称
    /// </summary>
    public string Name { get; set; } = null!;

    /// <summary>
    /// 角色当前的等级
    /// </summary>
    public long? Level { get; set; }

    /// <summary>
    /// 注册时间范围
    /// </summary>
    public List<long> RegisterTime { get; set; } = null!;

    /// <summary>
    /// 最后登录时间范围
    /// </summary>
    public List<long> LastLoginTime { get; set; } = null!;

    /// <summary>
    /// 累充最小值(分)
    /// </summary>
    public int? RechargeMin { get; set; }

    /// <summary>
    /// 累充最大值(分)
    /// </summary>
    public int? RechargeMax { get; set; }

}