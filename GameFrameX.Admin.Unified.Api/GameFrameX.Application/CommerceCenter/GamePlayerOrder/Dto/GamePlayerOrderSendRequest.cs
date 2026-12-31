namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 玩家订单人工补发请求
/// </summary>
public class GamePlayerOrderSendRequest : BaseAddRequest
{
    /// <summary>
    /// 主键Id
    /// </summary>
    [Required(ErrorMessage = "主键Id不能为空")]
    public long Id { get; set; }
}