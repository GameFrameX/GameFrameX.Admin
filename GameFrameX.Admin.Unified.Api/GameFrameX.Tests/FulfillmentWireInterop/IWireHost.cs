using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

namespace FulfillmentWireInterop;

/// <summary>场景只依赖这组能力：真实实现走网络，自检实现在内存中按宿主契约模拟。</summary>
internal interface IWireHost
{
    Task<FulfillmentResponse> GrantAsync(GamePlayerOrderSendItemRequest request, bool wrongSecret = false);

    Task<FulfillmentResponse> QueryAsync(GamePlayerOrderQueryDeliveryRequest request);

    Task<FulfillmentResponse> RevokeAsync(GamePlayerOrderRefundRequest request);

    Task<JsonObject> FixtureStateAsync(string orderId);
}
