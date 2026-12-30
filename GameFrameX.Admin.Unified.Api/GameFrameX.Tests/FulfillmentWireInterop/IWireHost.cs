using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GameOrder.Dto;
using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;

namespace FulfillmentWireInterop;

/// <summary>场景只依赖这组能力：真实实现走网络，自检实现在内存中按宿主契约模拟。</summary>
internal interface IWireHost
{
    Task<FulfillmentResponse> GrantAsync(PlayerSendItemRequest request, bool wrongSecret = false);

    Task<FulfillmentResponse> QueryAsync(PlayerSendItemQueryRequest request);

    Task<FulfillmentResponse> RevokeAsync(PlayerRefundOrderRequest request);

    Task<JsonObject> FixtureStateAsync(string orderId);
}
