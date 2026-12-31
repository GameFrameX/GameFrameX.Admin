namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>游戏服调用的类型：回执分类据此区分「本次请求未发出」与「按键核对查到的权威答复」。</summary>
public enum FulfillmentOperation
{
    /// <summary>发放道具（req_player_send_item）。</summary>
    Grant,

    /// <summary>扣除道具（req_player_refund_order）。</summary>
    Revoke,

    /// <summary>按键核对回执（query_player_send_item）：只读，业务码不证明是否发放。</summary>
    Query,
}
