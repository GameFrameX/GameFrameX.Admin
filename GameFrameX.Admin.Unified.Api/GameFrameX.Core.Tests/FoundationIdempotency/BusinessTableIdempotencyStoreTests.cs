using GameFrameX.Application.GmCenter.GameAntiCheatEvent;
using GameFrameX.Client.Api.Integrations.Advertisement;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Foundation.Idempotency;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Utility;

namespace GameFrameX.Core.Tests.FoundationIdempotency;

/// <summary>
/// 业务表即 Store 的 Foundation 接口契约测试（独立 PostgreSQL 测试库）：
/// 反作弊事件表（插入即占位即执行）与广告奖励账本表（claim Pending → 落定），
/// 验证各站点独立规则下的 <see cref="IIdempotencyStore"/> 硬性契约——并发恰一（唯一索引仲裁）、
/// 法定覆盖（仅广告账本 Failed 可重试复用）、状态映射回放、落定缺失抛错。仲裁语义被破坏时测试红。
/// 发货账本不再实现 IIdempotencyStore，其状态推进由 GamePlayerOrderFulfillmentDispatcher 测试覆盖。
/// </summary>
public sealed class BusinessTableIdempotencyStoreTests : IDisposable
{
    private readonly ClientApiTestDb _db = new();
    private readonly long _packageId;

    public BusinessTableIdempotencyStoreTests()
    {
        _packageId = _db.SeedPackage(6001, "test.reward").Id;
    }

