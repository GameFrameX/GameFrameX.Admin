using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>玩家订单 API 与运营后台共用原单退款状态转换。</summary>
public sealed class PurchaseOrderRefundService : GameFrameX.Core.Service.Business.PurchaseOrderRefundOperations
{
    public PurchaseOrderRefundService(ISqlSugarClient database, TimeProvider clock) : base(database, clock) { }
}
