namespace GameFrameX.Application.CommerceCenter.GameOrder.Dto;

/// <summary>所属游戏服返回的采购发放核对凭证。</summary>
public sealed class PurchaseReceiptResponse
{
    /// <summary>原始发放意图。</summary>
    public string IdempotencyKey { get; set; } = string.Empty;
    /// <summary>原始运营订单。</summary>
    public long OrderId { get; set; }
    /// <summary>该意图的权益已实际发放。</summary>
    public bool Granted { get; set; }
}
