namespace GameFrameX.Client.Api.GamePurchaseOrder.Dto;

/// <summary>登录票据中的玩家标识。</summary>
public abstract class PurchasePlayerRequest
{
    public string PlayerId { get; set; } = string.Empty;
}
