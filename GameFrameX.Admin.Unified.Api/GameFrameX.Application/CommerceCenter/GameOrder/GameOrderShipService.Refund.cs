using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.ServerCenter;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;

namespace GameFrameX.Application.CommerceCenter.GameOrder;

public partial class GameOrderShipService
{
    private Task<GameOrderFulfillmentEntity> RefundIntentAsync(GameOrderEntity order) =>
        _db.Queryable<GameOrderFulfillmentEntity>().FirstAsync(row => row.ApplicationId == order.ApplicationId
            && row.OrderId == order.Id && row.Type == FulfillmentTypeEnum.Refund);

    private async Task<HttpJsonResultData<BaseOperationAckResponse>> SettlePurchaseAndRefundAsync(GameOrderEntity order, string key)
    {
        var result = await CommitPurchaseAsync(order, key);
        return result.IsSuccess ? await ContinueRecordedRefundAsync(order) : result;
    }

    /// <summary>在订单工作流锁内衔接已提交的采购与退款事实。未知采购保留意图，明确未发直接作废，可信发放按键单次扣回。</summary>
    private async Task<HttpJsonResultData<BaseOperationAckResponse>> ContinueRecordedRefundAsync(GameOrderEntity order)
    {
        var refund = await RefundIntentAsync(order);
        if (refund == null || refund.Status is FulfillmentStatusEnum.Success or FulfillmentStatusEnum.Voided)
            { return HttpJsonResultData<BaseOperationAckResponse>.Success(); }
        var purchase = await InSettlementAsync(order.Id, ReadPurchaseAsync);
        if (purchase?.Status is FulfillmentStatusEnum.Pending or FulfillmentStatusEnum.AwaitingConfirmation)
            { return HttpJsonResultData<BaseOperationAckResponse>.Fail("退款意图已保存，采购发放待核对"); }
        if (purchase?.Status == FulfillmentStatusEnum.GrantConfirmed)
        {
            var settled = await CommitPurchaseAsync(order, purchase.IdempotencyKey);
            if (!settled.IsSuccess) { return settled; }
        }
        order = await GetOrderAsync(order.Id);
        if (order.Status is OrderStatusEnum.Unpaid or OrderStatusEnum.NotShipped)
        {
            if (purchase != null && purchase.Status != FulfillmentStatusEnum.Failed)
                { return HttpJsonResultData<BaseOperationAckResponse>.Fail("退款采购事实不一致"); }
            await InSettlementAsync(order.Id, async current =>
            {
                await UpdateStatusAsync(current.Id, OrderStatusEnum.Voided);
                return await SetRefundStatusAsync(refund.Id, FulfillmentStatusEnum.Voided);
            });
            return HttpJsonResultData<BaseOperationAckResponse>.Success();
        }
        if (order.Status != OrderStatusEnum.Shipped)
            { return HttpJsonResultData<BaseOperationAckResponse>.Fail("订单退款状态待核对"); }
        if (refund.Status != FulfillmentStatusEnum.GrantConfirmed)
        {
            if (refund.Status == FulfillmentStatusEnum.Pending || refund.DispatchProtocol == "refund-unknown")
                { return HttpJsonResultData<BaseOperationAckResponse>.Fail("退款扣回回执待核对"); }
            var playerId = await GetPlayerIdAsync(order);
            var area = await GetGameAreaAsync(order);
            var request = new PlayerRefundOrderRequest {
                IdempotencyKey = refund.IdempotencyKey, AccountId = order.AccountId ?? string.Empty, ProductId = order.Sku,
                OrderId = order.OrderId ?? order.Id.ToString(), RoleId = playerId, IsRecharge = true, IsSandbox = order.IsSandbox ?? false,
                Items = GetPlayerCreateOrderResult(order).RewardsItem, Amount = order.Amount, Channel = order.Channel ?? string.Empty,
                PayChannel = order.PayChannel ?? string.Empty, Platform = order.Platform ?? string.Empty, Reason = refund.FailureReason ?? string.Empty
            };
            var endpoint = GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, "req_player_refund_order");
            using (var client = _httpClientFactory.CreateClient())
            {
                await InSettlementAsync(order.Id, _ => SetRefundStatusAsync(refund.Id, FulfillmentStatusEnum.Pending));
                try
                {
                    var receipt = await client.PostJsonToStringAsync(endpoint, request);
                    RequireReceiptCode(receipt);
                    var response = receipt.ToHttpJsonResult<PlayerRefundOrderResponse>();
                    if (!response.IsSuccess)
                    {
                        await _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => new GameOrderFulfillmentEntity
                            { Status = FulfillmentStatusEnum.Failed, FailureReason = response.Message + " | " + request.Reason })
                            .Where(row => row.Id == refund.Id).ExecuteCommandAsync();
                        return HttpJsonResultData<BaseOperationAckResponse>.Fail("退款扣除失败: " + response.Message);
                    }
                    await _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => new GameOrderFulfillmentEntity
                        { Status = FulfillmentStatusEnum.GrantConfirmed, ReceiverReceipt = receipt })
                        .Where(row => row.Id == refund.Id).ExecuteCommandAsync();
                }
                catch
                {
                    await _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => new GameOrderFulfillmentEntity
                        { Status = FulfillmentStatusEnum.AwaitingConfirmation, DispatchProtocol = "refund-unknown" })
                        .Where(row => row.Id == refund.Id && row.Status == FulfillmentStatusEnum.Pending).ExecuteCommandAsync();
                    throw;
                }
            }
        }
        await InSettlementAsync(order.Id, async current =>
        {
            if (current.Status != OrderStatusEnum.Shipped) { throw new InvalidOperationException("退款结算订单状态已变化"); }
            if (purchase != null)
            {
                var amount = checked((int)current.Amount);
                var role = await GetPlayerIdAsync(current);
                var changed = await _db.Updateable<GameRoleEntity>().SetColumns(row => row.AllRecharge == row.AllRecharge - amount)
                    .Where(row => row.Id == role && row.AllRecharge >= amount).ExecuteCommandAsync();
                if (changed != 1) { throw new InvalidOperationException("采购累充不足，退款结算待核对"); }
            }
            await UpdateStatusAsync(current.Id, OrderStatusEnum.Refunded);
            return await SetRefundStatusAsync(refund.Id, FulfillmentStatusEnum.Success);
        });
        return HttpJsonResultData<BaseOperationAckResponse>.Success();
    }

    private Task<int> SetRefundStatusAsync(long id, FulfillmentStatusEnum status) =>
        _db.Updateable<GameOrderFulfillmentEntity>().SetColumns(row => row.Status == status).Where(row => row.Id == id).ExecuteCommandAsync();
}
