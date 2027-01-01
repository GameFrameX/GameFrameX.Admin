using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.Json;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Base;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>父链写入的数据库回归，复用真实应用、成员、动作授权与生产服务路由；数据库均由夹具隔离创建。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ParentApplicationMutationTests
{
    private sealed record PenaltyParents(GameAreaEntity Area, GamePlayerEntity Player, GamePenaltyEntity Penalty);

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture(bool postgres) : base(postgres, "gfx_parent_mutation")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddHttpClient();
        }

        public async Task PrepareAsync()
        {
            await InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GamePenaltyEntity),
                typeof(GamePenaltyAppealEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameAppPlayerProfileEntity));
            foreach (var controller in new[] { "gamePlayer", "gamePenaltyAppeal", "gameRedeemCodeUseRecord" })
            foreach (var action in new[] { "add", "update", "delete" })
            {
                await Database.BindEndpointAsync("POST", $"api/{controller}/{action}".ToLowerInvariant(), AuthorizationPipelineDatabase.MailButton);
            }

            await ReloadEndpointCatalogAsync();
        }
    }

    public sealed class ChangeRequest : BaseUpdateRequest
    {
        public long AreaId { get; set; }
        public long PenaltyId { get; set; }
        public long PlayerId { get; set; }
        public string Code { get; set; } = "changed";
        public string Reason { get; set; } = "changed";
        public string Name { get; set; } = "changed";
    }

    private sealed class Writer<T> : BaseService<T> where T : EntityBasic, new()
    {
        private readonly string _route;

        public Writer(ISqlSugarClient db, string controller) : base(new SqlSugarRepository<T>(db))
        {
            _route = "api/" + controller + "/update";
        }

        public Task<T> UpdateAsync(ChangeRequest request, long app, long user)
        {
            return InnerUpdateAsync(request, app, user, _route);
        }
    }

    [SkippableTheory]
    [InlineData(false, "player")]
    [InlineData(true, "player")]
    [InlineData(false, "appeal")]
    [InlineData(true, "appeal")]
    [InlineData(false, "redemption")]
    [InlineData(true, "redemption")]
    public async Task ParentWrites_ValidateOldAndNewParents_KeepRowsAndRollbackMixedBatch(bool postgres, string kind)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var a = await ParentsAsync(db, fixture.ApplicationA);
            var b = await ParentsAsync(db, fixture.ApplicationB);
            if (kind == "player")
            {
                await CheckAsync(db, fixture, "gamePlayer", a.Player, b.Player,
                    new ChangeRequest { AreaId = a.Area.Id }, new ChangeRequest { AreaId = b.Area.Id });
            }
            else
            {
                if (kind == "appeal")
                {
                    var first = await InsertAsync(db, new GamePenaltyAppealEntity { PenaltyId = a.Penalty.Id, AppellantId = 77, Reason = "original" });
                    var second = await InsertAsync(db, new GamePenaltyAppealEntity { PenaltyId = b.Penalty.Id, AppellantId = 77, Reason = "original" });
                    await CheckAsync(db, fixture, "gamePenaltyAppeal", first, second,
                        new ChangeRequest { PenaltyId = a.Penalty.Id }, new ChangeRequest { PenaltyId = b.Penalty.Id });
                }
                else
                {
                    var first = await InsertAsync(db, new GameRedeemCodeUseRecordEntity { AreaId = a.Area.Id, PlayerId = a.Player.Id, Code = "code" });
                    var second = await InsertAsync(db, new GameRedeemCodeUseRecordEntity { AreaId = b.Area.Id, PlayerId = b.Player.Id, Code = "code" });
                    await CheckAsync(db, fixture, "gameRedeemCodeUseRecord", first, second,
                        new ChangeRequest { AreaId = a.Area.Id, PlayerId = a.Player.Id }, new ChangeRequest { AreaId = b.Area.Id, PlayerId = b.Player.Id });
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualInheritedPlayerCreate_ValidatesExactParentBeforeInsert(bool postgres)
    {
        var fixture = new Fixture(postgres);
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var a = await ParentsAsync(db, fixture.ApplicationA);
            var b = await ParentsAsync(db, fixture.ApplicationB);
            using (var client = fixture.CreateClient())
            {
                foreach (var pair in new[] { new { ApplicationId = fixture.ApplicationA, a.Area.Id }, new { ApplicationId = fixture.ApplicationB, b.Area.Id } })
                {
                    using (var response = await fixture.SendAsync(client, "api/gamePlayer/add", AuthorizationPipelineDatabase.OperatorA,
                               new { AreaId = pair.Id, UserId = 77, Name = "created-player", Description = "created", PlayerId = "77" }, applicationId: pair.ApplicationId))
                    {
                        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                        var payload = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
                        var row = await RowAsync<GamePlayerEntity>(db, payload.GetProperty("data").GetProperty("id").GetInt64());
                        Assert.Equal(pair.Id, row.AreaId);
                        Assert.Equal("created-player", row.Name);
                    }
                }

                var before = await db.Queryable<GamePlayerEntity>().CountAsync();
                foreach (var areaId in new[] { b.Area.Id, long.MaxValue })
                {
                    using (var denied = await fixture.SendAsync(client, "api/gamePlayer/add", AuthorizationPipelineDatabase.Member,
                               new { AreaId = areaId, UserId = 77, Name = "rejected-player", Description = "rejected", PlayerId = "77" }, applicationId: fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                    }
                }

                Assert.Equal(before, await db.Queryable<GamePlayerEntity>().CountAsync());
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    /// <summary>
    /// 父区服在变更读取其快照之后被迁移到其他应用并提交：变更在提交前的父行版本确认处冲突并回滚，子行保持不变。
    /// 项目不使用数据库锁，父子互斥来自父行版本条件写入。
    /// </summary>
    [SkippableFact]
    public async Task Postgres_ParentOwnershipChangeAfterRead_MakesMutationConflictAtCommit()
    {
        var fixture = new Fixture(true);
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var a = await ParentsAsync(db, fixture.ApplicationA);
            var original = JsonSerializer.Serialize(await RowAsync<GamePlayerEntity>(db, a.Player.Id));
            await using (var other = new Npgsql.NpgsqlConnection(db.CurrentConnectionConfig.ConnectionString))
            {
                await other.OpenAsync();
                using (ParentSnapshots.BeginScope())
                {
                    await db.Ado.BeginTranAsync();
                    try
                    {
                        await new Writer<GamePlayerEntity>(db, "gamePlayer").UpdateAsync(new ChangeRequest
                            { Id = a.Player.Id, AreaId = a.Area.Id, RowVersion = a.Player.RowVersion }, fixture.ApplicationA, AuthorizationPipelineDatabase.Member);
                        await using (var move = new Npgsql.NpgsqlCommand("UPDATE game_area_entity SET application_id=@app, row_version = row_version + 1 WHERE id=@id", other))
                        {
                            move.Parameters.AddWithValue("app", fixture.ApplicationB);
                            move.Parameters.AddWithValue("id", a.Area.Id);
                            Assert.Equal(1, await move.ExecuteNonQueryAsync());
                        }

                        await Assert.ThrowsAsync<VersionExceptions>(() => ParentSnapshots.ConfirmPendingAsync(db));
                    }
                    finally
                    {
                        await db.Ado.RollbackTranAsync();
                    }
                }
            }

            Assert.Equal(original, JsonSerializer.Serialize(await RowAsync<GamePlayerEntity>(db, a.Player.Id)));
            Assert.Equal(fixture.ApplicationB, (await RowAsync<GameAreaEntity>(db, a.Area.Id)).ApplicationId);
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task CheckAsync<T>(ISqlSugarClient db, Fixture fixture, string controller, T a, T b,
        ChangeRequest requestA, ChangeRequest requestB) where T : EntityBasic, new()
    {
        var events = 0;
        db.Aop.OnDiffLogEvent = _ => Interlocked.Increment(ref events);
        var writer = new Writer<T>(db, controller);
        requestA.Id = a.Id;
        requestA.RowVersion = a.RowVersion;
        var updatedA = await writer.UpdateAsync(requestA, fixture.ApplicationA, AuthorizationPipelineDatabase.Member);
        Assert.Equal("changed", Text(await RowAsync<T>(db, a.Id)));
        requestB.Id = b.Id;
        requestB.RowVersion = b.RowVersion;
        var updatedB = await writer.UpdateAsync(requestB, fixture.ApplicationB, AuthorizationPipelineDatabase.OperatorA);
        Assert.Equal("changed", Text(await RowAsync<T>(db, b.Id)));
        var beforeA = JsonSerializer.Serialize(await RowAsync<T>(db, a.Id));
        var beforeB = JsonSerializer.Serialize(await RowAsync<T>(db, b.Id));
        Assert.True(events > 0, "Successful mutations must exercise the diff observer before rejection assertions.");
        var successfulEvents = events;

        requestA.RowVersion = updatedB.RowVersion;
        requestA.Id = b.Id;
        await AssertNotFoundAsync(() => writer.UpdateAsync(requestA, fixture.ApplicationA, AuthorizationPipelineDatabase.Member));
        requestB.Id = a.Id;
        requestB.RowVersion = updatedA.RowVersion;
        await AssertNotFoundAsync(() => writer.UpdateAsync(requestB, fixture.ApplicationA, AuthorizationPipelineDatabase.Member));
        requestA.Id = a.Id;
        requestA.AreaId = long.MaxValue;
        requestA.PenaltyId = long.MaxValue;
        await AssertNotFoundAsync(() => writer.UpdateAsync(requestA, fixture.ApplicationA, AuthorizationPipelineDatabase.Member));
        Assert.Equal(beforeA, JsonSerializer.Serialize(await RowAsync<T>(db, a.Id)));
        Assert.Equal(beforeB, JsonSerializer.Serialize(await RowAsync<T>(db, b.Id)));
        Assert.Equal(successfulEvents, events);

        // 外层混批调用必须整体回滚，内部写内核不能提前提交成功项。
        requestA.AreaId = (a as GamePlayerEntity)?.AreaId ?? (a as GameRedeemCodeUseRecordEntity)?.AreaId ?? 0;
        requestA.PenaltyId = (a as GamePenaltyAppealEntity)?.PenaltyId ?? 0;
        requestA.RowVersion = updatedA.RowVersion;
        requestA.Reason = requestA.Name = "batch-change";
        await db.Ado.BeginTranAsync();
        try
        {
            await writer.UpdateAsync(requestA, fixture.ApplicationA, AuthorizationPipelineDatabase.Member);
            requestB.Id = b.Id;
            await AssertNotFoundAsync(() => writer.UpdateAsync(requestB, fixture.ApplicationA, AuthorizationPipelineDatabase.Member));
        }
        finally
        {
            await db.Ado.RollbackTranAsync();
        }

        Assert.Equal(beforeA, JsonSerializer.Serialize(await RowAsync<T>(db, a.Id)));
        Assert.Equal(beforeB, JsonSerializer.Serialize(await RowAsync<T>(db, b.Id)));

        // 实际 MVC 服务动作：B 只读、零成员、A 定位 B 原行均拒绝，随后 A/B 正常删除。
        using (var client = fixture.CreateClient())
        {
            using (var reader = await fixture.SendAsync(client, "api/" + controller + "/delete", AuthorizationPipelineDatabase.Member, new { Id = b.Id }, applicationId: fixture.ApplicationB))
            {
                Assert.Equal(HttpStatusCode.Forbidden, reader.StatusCode);
                using (var outsider = await fixture.SendAsync(client, "api/" + controller + "/delete", AuthorizationPipelineDatabase.Outsider, new { Id = a.Id }, applicationId: fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
                    using (var cross = await fixture.SendAsync(client, "api/" + controller + "/delete", AuthorizationPipelineDatabase.Member, new { Id = b.Id }, applicationId: fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
                        Assert.Equal(beforeA, JsonSerializer.Serialize(await RowAsync<T>(db, a.Id)));
                        Assert.Equal(beforeB, JsonSerializer.Serialize(await RowAsync<T>(db, b.Id)));
                        using (var deletedA = await fixture.SendAsync(client, "api/" + controller + "/delete", AuthorizationPipelineDatabase.Member, new { Id = a.Id }, applicationId: fixture.ApplicationA))
                        {
                            Assert.Equal(HttpStatusCode.OK, deletedA.StatusCode);
                            using (var deletedB = await fixture.SendAsync(client, "api/" + controller + "/delete", AuthorizationPipelineDatabase.OperatorA, new { Id = b.Id }, applicationId: fixture.ApplicationB))
                            {
                                Assert.Equal(HttpStatusCode.OK, deletedB.StatusCode);
                                Assert.True((await RowAsync<T>(db, a.Id)).IsDeleted);
                                Assert.True((await RowAsync<T>(db, b.Id)).IsDeleted);
                            }
                        }
                    }
                }
            }
        }
    }

    private static async Task AssertNotFoundAsync(Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<BusinessException>(action);
        Assert.Equal(404, error.HttpStatusCode);
        Assert.Equal(20000001, error.Code);
    }

    private static string? Text(object value)
    {
        return value is GamePlayerEntity player ? player.Name : value is GamePenaltyAppealEntity appeal ? appeal.Reason : ((GameRedeemCodeUseRecordEntity)value).Code;
    }

    private static Task<T> RowAsync<T>(ISqlSugarClient db, long id) where T : class, new()
    {
        return db.Queryable<T>().ClearFilter().InSingleAsync(id);
    }

    private static async Task<PenaltyParents> ParentsAsync(ISqlSugarClient db, long app)
    {
        var area = await InsertAsync(db, new GameAreaEntity { ApplicationId = app });
        var player = await InsertAsync(db, new GamePlayerEntity { AreaId = area.Id, UserId = 77, Name = "original" });
        var penalty = await InsertAsync(db, new GamePenaltyEntity { ApplicationId = app, Status = PenaltyStatusEnum.Active });
        await InsertAsync(db, new GameRedeemCodeEntity { ApplicationId = app, AreaId = area.Id, Code = "code" });
        await InsertAsync(db, new GameRedeemCodeEntity { ApplicationId = app, AreaId = area.Id, Code = "changed" });
        await InsertAsync(db, new GameAppPlayerProfileEntity { ApplicationId = app, UserId = 77 });
        return new PenaltyParents(area, player, penalty);
    }

    private static async Task<T> InsertAsync<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.PropertyType == typeof(string) && p.CanWrite))
        {
            if (property.GetValue(entity) == null)
            {
                property.SetValue(entity, string.Empty);
            }
        }

        await db.Insertable(entity).ExecuteCommandAsync();
        return entity;
    }
}