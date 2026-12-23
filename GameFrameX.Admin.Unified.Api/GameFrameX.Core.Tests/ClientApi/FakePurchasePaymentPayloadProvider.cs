using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Payment.Abstract;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>测试用支付载荷提供者：返回可识别的假载荷并计数，绝不访问网络。</summary>
internal sealed class FakePurchasePaymentPayloadProvider : IPurchasePaymentPayloadProvider
{
    private readonly bool _available;
    private int _calls;

    public FakePurchasePaymentPayloadProvider(string channel = "wechatminigame", bool available = true)
    {
        Channel = channel;
        _available = available;
    }

    public int Calls => _calls;

    public string Channel { get; }

    public Task<JsonElement?> CreatePayloadAsync(PurchasePaymentOrder order, HttpClient httpClient, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        if (!_available)
        {
            return Task.FromResult<JsonElement?>(null);
        }

        return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new
        {
            version = 1,
            channel = Channel,
            outTradeNo = order.PublicOrderId,
            marker = "fake-payload",
        }));
    }
}
