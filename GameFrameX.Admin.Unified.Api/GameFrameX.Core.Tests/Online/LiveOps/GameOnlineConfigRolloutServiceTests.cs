using System.Collections.Generic;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Application.GmCenter.LiveOps.ConfigRollout;
using GameFrameX.Application.GmCenter.LiveOps.ConfigRollout.Dto;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Extension;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Game.Online;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.Online.LiveOps;

//  / （vault: .7-.8 / .12）：配置灰度版本行服务测试（fake 单一入口，联调延后）。
// 覆盖：Percent 边界（0 拒 / 101 拒 / 1 与 100 收）、ConfigKey 数字校验、分群未同步拒绝、
// 版本递增分配 + 旧生效行置 RolledBack、回滚 = 版本化新行（TargetVersion 指向恢复目标 + 语义字段拷贝）、
// 回滚目标不存在拒绝、下发失败删行重抛（不留半生效审计行）。
public sealed class GameOnlineConfigRolloutServiceTests : IDisposable
{
    private const long Area1001 = 2001;
    private const long SegmentSynced = 7001;

    private readonly LegacyAdminTestDatabase _database = new("gameOnlineConfigRollout/publish", "gameOnlineConfigRollout/rollback");
    private readonly SqlSugarScope _db;
    private readonly FakeDispatchService _dispatch = new FakeDispatchService();

    public GameOnlineConfigRolloutServiceTests()
    {
        _db = _database.MainDb;
        _database.SeedAreaClassify(100);
        _database.SeedArea(Area1001, 100);
        _db.CodeFirst.InitTables(
            typeof(GameOnlineConfigRolloutEntity),
            typeof(GameOnlinePlayerSegmentEntity), typeof(GameAppRemoteConfigEntity), typeof(OperationsParentMutationEntity));
    }