    [Fact]
    public async Task AntiCheatStore_RepeatedOccupation_ExactlyOneSucceeds()
    {
        _db.InitBusinessTables(typeof(GameAntiCheatEventEntity));

        // 顺序重复占位：仅首次成功（并发恰一由 ux_anticheat_idempotency 唯一索引在库层仲裁，
        // 此处仅验证顺序重入）
        var results = new List<bool>();
        for (var i = 0; i < 8; i++)
        {
            var store = new AntiCheatEventIdempotencyStore(_db.Repository<GameAntiCheatEventEntity>(), BuildAntiCheatTemplate("anticheat-key-concurrent"));
            results.Add(await store.TryBeginProcessingAsync(BuildRecord(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-concurrent")));
        }

        Assert.Single(results, succeeded => succeeded);
        var rows = await _db.MainDb.Queryable<GameAntiCheatEventEntity>().Where(u => u.IdempotencyKey == "anticheat-key-concurrent").ToListAsync();
        Assert.Single(rows);
    }

    [Fact]
    public async Task AntiCheatStore_ExistingEvent_ReplaysAsCompleted()
    {
        _db.InitBusinessTables(typeof(GameAntiCheatEventEntity));

        var store = new AntiCheatEventIdempotencyStore(_db.Repository<GameAntiCheatEventEntity>(), BuildAntiCheatTemplate("anticheat-key-replay"));
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-replay")));

        var record = await store.TryGetRecordAsync(new IdempotencyRecordIdentifier(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-replay"));
        Assert.NotNull(record);
        Assert.Equal(IdempotencyStatus.Completed, record!.Status);

        // 重复占位：既有事件恒为已完成，占位失败（Replay）
        Assert.False(await store.TryBeginProcessingAsync(BuildRecord(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-replay")));
    }

    [Fact]
    public async Task AntiCheatStore_FailAsync_RemovesOccupationRow()
    {
        _db.InitBusinessTables(typeof(GameAntiCheatEventEntity));

        var store = new AntiCheatEventIdempotencyStore(_db.Repository<GameAntiCheatEventEntity>(), BuildAntiCheatTemplate("anticheat-key-fail"));
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-fail")));

        await store.FailAsync(new IdempotencyFailureRequest(new IdempotencyRecordIdentifier(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-fail"), 0));

        Assert.Null(await store.TryGetRecordAsync(new IdempotencyRecordIdentifier(AntiCheatEventIdempotencyStore.IdempotencyScope, "anticheat-key-fail")));
    }

    [Fact]
    public async Task AdvertisementRewardStore_ClaimsPendingRow_AndBlocksReOccupation()
    {
        _db.InitBusinessTables(typeof(GameAdvertisementRewardEntity));

        var store = new AdvertisementRewardLedgerIdempotencyStore(_db.Repository<GameAdvertisementRewardEntity>(), BuildAdvertisementRewardTemplate($"adreward:{_packageId}:topon:adreward-key-claim"));
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-claim")));

        // Pending 占用中：占位失败 → 协调器判 Busy / 等待
        Assert.False(await store.TryBeginProcessingAsync(BuildRecord(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-claim")));

        var record = await store.TryGetRecordAsync(new IdempotencyRecordIdentifier(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-claim"));
        Assert.Equal(IdempotencyStatus.Processing, record!.Status);
    }

    [Fact]
    public async Task AdvertisementRewardStore_FailedRow_AllowsLegalReOccupation()
    {
        _db.InitBusinessTables(typeof(GameAdvertisementRewardEntity));

        var store = new AdvertisementRewardLedgerIdempotencyStore(_db.Repository<GameAdvertisementRewardEntity>(), BuildAdvertisementRewardTemplate($"adreward:{_packageId}:topon:adreward-key-retry"));
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-retry")));
        await store.FailAsync(new IdempotencyFailureRequest(new IdempotencyRecordIdentifier(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-retry"), 0));

        // 法定覆盖：存量 Failed 重试复用同一行（翻回 Pending）
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-retry")));

        var rows = await _db.MainDb.Queryable<GameAdvertisementRewardEntity>().Where(u => u.IdempotencyKey == $"adreward:{_packageId}:topon:adreward-key-retry").ToListAsync();
        Assert.Single(rows);
        Assert.Equal(AdvertisementRewardStatusEnum.Pending, rows[0].Status);
    }

    [Fact]
    public async Task AdvertisementRewardStore_CompleteSettlesSuccess_AndReplaysAsCompleted()
    {
        _db.InitBusinessTables(typeof(GameAdvertisementRewardEntity));
        var identifier = new IdempotencyRecordIdentifier(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-complete");

        var store = new AdvertisementRewardLedgerIdempotencyStore(_db.Repository<GameAdvertisementRewardEntity>(), BuildAdvertisementRewardTemplate($"adreward:{_packageId}:topon:adreward-key-complete"));
        Assert.True(await store.TryBeginProcessingAsync(BuildRecord(identifier.IdempotencyScope, identifier.IdempotencyKey)));
        await store.CompleteAsync(new IdempotencyCompletionRequest(identifier, ReadOnlyMemory<byte>.Empty, 0));

        var record = await store.TryGetRecordAsync(identifier);
        Assert.Equal(IdempotencyStatus.Completed, record!.Status);

        // 已发放：占位失败（Replay 口径）
        Assert.False(await store.TryBeginProcessingAsync(BuildRecord(identifier.IdempotencyScope, identifier.IdempotencyKey)));
    }

    [Fact]
    public async Task AdvertisementRewardStore_SettleWithoutRecord_Throws()
    {
        _db.InitBusinessTables(typeof(GameAdvertisementRewardEntity));

        var store = new AdvertisementRewardLedgerIdempotencyStore(_db.Repository<GameAdvertisementRewardEntity>(), BuildAdvertisementRewardTemplate($"adreward:{_packageId}:topon:adreward-key-missing"));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.CompleteAsync(new IdempotencyCompletionRequest(new IdempotencyRecordIdentifier(AdvertisementRewardLedgerIdempotencyStore.IdempotencyScope, $"adreward:{_packageId}:topon:adreward-key-missing"), ReadOnlyMemory<byte>.Empty, 0)));
    }


    private static IdempotencyRecord BuildRecord(string scope, string key)
    {
        var now = TimerHelper.UnixTimeMilliseconds();
        return new IdempotencyRecord(scope, key, "digest-" + key, IdempotencyStatus.Processing, null, now, now + 86_400_000L, null);
    }

    private GameAntiCheatEventEntity BuildAntiCheatTemplate(string idempotencyKey)
    {
        return new GameAntiCheatEventEntity
        {
            ApplicationId = _db.TestApplication.Id,
            Provider = AntiCheatProviderEnum.Custom,
            ProviderName = "test",
            ProviderEventId = "event-1",
            TargetType = AntiCheatTargetTypeEnum.Player,
            TargetId = "role-1",
            RiskLevel = RiskLevelEnum.Medium,
            EvidenceSummary = "test evidence",
            SuggestedAction = AntiCheatSuggestedActionEnum.None,
            SuggestedActionNote = string.Empty,
            OccurredTime = TimerHelper.UnixTimeMilliseconds(),
            IdempotencyKey = idempotencyKey,
            CreatedName = "test",
            ReviewDecision = string.Empty,
            ReviewNote = string.Empty,
        };
    }

    private GameAdvertisementRewardEntity BuildAdvertisementRewardTemplate(string idempotencyKey)
    {
        return new GameAdvertisementRewardEntity
        {
            PackageId = _packageId,
            Provider = "TopOn",
            TransactionId = idempotencyKey.Split(':', 4)[3],
            AdvertisementUnit = "unit-1",
            PlayerId = string.Empty,
            UserId = 0,
            AreaId = 0,
            RewardItem = "coin",
            RewardAmount = "10",
            Status = AdvertisementRewardStatusEnum.Pending,
            IdempotencyKey = idempotencyKey,
#pragma warning disable CS8625 // 实体 FailureReason 声明非空但 DB 列允许 NULL；测试模板默认 NULL
            FailureReason = null,
#pragma warning restore CS8625
            IsSandbox = false,
            CreatedTime = TimerHelper.UnixTimeSeconds(),
        };
    }


    public void Dispose()
    {
        _db.Dispose();
    }
}
