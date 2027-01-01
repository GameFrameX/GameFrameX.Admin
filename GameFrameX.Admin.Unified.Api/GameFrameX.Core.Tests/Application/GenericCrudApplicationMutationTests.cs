using System.Net;
using System.Text.Json;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Base;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实继承通用 CRUD 的应用写入回归：生产 MVC/授权管线与隔离 PostgreSQL 库。</summary>
[Collection("MenuSeedCatalog")]
public sealed class GenericCrudApplicationMutationTests : IClassFixture<GenericCrudApplicationMutationTests.Fixture>
{
    private const string Prefix = "api/gameMailTemplateCategory/";
    private readonly Fixture _fixture;

    public GenericCrudApplicationMutationTests(Fixture fixture)
    {
        _fixture = fixture;
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture, IAsyncLifetime
    {
        public Fixture()
        {
        }

        public new async Task InitializeAsync()
        {
            await base.InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables<GameMailTemplateCategoryEntity>();
            foreach (var action in new[] { "add", "update", "delete" })
            {
                await Database.BindEndpointAsync("POST", (Prefix + action).ToLowerInvariant(), AuthorizationPipelineDatabase.MailButton);
            }

            await ReloadEndpointCatalogAsync();
            var directory = Environment.GetEnvironmentVariable("GFX_C411_EVIDENCE_DIR");
            if (string.IsNullOrEmpty(directory))
            {
                return;
            }

            Directory.CreateDirectory(directory);
            var rows = new List<string> { "method\troute\tentity\tdeclaring_type\tclassification" };
            foreach (var endpoint in App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
            {
                var descriptor = endpoint.Metadata.GetMetadata<ControllerActionDescriptor>();
                var declaring = descriptor?.MethodInfo.DeclaringType;
                if (declaring == null || !declaring.IsGenericType)
                {
                    continue;
                }

                var definition = declaring.GetGenericTypeDefinition();
                if (definition != typeof(GenericUpdateDeleteService<,,,>) && definition != typeof(GenericCrudService<,,,,>))
                {
                    continue;
                }

                var verbs = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods;
                if (verbs == null || !verbs.Contains("POST"))
                {
                    continue;
                }

                var action = endpoint.RoutePattern.RawText?.Split('/').Last();
                if (action is not ("add" or "update" or "delete"))
                {
                    continue;
                }

                var entity = declaring.GenericTypeArguments[0];
                var direct = ApplicationOwnedEntities.DirectEntityTypes.Contains(entity) && !ApplicationOwnedEntities.AuditEntityTypes.Contains(entity);
                rows.Add($"POST\t{endpoint.RoutePattern.RawText}\t{entity.FullName}\t{definition.Name}\t{(direct ? "direct-application" : "entity-specific-policy")}");
            }

            await File.WriteAllLinesAsync(Path.Combine(directory, "C411-crud-routes.tsv"), rows.Take(1).Concat(rows.Skip(1).Order(StringComparer.Ordinal)));
        }
    }

    [SkippableFact]
    public async Task ActualInheritedRoutes_AuthorizedApplication_CreateUpdateDelete_KeepResponseAndAudit()
    {
        using (var client = _fixture.CreateClient())
        {
            var sibling = await Seed(_fixture.ApplicationA);
            var name = "category-" + Guid.NewGuid().ToString("N");
            using (var created = await _fixture.SendAsync(client, Prefix + "add", AuthorizationPipelineDatabase.Member,
                       new { Name = name, Description = "original", Icon = "mail", IsEnabled = true, ApplicationId = _fixture.ApplicationB }, applicationId: _fixture.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.OK, created.StatusCode);
                var response = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());
                Assert.Equal(0, response.GetProperty("code").GetInt32());
                var id = response.GetProperty("data").GetProperty(nameof(GameMailTemplateCategoryResponse.Id)).GetInt64();
                var initial = await Row(id);
                Assert.Equal(_fixture.ApplicationA, initial.ApplicationId);
                Assert.True(initial.CreatedTime > 0);
                using (var updated = await _fixture.SendAsync(client, Prefix + "update", AuthorizationPipelineDatabase.Member,
                           new { Id = id, Name = name + "-updated", Description = "changed", Icon = "updated", IsEnabled = true, ApplicationId = _fixture.ApplicationB }, applicationId: _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
                    var persisted = await Row(id);
                    Assert.Equal(name + "-updated", persisted.Name);
                    Assert.Equal(_fixture.ApplicationA, persisted.ApplicationId);
                    Assert.Equal(initial.CreatedId, persisted.CreatedId);
                    Assert.Equal(AuthorizationPipelineDatabase.Member, persisted.UpdatedId);
                    using (var deleted = await _fixture.SendAsync(client, Prefix + "delete", AuthorizationPipelineDatabase.Member,
                               new { Id = id }, applicationId: _fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
                        Assert.True((await Row(id)).IsDeleted);
                        var unchangedSibling = await Row(sibling.Id);
                        Assert.Equal(sibling.Name, unchangedSibling.Name);
                        Assert.Equal(sibling.RowVersion, unchangedSibling.RowVersion);
                        Assert.False(unchangedSibling.IsDeleted);
                    }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task ReadOnlyOrNonMember_RejectsEveryAction_WithoutDataOrDiffEvents(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var entity = await Seed(_fixture.ApplicationB);
            var count = await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().CountAsync();
            var events = 0;
            _fixture.Database.Db.Aop.OnDiffLogEvent = _ => Interlocked.Increment(ref events);
            try
            {
                using (var readOnly = await _fixture.SendAsync(client, Prefix + action, AuthorizationPipelineDatabase.Member,
                           new { Id = entity.Id, Name = "forbidden", Description = "forbidden", Icon = "mail" }, applicationId: _fixture.ApplicationB))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, readOnly.StatusCode);
                    using (var outsider = await _fixture.SendAsync(client, Prefix + action, AuthorizationPipelineDatabase.Outsider,
                               new { Id = entity.Id, Name = "forbidden", Description = "forbidden", Icon = "mail" }, applicationId: _fixture.ApplicationB))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
                        using (var missing = await _fixture.SendAsync(client, Prefix + action, AuthorizationPipelineDatabase.Member,
                                   new { Id = entity.Id, Name = "forbidden", Description = "forbidden", Icon = "mail" }, applicationId: long.MaxValue))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                            Assert.Equal(count, await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().CountAsync());
                            var unchanged = await Row(entity.Id);
                            Assert.Equal(entity.Name, unchanged.Name);
                            Assert.False(unchanged.IsDeleted);
                            Assert.Equal(entity.RowVersion, unchanged.RowVersion);
                            Assert.Equal(0, events);
                        }
                    }
                }
            }
            finally
            {
                _fixture.Database.Db.Aop.OnDiffLogEvent = null;
            }
        }
    }

    [SkippableTheory]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task AuthorizedA_CannotMutateActualBRow_AndHasNoDiffEvent(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var entity = await Seed(_fixture.ApplicationB);
            var events = 0;
            _fixture.Database.Db.Aop.OnDiffLogEvent = _ => Interlocked.Increment(ref events);
            try
            {
                using (var response = await _fixture.SendAsync(client, Prefix + action, AuthorizationPipelineDatabase.Member,
                           new { Id = entity.Id, Name = "cross-application", Description = "cross", Icon = "mail" }, applicationId: _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                    var unchanged = await Row(entity.Id);
                    Assert.Equal(entity.Name, unchanged.Name);
                    Assert.Equal(_fixture.ApplicationB, unchanged.ApplicationId);
                    Assert.False(unchanged.IsDeleted);
                    Assert.Equal(0, events);
                }
            }
            finally
            {
                _fixture.Database.Db.Aop.OnDiffLogEvent = null;
            }
        }
    }

    [SkippableFact]
    public async Task DirectServiceCall_WithoutHttpOrExplicitContext_CannotInsert()
    {
        _fixture.EnsureAvailable();
        new HttpContextAccessor().HttpContext = null;
        var service = new GameMailTemplateCategoryService(new SqlSugarRepository<GameMailTemplateCategoryEntity>(_fixture.Database.Db));
        var name = "no-context-" + Guid.NewGuid().ToString("N");
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(new AddGameMailTemplateCategoryEntityRequest
            { Name = name, Description = "none", Icon = "none" }));
        Assert.False(await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().AnyAsync(row => row.Name == name));
    }

    /// <summary>
    /// 并发迁移归属在独立事务中先行写入且尚未提交：真实请求按已提交状态读取到原应用，其条件写入在本行等待该事务结束；
    /// 迁移提交后写入条件（原应用）命中 0 行，已迁移的行不被改写或删除。项目不使用数据库锁，等待来自同一行的写入冲突。
    /// </summary>
    [SkippableTheory]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task ApplicationChangesAfterRead_PersistenceConditionCannotTouchMovedRow(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var entity = await Seed(_fixture.ApplicationA);
            await using (var connection = new Npgsql.NpgsqlConnection(_fixture.Database.Db.CurrentConnectionConfig.ConnectionString))
            {
                await connection.OpenAsync();
                await using (var transaction = await connection.BeginTransactionAsync())
                {
                    await using (var move = new Npgsql.NpgsqlCommand("UPDATE game_mail_template_category_entity SET application_id=@application WHERE id=@id", connection, transaction))
                    {
                        move.Parameters.AddWithValue("application", _fixture.ApplicationB);
                        move.Parameters.AddWithValue("id", entity.Id);
                        await move.ExecuteNonQueryAsync();
                    }

                    var pending = _fixture.SendAsync(client, Prefix + action, AuthorizationPipelineDatabase.Member,
                        new { Id = entity.Id, Name = "raced", Description = "raced", Icon = "mail" }, applicationId: _fixture.ApplicationA);
                    var committed = false;
                    try
                    {
                        var deadline = DateTime.UtcNow.AddSeconds(10);
                        var waiting = false;
                        while (DateTime.UtcNow < deadline && !pending.IsCompleted)
                        {
                            await using (var refresh = new Npgsql.NpgsqlCommand("SELECT pg_stat_clear_snapshot()", connection, transaction))
                            {
                                await refresh.ExecuteNonQueryAsync();
                            }

                            await using (var activity = new Npgsql.NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock' AND query ILIKE '%UPDATE%' AND query ILIKE '%game_mail_template_category_entity%')", connection, transaction))
                            {
                                waiting = (bool)(await activity.ExecuteScalarAsync())!;
                                if (waiting)
                                {
                                    break;
                                }

                                await Task.Delay(20);
                            }
                        }

                        Assert.True(waiting, "The real request must reach its SQL write while the concurrent application change holds the row.");
                        await transaction.CommitAsync();
                        committed = true;
                        using (var response = await pending)
                        {
                            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
                            var persisted = await Row(entity.Id);
                            Assert.Equal(_fixture.ApplicationB, persisted.ApplicationId);
                            Assert.Equal(entity.Name, persisted.Name);
                            Assert.False(persisted.IsDeleted);
                            Assert.Equal(entity.RowVersion, persisted.RowVersion);
                        }
                    }
                    finally
                    {
                        if (!committed)
                        {
                            await transaction.RollbackAsync();
                        }

                        using (var completed = await pending)
                        {
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task BackgroundWrite_ExplicitOriginalContextIsReauthorized_AndReadOnlyApplicationRejected()
    {
        _fixture.EnsureAvailable();
        new HttpContextAccessor().HttpContext = null;
        var service = new BackgroundCrudService(new SqlSugarRepository<GameMailTemplateCategoryEntity>(_fixture.Database.Db));
        var name = "background-" + Guid.NewGuid().ToString("N");
        var request = new AddGameMailTemplateCategoryEntityRequest { Name = name, Description = "task", Icon = "mail" };
        var created = await service.InsertAsync(request, _fixture.ApplicationA, AuthorizationPipelineDatabase.Member);
        Assert.Equal(_fixture.ApplicationA, (await Row(created.Id)).ApplicationId);
        await Assert.ThrowsAsync<BusinessException>(() => service.InsertAsync(request, _fixture.ApplicationB, AuthorizationPipelineDatabase.Member));
        Assert.Equal(1, await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().CountAsync(row => row.Name == name));
    }

    [SkippableFact]
    public async Task GuardedService_ProductionAuditAndDiffObserver_RejectsCrossRowBeforeEvents()
    {
        _fixture.EnsureAvailable();
        var db = _fixture.Database.Db;
        var accessor = new HttpContextAccessor();
        var events = 0;
        var other = await Seed(_fixture.ApplicationB);
        var service = new GameMailTemplateCategoryService(new SqlSugarRepository<GameMailTemplateCategoryEntity>(db));
        var endpoints = _fixture.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType() == typeof(GameMailTemplateCategoryController)).ToList();

        void SetAction(string action)
        {
            var context = new DefaultHttpContext();
            context.User = new global::System.Security.Claims.ClaimsPrincipal(new global::System.Security.Claims.ClaimsIdentity(new[]
            {
                new global::System.Security.Claims.Claim(Const.ClaimConst.UserId, AuthorizationPipelineDatabase.Member.ToString())
            }, "authenticated-service-test"));
            context.Request.Method = "POST";
            context.Request.Path = "/" + Prefix + action;
            context.Request.Headers[Service.Application.ApplicationAuthorizationService.ApplicationIdHeaderName] = _fixture.ApplicationA.ToString();
            context.SetEndpoint(endpoints.Single(endpoint => string.Equals(endpoint.RoutePattern.RawText?.TrimStart('/'), Prefix + action, StringComparison.OrdinalIgnoreCase)));
            accessor.HttpContext = context;
        }

        try
        {
            SetAction("add");
            SqlSugarSetup.SetDbAop(((SqlSugarScope)db).GetConnectionScope("main"), false, accessor);
            db.Aop.OnDiffLogEvent = _ => Interlocked.Increment(ref events);
            var created = await service.AddAsync(new AddGameMailTemplateCategoryEntityRequest { Name = "observer-" + Guid.NewGuid().ToString("N"), Description = "audit", Icon = "mail" });
            Assert.Equal(AuthorizationPipelineDatabase.Member, (await Row(created.Id)).CreatedId);
            Assert.True(events > 0, "The diff observer must see the successful control write.");
            var before = events;
            SetAction("update");
            await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(new UpdateGameMailTemplateCategoryEntityRequest { Id = other.Id, Name = "cross", Description = "cross", Icon = "mail" }));
            SetAction("delete");
            await Assert.ThrowsAsync<BusinessException>(() => service.DeleteAsync(new BaseDeleteRequest { Id = other.Id }));
            SetAction("update");
            await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(new AddGameMailTemplateCategoryEntityRequest { Name = "wrong-action", Description = "refused", Icon = "mail" }));
            SetAction("add");
            accessor.HttpContext!.Request.Method = "GET";
            await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(new AddGameMailTemplateCategoryEntityRequest { Name = "wrong-method", Description = "refused", Icon = "mail" }));
            Assert.Equal(before, events);
            Assert.Equal(other.Name, (await Row(other.Id)).Name);
            Assert.False((await Row(other.Id)).IsDeleted);
        }
        finally
        {
            db.Aop.OnDiffLogEvent = null;
            accessor.HttpContext = null;
        }
    }

    private sealed class BackgroundCrudService : BaseService<GameMailTemplateCategoryEntity>
    {
        public BackgroundCrudService(SqlSugarRepository<GameMailTemplateCategoryEntity> repository) : base(repository)
        {
        }

        public Task<GameMailTemplateCategoryEntity> InsertAsync(BaseAddRequest input, long applicationId, long userId)
        {
            return InnerAddAsync(input, applicationId, userId, Prefix + "add");
        }
    }

    private Task<GameMailTemplateCategoryEntity> Row(long id)
    {
        return _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().ClearFilter().InSingleAsync(id);
    }

    private async Task<GameMailTemplateCategoryEntity> Seed(long applicationId)
    {
        var entity = new GameMailTemplateCategoryEntity { Name = "seed-" + Guid.NewGuid().ToString("N"), Description = "seed", Icon = "mail", ApplicationId = applicationId, IsDeleted = false, RowVersion = 0 };
        await _fixture.Database.Db.Insertable(entity).ExecuteCommandAsync();
        return entity;
    }
}