    /// <summary>
    /// Percent 边界：0（无意义）与 101（越界）拒绝，且不产生任何版本行。
    /// </summary>
    [Fact]
    public async Task PublishAsync_RejectsPercentZeroAndBeyondHundred()
    {
        await SeedAsync();
        var service = CreateService();

        await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(NewPublish(0)));
        await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(NewPublish(101)));

        Assert.Equal(0, await _db.Queryable<GameOnlineConfigRolloutEntity>().CountAsync());
    }

    /// <summary>
    /// Percent 合法边界：1 与 100 均可发布；版本号按配置维度递增，旧生效行置 RolledBack，Online 确认版本回写。
    /// </summary>
    [Fact]
    public async Task PublishAsync_AcceptsBoundariesOneAndHundred_AndVersionsIncrement()
    {
        await SeedAsync();
        var service = CreateService();

        var first = await service.PublishAsync(NewPublish(1));
        var second = await service.PublishAsync(NewPublish(100));

        Assert.Equal(1, first.ConfigVersion);
        Assert.Equal(2, second.ConfigVersion);
        Assert.Equal(OnlineConfigRolloutStatus.Published, second.Status);
        Assert.Equal("cv-publish", second.OnlineConfirmVersion); // fake 回执回写

        // 旧生效行被替代：v1 → RolledBack，v2 为唯一生效行
        var rows = await _db.Queryable<GameOnlineConfigRolloutEntity>().OrderBy(u => u.ConfigVersion).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(OnlineConfigRolloutStatus.RolledBack, rows[0].Status);
        Assert.Equal(OnlineConfigRolloutStatus.Published, rows[1].Status);
    }

    /// <summary>
    /// ConfigKey 非数字（非来源实体 Id）：拒绝（来源校验前置拦截）。
    /// </summary>
    [Fact]
    public async Task PublishAsync_RejectsNonNumericConfigKey()
    {
        await SeedAsync();
        var service = CreateService();

        var input = NewPublish(50);
        input.ConfigKey = "not-a-number";
        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(input));

        Assert.Equal(20000002, exception.Code);
        Assert.Equal(0, _dispatch.PublishCalls);
    }

    /// <summary>
    /// 分群未同步 Online：拒绝发布（Online 无法解释未同步分群的命中）。
    /// </summary>
    [Fact]
    public async Task PublishAsync_RejectsUnsyncedSegment()
    {
        await SeedAsync();
        var service = CreateService();

        var input = NewPublish(50);
        input.SegmentId = 7002; // NotSynced
        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(input));

        Assert.Equal(20000002, exception.Code);
        Assert.Equal(0, _dispatch.PublishCalls);
    }

    /// <summary>
    /// 回滚 = 版本化新下发：新行 ConfigVersion 续列（v3）、TargetVersion 指向恢复目标（v1）、
    /// SegmentId/Percent 从目标版本拷贝（恢复目标语义）、v2 置 RolledBack。
    /// </summary>
    [Fact]
    public async Task RollbackAsync_CreatesVersionedRowPointingAtTarget()
    {
        await SeedAsync();
        var service = CreateService();
        await service.PublishAsync(NewPublish(30)); // v1：30%
        await service.PublishAsync(NewPublish(80)); // v2：80%

        var rollback = await _database.For("gameOnlineConfigRollout/rollback", service).RollbackAsync(NewRollback(targetVersion: 1));

        Assert.Equal(3, rollback.ConfigVersion);
        Assert.Equal(1, rollback.TargetVersion);
        Assert.Equal(30, rollback.Percent); // 恢复 v1 语义
        Assert.Equal(SegmentSynced, rollback.SegmentId);
        Assert.Equal(OnlineConfigRolloutStatus.Published, rollback.Status);
        Assert.Equal("cv-rollback", rollback.OnlineConfirmVersion);

        var rows = await _db.Queryable<GameOnlineConfigRolloutEntity>().OrderBy(u => u.ConfigVersion).ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows.Take(2), row => Assert.Equal(OnlineConfigRolloutStatus.RolledBack, row.Status)); // v1、v2 均被替代
        Assert.Equal(OnlineConfigRolloutStatus.Published, rows[2].Status); // v3 唯一生效
        Assert.Equal(1, _dispatch.RollbackCalls);
    }

    /// <summary>
    /// 回滚目标版本不存在：RecordNotFound，不产生新行。
    /// </summary>
    [Fact]
    public async Task RollbackAsync_RejectsUnknownTargetVersion()
    {
        await SeedAsync();
        var service = CreateService();
        await service.PublishAsync(NewPublish(30)); // 只有 v1

        var exception = await Assert.ThrowsAsync<BusinessException>(() => _database.For("gameOnlineConfigRollout/rollback", service).RollbackAsync(NewRollback(targetVersion: 42)));

        Assert.Equal(404, exception.HttpStatusCode);
        Assert.Equal(20000001, exception.Code);
        Assert.Equal(0, _dispatch.RollbackCalls);
    }

    /// <summary>
    /// 远端下发失败后保留待核对版本，重试不能二次下发。
    /// </summary>
    [Fact]
    public async Task PublishAsync_DispatchFailureRetainsClaimAndPreventsRedispatch()
    {
        await SeedAsync();
        var service = CreateService();
        _dispatch.FailNextPublish = true;

        await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(NewPublish(50)));

        var pending = Assert.Single(await _db.Queryable<GameOnlineConfigRolloutEntity>().ToListAsync());
        Assert.Equal(OnlineConfigRolloutStatus.Dispatching, pending.Status);
        Assert.Equal(1, pending.ConfigVersion);
        var claim = Assert.Single(await _db.Queryable<OperationsParentMutationEntity>().ToListAsync());
        Assert.Equal(_database.ApplicationId, claim.ApplicationId);
        Assert.False(claim.Completed);

        _dispatch.FailNextPublish = false;
        await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(NewPublish(50)));
        Assert.Equal(1, _dispatch.PublishCalls);
        Assert.Equal(pending.Id, Assert.Single(await _db.Queryable<GameOnlineConfigRolloutEntity>().ToListAsync()).Id);
    }

    private PublishConfigRolloutRequest NewPublish(int percent)
    {
        return new PublishConfigRolloutRequest
        {
            ServerId = Area1001,
            ConfigKind = OnlineConfigRolloutKind.RemoteConfig,
            ConfigKey = "9001",
            SegmentId = SegmentSynced,
            Percent = percent,
            Reason = "unit-test",
        };
    }

    private RollbackConfigRolloutRequest NewRollback(int targetVersion)
    {
        return new RollbackConfigRolloutRequest
        {
            ServerId = Area1001,
            ConfigKind = OnlineConfigRolloutKind.RemoteConfig,
            ConfigKey = "9001",
            TargetVersion = targetVersion,
            Reason = "unit-test-rollback",
        };
    }

    [Fact]
    public async Task PublishAsync_WithoutMembershipOrActionPermission_DoesNotWriteOrDispatch()
    {
        await SeedAsync();
        var service = CreateService();
        await _database.AssertDeniedAsync("gameOnlineConfigRollout/publish", () => service.PublishAsync(NewPublish(50)));
        Assert.Equal(0, await _db.Queryable<GameOnlineConfigRolloutEntity>().CountAsync());
        Assert.Equal(0, _dispatch.PublishCalls);
    }

    private GameOnlineConfigRolloutService CreateService()
    {
        _database.Enter("gameOnlineConfigRollout/publish");
        return new GameOnlineConfigRolloutService(
            Repository<GameOnlineConfigRolloutEntity>(),
            Repository<GameOnlinePlayerSegmentEntity>(),
            _dispatch,
            CreateUserContext());
    }

    private static CurrentUserContext CreateUserContext()
    {
        return new CurrentUserContext(new HttpContextAccessor());
    }

    private SqlSugarRepository<T> Repository<T>() where T : EntityBase, new()
    {
        return new SqlSugarRepository<T> { Context = _db, };
    }

    private Task SeedAsync()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _database.Insert(new GameAppRemoteConfigEntity { Id = 9001, ApplicationId = _database.ApplicationId, Content = "{}", Package = "default" });
        _database.Insert(new GameOnlinePlayerSegmentEntity
        {
            Id = SegmentSynced,
            ApplicationId = _database.ApplicationId,
            Name = "synced-segment",
            SyncStatus = OnlinePlayerSegmentSyncStatus.Synced,
            CreatedTime = now,
            IsDeleted = false,
        });
        _database.Insert(new GameOnlinePlayerSegmentEntity
        {
            Id = 7002,
            ApplicationId = _database.ApplicationId,
            Name = "unsynced-segment",
            SyncStatus = OnlinePlayerSegmentSyncStatus.NotSynced,
            CreatedTime = now,
            IsDeleted = false,
        });
        return Task.CompletedTask;
    }

    private sealed class FakeDispatchService : IOnlineLiveOpsDispatchService
    {
        public int PublishCalls { get; private set; }

        public int RollbackCalls { get; private set; }

        public bool FailNextPublish { get; set; }

        public Task<OnlineLiveOpsDispatchResponse> DispatchAsync(OnlineLiveOpsDispatchRequest input)
        {
            throw new NotSupportedException("统一下发入口行为由 OnlineLiveOpsDispatchServiceTests 覆盖");
        }

        public Task EnsureSourceExistsAsync(LiveOpsSourceKind source, long businessKey)
        {
            return Task.CompletedTask; // 来源校验行为由 OnlineLiveOpsDispatchServiceTests 覆盖
        }

        public Task<OnlinePlayerSegmentSyncResponse> SyncSegmentToOnlineAsync(GameOnlinePlayerSegmentEntity segment, long serverId, string reason)
        {
            throw new NotSupportedException("分群同步行为由 GameOnlinePlayerSegmentServiceTests 覆盖");
        }

        public Task<OnlineConfigRolloutDispatchResponse> PublishRolloutToOnlineAsync(GameOnlineConfigRolloutEntity rollout)
        {
            PublishCalls += 1;
            if (FailNextPublish)
            {
                throw BusinessError.Oh(OnlineErrorCode.StateOperationForbidden);
            }

            return Task.FromResult(new OnlineConfigRolloutDispatchResponse
            {
                OnlineAction = "publishConfigRollout",
                ConfirmVersion = "cv-publish",
                DispatchedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            });
        }

        public Task<OnlineConfigRolloutDispatchResponse> RollbackRolloutToOnlineAsync(GameOnlineConfigRolloutEntity rollout)
        {
            RollbackCalls += 1;
            return Task.FromResult(new OnlineConfigRolloutDispatchResponse
            {
                OnlineAction = "rollbackConfigRollout",
                ConfirmVersion = "cv-rollback",
                DispatchedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            });
        }
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
