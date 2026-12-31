namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

/// <summary>
/// 游戏服回执。发放、核对与扣除三个动作共用同一形状，放在统一信封的 data 字符串里。
/// 只有字段与账本行全等的终局回执（final=true 且 granted=true、committedAt&gt;0、receiptId 非空）才允许本地结算；
/// 查无记录返回 final=false，不代表终局未发放。
/// </summary>
public sealed class GamePlayerOrderDeliveryReceiptResponse
{
    /// <summary>是否已完成持久化发放或扣除。</summary>
    public bool Granted { get; set; }

    /// <summary>是否终局。false 表示尚无记录或仍在处理中。</summary>
    public bool Final { get; set; }

    /// <summary>游戏服回执编号。</summary>
    public string ReceiptId { get; set; } = string.Empty;

    /// <summary>游戏服持久化时刻（Unix 秒）。</summary>
    public long CommittedAt { get; set; }

    /// <summary>订单公开单号，必须与请求一致。</summary>
    public string OrderId { get; set; } = string.Empty;

    /// <summary>意图键，必须与请求一致。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>回执对应的意图道具摘要：与请求里的摘要全等才算这份回执属于本次意图。</summary>
    public string GrantDigest { get; set; } = string.Empty;

    /// <summary>实际发放或扣除的道具。</summary>
    public Dictionary<int, long> Items { get; set; } = new();
}
