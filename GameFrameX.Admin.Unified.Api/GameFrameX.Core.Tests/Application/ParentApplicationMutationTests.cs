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
    private sealed record PenaltyParents(GameAreaEntity Area, GameRoleEntity Role, GamePenaltyEntity Penalty);

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture(bool postgres) : base(postgres, "gfx_parent_mutation") { }
        protected override void ConfigureServices(IServiceCollection services) => services.AddHttpClient();
        public async Task PrepareAsync()
        {
            await InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GameRoleEntity), typeof(GamePenaltyEntity),
                typeof(GamePenaltyAppealEntity), typeof(GameRedeemCodeEntity), typeof(GameRedeemCodeUseRecordEntity), typeof(GameAppPlayerProfileEntity));
            foreach (var controller in new[] { "gameRole", "gamePenaltyAppeal", "gameRedeemCodeUseRecord" })
                { foreach (var action in new[] { "add", "update", "delete" })
                    { await Database.BindEndpointAsync("POST", $"api/{controller}/{action}".ToLowerInvariant(), AuthorizationPipelineDatabase.MailButton); } }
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
        public Writer(ISqlSugarClient db, string controller) : base(new SqlSugarRepository<T>(db)) => _route = "api/" + controller + "/update";
        public Task<T> UpdateAsync(ChangeRequest request, long app, long user)
            => InnerUpdateAsync(request, app, user, _route);
    }

    [SkippableTheory]
    [InlineData(false, "role")]
    [InlineData(true, "role")]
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
            if (kind == "role")
                { await CheckAsync(db, fixture, "gameRole", a.Role, b.Role,
                    new ChangeRequest { AreaId = a.Area.Id }, new ChangeRequest { AreaId = b.Area.Id }); }
            else { if (kind == "appeal")
            {
                var first = await InsertAsync(db, new GamePenaltyAppealEntity { PenaltyId = a.Penalty.Id, AppellantId = 77, Reason = "original" });
                var second = await InsertAsync(db, new GamePenaltyAppealEntity { PenaltyId = b.Penalty.Id, AppellantId = 77, Reason = "original" });
                await CheckAsync(db, fixture, "gamePenaltyAppeal", first, second,
                    new ChangeRequest { PenaltyId = a.Penalty.Id }, new ChangeRequest { PenaltyId = b.Penalty.Id });
            }
            else
            {
                var first = await InsertAsync(db, new GameRedeemCodeUseRecordEntity { AreaId = a.Area.Id, PlayerId = a.Role.Id, Code = "code" });
                var second = await InsertAsync(db, new GameRedeemCodeUseRecordEntity { AreaId = b.Area.Id, PlayerId = b.Role.Id, Code = "code" });
                await CheckAsync(db, fixture, "gameRedeemCodeUseRecord", first, second,
                    new ChangeRequest { AreaId = a.Area.Id, PlayerId = a.Role.Id }, new ChangeRequest { AreaId = b.Area.Id, PlayerId = b.Role.Id });
            } }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualInheritedRoleCreate_ValidatesExactParentBeforeInsert(bool postgres)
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
                    using (var response = await fixture.SendAsync(client, "api/gameRole/add", AuthorizationPipelineDatabase.OperatorA,
                        new { AreaId = pair.Id, UserId = 77, Name = "created-role", Description = "created", RoleId = "77" }, applicationId: pair.ApplicationId))
                    {
                        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                        var payload = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
                        var row = await RowAsync<GameRoleEntity>(db, payload.GetProperty("data").GetProperty("id").GetInt64());
                        Assert.Equal(pair.Id, row.AreaId);
                        Assert.Equal("created-role", row.Name);
                    }
                }
                var before = await db.Queryable<GameRoleEntity>().CountAsync();
                foreach (var areaId in new[] { b.Area.Id, long.MaxValue })
                {
                    using (var denied = await fixture.SendAsync(client, "api/gameRole/add", AuthorizationPipelineDatabase.Member,
                        new { AreaId = areaId, UserId = 77, Name = "rejected-role", Description = "rejected", RoleId = "77" }, applicationId: fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                    }
                }
                Assert.Equal(before, await db.Queryable<GameRoleEntity>().CountAsync());
            }
        }
        finally { await fixture.DisposeAsync(); }
    }

    [SkippableFact]
    public async Task Postgres_ParentOwnershipCannotChangeUntilOuterMutationTransactionEnds()
    {
        var fixture = new Fixture(true);
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var a = await ParentsAsync(db, fixture.ApplicationA);
            var original = JsonSerializer.Serialize(await RowAsync<GameRoleEntity>(db, a.Role.Id));
            await using (var other = new Npgsql.NpgsqlConnection(db.CurrentConnectionConfig.ConnectionString))
            {
                await other.OpenAsync();
                await using (var move = new Npgsql.NpgsqlCommand("UPDATE game_area_entity SET application_id=@app WHERE id=@id", other))
                {
                    move.Parameters.AddWithValue("app", fixture.ApplicationB);
                    move.Parameters.AddWithValue("id", a.Area.Id);
                    await db.Ado.BeginTranAsync();
                    Task<int>? pending = null;
                    try
                    {
                        await new Writer<GameRoleEntity>(db, "gameRole").UpdateAsync(new ChangeRequest
                            { Id = a.Role.Id, AreaId = a.Area.Id, RowVersion = a.Role.RowVersion }, fixture.ApplicationA, AuthorizationPipelineDatabase.Member);
                        pending = move.ExecuteNonQueryAsync();
                        await using (var observer = new Npgsql.NpgsqlConnection(db.CurrentConnectionConfig.ConnectionString))
                        {
                            await observer.OpenAsync();
                            var deadline = DateTime.UtcNow.AddSeconds(10);
                            var waiting = false;
                            while (DateTime.UtcNow < deadline && !pending.IsCompleted)
                            {
                                await using (var activity = new Npgsql.NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid=@pid AND wait_event_type='Lock')", observer))
                                {
                                    activity.Parameters.AddWithValue("pid", other.ProcessID);
                                    waiting = (bool)(await activity.ExecuteScalarAsync())!;
                                    if (waiting) { break; }
                                    await Task.Delay(20);
                                }
                            }
                            Assert.True(waiting, "The parent application change must wait on the mutation's database row lock.");
                        }
                    }
                    finally
                    {
                        await db.Ado.RollbackTranAsync();
                        if (pending != null) { Assert.Equal(1, await pending); }
                    }
                    Assert.Equal(original, JsonSerializer.Serialize(await RowAsync<GameRoleEntity>(db, a.Role.Id)));
                    Assert.Equal(fixture.ApplicationB, (await RowAsync<GameAreaEntity>(db, a.Area.Id)).ApplicationId);
                }
            }
        }
        finally { await fixture.DisposeAsync(); }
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
        requestA.AreaId = (a as GameRoleEntity)?.AreaId ?? (a as GameRedeemCodeUseRecordEntity)?.AreaId ?? 0;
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
        finally { await db.Ado.RollbackTranAsync(); }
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

    private static string? Text(object value) => value is GameRoleEntity role ? role.Name : value is GamePenaltyAppealEntity appeal ? appeal.Reason : ((GameRedeemCodeUseRecordEntity)value).Code;
    private static Task<T> RowAsync<T>(ISqlSugarClient db, long id) where T : class, new() => db.Queryable<T>().ClearFilter().InSingleAsync(id);

    private static async Task<PenaltyParents> ParentsAsync(ISqlSugarClient db, long app)
    {
        var area = await InsertAsync(db, new GameAreaEntity { ApplicationId = app });
        var role = await InsertAsync(db, new GameRoleEntity { AreaId = area.Id, UserId = 77, Name = "original" });
        var penalty = await InsertAsync(db, new GamePenaltyEntity { ApplicationId = app, Status = PenaltyStatusEnum.Active });
        await InsertAsync(db, new GameRedeemCodeEntity { ApplicationId = app, AreaId = area.Id, Code = "code" });
        await InsertAsync(db, new GameRedeemCodeEntity { ApplicationId = app, AreaId = area.Id, Code = "changed" });
        await InsertAsync(db, new GameAppPlayerProfileEntity { ApplicationId = app, UserId = 77 });
        return new PenaltyParents(area, role, penalty);
    }

    private static async Task<T> InsertAsync<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.PropertyType == typeof(string) && p.CanWrite))
            { if (property.GetValue(entity) == null) { property.SetValue(entity, string.Empty); } }
        await db.Insertable(entity).ExecuteCommandAsync();
        return entity;
    }
}
