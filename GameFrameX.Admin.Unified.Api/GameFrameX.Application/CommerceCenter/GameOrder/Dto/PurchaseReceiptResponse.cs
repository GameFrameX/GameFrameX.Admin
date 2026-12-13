namespace GameFrameX.Application.CommerceCenter.GameOrder.Dto;

/// <summary>所属游戏服返回的采购发放核对凭证。</summary>
public sealed class PurchaseReceiptResponse
{
    /// <summary>原始发放意图。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;
    /// <summary>原始运营订单。</summary>
    public long OrderId { get; set; }
    /// <summary>游戏服已终止该意图，之后不会完成先前的发送。缺省表示尚不能证明终局未授予。</summary>
    public bool Final { get; set; }
    /// <summary>旧发送没有稳定键时，凭证须同时确认应用、角色、金额以及可追溯的接收记录。</summary>
    public long ApplicationId { get; set; }
    /// <summary>接收角色标识。</summary>
    public long RoleId { get; set; }
    /// <summary>原订单金额（分）。</summary>
    public uint Amount { get; set; }
    /// <summary>接收端持久保存的凭证标识。</summary>
    public string? ReceiptId { get; set; }
    /// <summary>该意图的权益已实际发放。</summary>
    public bool? Granted { get; set; }
}
