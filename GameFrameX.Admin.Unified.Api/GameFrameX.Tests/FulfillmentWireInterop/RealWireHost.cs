using System.Text.Json.Nodes;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Entity.Business.Game;

namespace FulfillmentWireInterop;

/// <summary>真实宿主：真实 FulfillmentClient 走网络到线协议宿主；错误密钥客户端用于 401 场景。</summary>
internal sealed class RealWireHost : IWireHost
{
    private readonly FulfillmentClient _good;
    private readonly FulfillmentClient _bad;
    private readonly HttpClient _fixture = new();

    public RealWireHost(string url, FulfillmentClient good, FulfillmentClient bad)
    {
        _good = good;
        _bad = bad;
        Area = new GameAreaEntity { HttpManageUrl = url.TrimEnd('/'), FulfillmentApiPrefix = "game/api" };
    }

    private GameAreaEntity Area { get; }

    public Task<FulfillmentResponse> GrantAsync(GamePlayerOrderSendItemRequest request, bool wrongSecret = false)
    {
        return (wrongSecret ? _bad : _good).GrantAsync(Area, request, CancellationToken.None);
    }

    public Task<FulfillmentResponse> QueryAsync(GamePlayerOrderQueryDeliveryRequest request)
    {
        return _good.QueryAsync(Area, request, CancellationToken.None);
    }

    public Task<FulfillmentResponse> RevokeAsync(GamePlayerOrderRefundRequest request)
    {
        return _good.RevokeAsync(Area, request, CancellationToken.None);
    }

    public async Task<JsonObject> FixtureStateAsync(string orderId)
    {
        using var response = await _fixture.GetAsync($"{Area.HttpManageUrl}/fixture/state?orderId={Uri.EscapeDataString(orderId)}");
        var body = await response.Content.ReadAsStringAsync();
        Check.That(response.IsSuccessStatusCode, $"fixture state {orderId}: HTTP {(int)response.StatusCode} {body}");
        return JsonNode.Parse(body) as JsonObject ?? throw new ScenarioFailure($"fixture state {orderId}: not a JSON object");
    }
}