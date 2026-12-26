using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>授权运营动作的请求记录。最终支付、退款和权益事实由关联原单及回执提供。</summary>
[SugarTable(null, "直连订单运营操作记录")]
[BusinessTable]
[SugarIndex("idx_purchase_ops_order", nameof(ApplicationId), OrderByType.Asc, nameof(PurchaseOrderId), OrderByType.Asc)]
public sealed class GamePurchaseOperatorRequestEntity : EntityBasic
{
    public long ApplicationId { get; set; }
    public long PurchaseOrderId { get; set; }
    public long OperatorId { get; set; }
    public FulfillmentTypeEnum Action { get; set; }
    [SugarColumn(Length = EntityStringLength.Length512)] public string Reason { get; set; } = string.Empty;
}
