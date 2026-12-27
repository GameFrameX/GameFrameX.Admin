using GameFrameX.Entity.Base;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Entity.Business.Game;

/// <summary>授权运营动作的请求记录。最终支付、退款和权益事实由关联原单及回执提供。</summary>
[SugarTable(null, "直连订单运营操作记录")]
[SugarIndex("idx_purchase_ops_order", nameof(ApplicationId), OrderByType.Asc, nameof(PurchaseOrderId), OrderByType.Asc)]
public sealed class GamePurchaseOperatorRequestEntity : EntityBasic
{
    [SugarColumn(ColumnDescription = "应用Id", DefaultValue = "0")]
    public long ApplicationId { get; set; }
    [SugarColumn(DefaultValue = "0")]
    public long PurchaseOrderId { get; set; }
    [SugarColumn(DefaultValue = "0")]
    public long OperatorId { get; set; }
    [SugarColumn(DefaultValue = "0")]
    public FulfillmentTypeEnum Action { get; set; }
    [SugarColumn(Length = EntityStringLength.Length512)] public string Reason { get; set; } = string.Empty;
}
