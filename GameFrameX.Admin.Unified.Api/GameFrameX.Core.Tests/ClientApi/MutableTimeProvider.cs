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

/// <summary>可控时钟：按需推进，用于订单过期与游标失效。</summary>
internal sealed class MutableTimeProvider : TimeProvider
{
    private long _unixSeconds;

    public MutableTimeProvider(long unixSeconds)
    {
        _unixSeconds = unixSeconds;
    }

    public long UnixSeconds => Interlocked.Read(ref _unixSeconds);

    public void AdvanceSeconds(long seconds)
    {
        Interlocked.Add(ref _unixSeconds, seconds);
    }

    public override DateTimeOffset GetUtcNow()
    {
        return DateTimeOffset.FromUnixTimeSeconds(Interlocked.Read(ref _unixSeconds));
    }
}
