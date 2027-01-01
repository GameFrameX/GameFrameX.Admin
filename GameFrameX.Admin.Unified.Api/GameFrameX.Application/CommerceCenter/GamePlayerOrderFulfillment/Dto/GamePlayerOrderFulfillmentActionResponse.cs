using GameFrameX.Entity.Enum;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;

/// <summary>
/// 玩家订单履约高风险动作输出（信封统一后为三 host 通用）：RefundAsync / CompensateAsync / ResendAsync 成功响应的 data 对象契约。
/// Admin 端点返回本对象交 ResponseEnvelopeFilter 自动包装 HttpJsonResultData，失败走 BusinessException 统一错误路径。
/// </summary>
public class GamePlayerOrderFulfillmentActionResponse
{
    /// <summary>
    /// 动作作用的订单 Id（取自账本行对应订单）。
    /// </summary>
    public long OrderId { get; set; }

    /// <summary>
    /// 动作落账的发放类型：退款为 Refund，人工补发为 Compensate，采购回执核对为 Purchase。
    /// </summary>
    public GamePlayerOrderFulfillmentTypeEnum Type { get; set; }
}