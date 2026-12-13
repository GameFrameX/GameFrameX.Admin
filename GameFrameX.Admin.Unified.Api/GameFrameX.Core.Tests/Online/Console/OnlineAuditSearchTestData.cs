using GameFrameX.Core.Tests.Online.Asset;
using GameFrameX.Application.GmCenter.Console.Dto;

namespace GameFrameX.Core.Tests.Online.Console;

internal static class OnlineAuditSearchTestData
{
    internal const long T4 = 1700000300;
    internal const long TB = 1700000250;

    internal static OnlineAssetTestSupport.FakeOnlineServerClient BuildOnlineEventFake()
    {
        var fake = new OnlineAssetTestSupport.FakeOnlineServerClient();
        fake.SetPayload(new OnlineAuditEventQueryResultResponse
        {
            Items = new List<OnlineAuditEventEntryResponse>
            {
                new()
                {
                    EventId = "oe-1",
                    CommandType = "asset.grant",
                    OperatorId = "op-77",
                    TargetPlayerId = "player-9",
                    OccurredAt = TB,
                    Summary = "人工发放",
                    CorrelationId = "corr-b",
                },
            },
        });
        return fake;
    }
}
