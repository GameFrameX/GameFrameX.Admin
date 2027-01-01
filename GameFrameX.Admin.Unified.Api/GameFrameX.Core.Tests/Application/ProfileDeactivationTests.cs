using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>档案停用保留唯一行和处罚证据，普通运营动作与读取不恢复已停用关联。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ProfileDeactivationTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public ProfileDeactivationTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    [SkippableFact]
    public async Task PostgreSql_RealHttp_DeactivationPreservesBannedProfileAndOtherApplication()
    {
        var host = new OperationsMutationIsolationTests.Host();
        await host.InitializeAsync();
        try
        {
            host.EnsureAvailable();
            var globalBefore = JsonSerializer.Serialize(await host.Db.Queryable<GameUserEntity>().InSingleAsync(host.Player));
            var otherBefore = JsonSerializer.Serialize(await host.Profile(host.B));
            var original = await host.Profile(host.A);
            var onlyB = new GameUserEntity { Id = host.Player + 123456, Name = "profile-only-b", UserName = "profile-only-b", Status = GameUserStatus.Active };
            await host.Insert(onlyB);
            await host.Insert(new GameAppPlayerProfileEntity { ApplicationId = host.B, UserId = onlyB.Id });
            var onlyBBefore = JsonSerializer.Serialize(await RawProfile(host.Db, host.B, onlyB.Id));
            using (var wrongApplication = await host.Post("api/gameUser/delete", ApplicationTestHost.Member, host.A, new { id = onlyB.Id }))
            {
                Assert.Equal(HttpStatusCode.NotFound, wrongApplication.StatusCode);
                Assert.Equal(onlyBBefore, JsonSerializer.Serialize(await RawProfile(host.Db, host.B, onlyB.Id)));
                var missingId = host.Player + 987654;
                using (var absent = await host.Post("api/gameUser/delete", ApplicationTestHost.Member, host.A, new { id = missingId }))
                {
                    Assert.Equal(await Error(absent), await Error(wrongApplication));
                    using (var foreign = await host.Post("api/gameUser/delete", ApplicationTestHost.OperatorA, host.A, new { id = host.Player }))
                    {
                        using (var readOnly = await host.Post("api/gameUser/delete", ApplicationTestHost.Member, host.B, new { id = host.Player }))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
                            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
                            Assert.Equal(HttpStatusCode.Forbidden, readOnly.StatusCode);
                            Assert.Equal(await Error(absent), await Error(foreign));
                            using (var ban = await host.Post("api/gameUser/ban", ApplicationTestHost.Member, host.A, new { id = host.Player }))
                            {
                                Assert.Equal(HttpStatusCode.OK, ban.StatusCode);
                                using (var delete = await host.Post("api/gameUser/delete", ApplicationTestHost.Member, host.A, new { id = host.Player }))
                                {
                                    Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
                                    var stopped = await RawProfile(host.Db, host.A, host.Player);
                                    Assert.Equal(original.Id, stopped.Id);
                                    Assert.True(stopped.IsDeleted);
                                    Assert.Equal((int)GameUserStatus.Banned, stopped.Status);
                                    Assert.True(stopped.DeleteTime > 0);
                                    Assert.Equal(ApplicationTestHost.Member, stopped.DeletedId);
                                    var stoppedBefore = JsonSerializer.Serialize(stopped);
                                    foreach (var action in new[] { "delete", "ban", "unseal" })
                                    {
                                        using (var repeated = await host.Post("api/gameUser/" + action, ApplicationTestHost.Member, host.A, new { id = host.Player }))
                                        {
                                            Assert.Equal(HttpStatusCode.NotFound, repeated.StatusCode);
                                            Assert.Equal(await Error(absent), await Error(repeated));
                                        }
                                    }

                                    Assert.Equal(stoppedBefore, JsonSerializer.Serialize(await RawProfile(host.Db, host.A, host.Player)));
                                    Assert.Equal(globalBefore, JsonSerializer.Serialize(await host.Db.Queryable<GameUserEntity>().InSingleAsync(host.Player)));
                                    Assert.Equal(otherBefore, JsonSerializer.Serialize(await host.Profile(host.B)));
                                    _output.WriteLine(JsonSerializer.Serialize(new
                                    {
                                        provider = "PostgreSQL", applicationId = host.A, userId = host.Player,
                                        stopped.Id, stopped.IsDeleted, stopped.Status, stopped.DeleteTime, stopped.DeletedId,
                                        globalAccountUnchanged = true, otherApplicationUnchanged = true, repeatedMutations = "404", retainedProfileCount = 2
                                    }));
                                    Assert.Equal(2, await host.Db.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync(p => p.UserId == host.Player));
                                    foreach (var action in new[] { "page", "select", "selectString" })
                                    {
                                        using (var a = await host.Post("api/gameUser/" + action, ApplicationTestHost.Member, host.A, new { id = host.Player, page = 1, pageSize = 20 }))
                                        {
                                            using (var b = await host.Post("api/gameUser/" + action, ApplicationTestHost.OperatorA, host.B, new { id = host.Player, page = 1, pageSize = 20 }))
                                            {
                                                Assert.Equal(HttpStatusCode.OK, a.StatusCode);
                                                Assert.Equal(HttpStatusCode.OK, b.StatusCode);
                                                Assert.DoesNotContain(host.Player.ToString(), await a.Content.ReadAsStringAsync());
                                                Assert.Contains(host.Player.ToString(), await b.Content.ReadAsStringAsync());
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task PostgreSql_RealGuard_StoppedProfileCannotBeReactivatedOrRediscoveredThroughPlayers()
    {
        using (var host = new ApplicationTestHost())
        {
            await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "profile-root");
            await host.SeedBusinessUserAsync(ApplicationTestHost.Member, "profile-operator");
            var a = await host.SeedApplicationAsync("PROFILE_A");
            var b = await host.SeedApplicationAsync("PROFILE_B");
            var menuIds = new List<long>();
            foreach (var action in new[] { "ban", "unseal", "delete" })
            {
                long menuId;
                if (action == "delete")
                {
                    menuId = 77103;
                    await host.SeedButtonAsync(menuId, "profile:deactivate");
                }
                else
                {
                    var menu = await host.Db.Queryable<Entity.Global.GlobalMenuEntity>().FirstAsync(m => m.Key == "gameUserEntity:" + action);
                    Assert.NotNull(menu);
                    menuId = menu.Id;
                }

                menuIds.Add(menuId);
                await host.SeedEndpointAsync("POST", GameFrameX.Core.Authorization.ApiEndpointIdentity.NormalizeRoutePath("api/gameUser/" + action), false, menuId);
            }

            foreach (var action in new[] { "page", "detail", "select", "selectString" })
            {
                var button = 77200L + menuIds.Count;
                await host.SeedButtonAsync(button, "profile-read:" + action);
                var route = GameFrameX.Core.Authorization.ApiEndpointIdentity.NormalizeRoutePath("api/gameUser/" + action);
                await host.SeedEndpointAsync(action == "detail" ? "GET" : "POST", route, false, button);
                menuIds.Add(button);
            }

            var role = await host.SeedTemplateRoleAsync("PROFILE_OPERATOR", menuIds.ToArray());
            await host.GrantFromSuperAdministratorAsync(a, ApplicationTestHost.Member, role);
            await host.GrantFromSuperAdministratorAsync(b, ApplicationTestHost.Member, role);
            host.Db.CodeFirst.InitTables<GameUserEntity, GameAppPlayerProfileEntity, GamePlayerEntity, GameAreaEntity>();
            var user = new GameUserEntity { Id = 77101, Name = "profile-player", UserName = "profile-player", Status = GameUserStatus.Active };
            await Insert(host.Db, user);
            await Insert(host.Db, new GameAppPlayerProfileEntity { ApplicationId = a, UserId = user.Id });
            await Insert(host.Db, new GameAppPlayerProfileEntity { ApplicationId = b, UserId = user.Id });
            var area = new GameAreaEntity { Id = 77102, ApplicationId = a, Name = "profile-area" };
            await Insert(host.Db, area);
            await Insert(host.Db, new GamePlayerEntity { AreaId = area.Id, UserId = user.Id, Name = "retained-player" });
            var service = new GameUserService(new SqlSugarRepository<GameUserEntity>(host.Db));
            var globalBefore = JsonSerializer.Serialize(await host.Db.Queryable<GameUserEntity>().InSingleAsync(user.Id));
            var otherBefore = JsonSerializer.Serialize(await RawProfile(host.Db, b, user.Id));
            try
            {
                SetContext(a, "detail");
                Assert.Equal(user.Id, (await service.GetAsync(new BaseIdRequest { Id = user.Id })).Id);
                SetContext(a, "ban");
                await service.BanAsync(new DeleteGameUserEntityRequest { Id = user.Id });
                SetContext(a, "delete");
                await service.DeleteAsync(new BaseDeleteRequest { Id = user.Id });
                var stopped = await RawProfile(host.Db, a, user.Id);
                Assert.True(stopped.IsDeleted);
                Assert.True(stopped.DeleteTime > 0);
                Assert.Equal(ApplicationTestHost.Member, stopped.DeletedId);
                Assert.Equal("profile-actor", stopped.DeletedName);
                Assert.Equal((int)GameUserStatus.Banned, stopped.Status);
                var stoppedBefore = JsonSerializer.Serialize(stopped);
                for (var pass = 0; pass < 2; pass++)
                {
                    SetContext(a, "delete");
                    await NotFound(() => service.DeleteAsync(new BaseDeleteRequest { Id = user.Id }));
                    SetContext(a, "unseal");
                    await NotFound(() => service.UnsealAsync(new DeleteGameUserEntityRequest { Id = user.Id }));
                    SetContext(a, "ban");
                    await NotFound(() => service.BanAsync(new DeleteGameUserEntityRequest { Id = user.Id }));
                    SetContext(a, "detail");
                    await NotFound(() => service.GetAsync(new BaseIdRequest { Id = user.Id }));
                    SetContext(a, "page");
                    Assert.Empty((await service.PageAsync(new PageGameUserEntityRequest { Page = 1, PageSize = 20 })).Items);
                    SetContext(a, "select");
                    Assert.Empty(await service.SelectAsync(new BaseSelectPageRequest()));
                    SetContext(a, "selectString");
                    Assert.Empty(await service.SelectStringAsync(new BaseSelectPageRequest()));
                }

                Assert.Equal(stoppedBefore, JsonSerializer.Serialize(await RawProfile(host.Db, a, user.Id)));
                Assert.Equal(2, await host.Db.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync(p => p.UserId == user.Id));
                Assert.True(await host.Db.Queryable<GamePlayerEntity>().AnyAsync(r => r.UserId == user.Id));
                Assert.Equal(globalBefore, JsonSerializer.Serialize(await host.Db.Queryable<GameUserEntity>().InSingleAsync(user.Id)));
                Assert.Equal(otherBefore, JsonSerializer.Serialize(await RawProfile(host.Db, b, user.Id)));
                _output.WriteLine(JsonSerializer.Serialize(new
                {
                    provider = "PostgreSQL", applicationId = a, userId = user.Id,
                    stopped.Id, stopped.IsDeleted, stopped.Status, stopped.DeleteTime, stopped.DeletedId, stopped.DeletedName,
                    globalAccountUnchanged = true, otherApplicationUnchanged = true, playerRetainedWithoutRevival = true, retainedProfileCount = 2
                }));
                SetContext(b, "detail");
                Assert.Equal(user.Id, (await service.GetAsync(new BaseIdRequest { Id = user.Id })).Id);
            }
            finally
            {
                new HttpContextAccessor().HttpContext = null;
            }
        }
    }

    private static async Task NotFound(Func<Task> action)
    {
        var failure = await Assert.ThrowsAsync<BusinessException>(action);
        Assert.Equal(404, failure.HttpStatusCode);
        Assert.Equal(20000001, failure.Code);
    }

    private static async Task<string> Error(HttpResponseMessage response)
    {
        using (var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            return body.RootElement.GetProperty("code") + ":" + body.RootElement.GetProperty("message").GetString();
        }
    }

    private static Task<GameAppPlayerProfileEntity> RawProfile(ISqlSugarClient db, long application, long user)
    {
        return db.Queryable<GameAppPlayerProfileEntity>().ClearFilter().FirstAsync(p => p.ApplicationId == application && p.UserId == user);
    }

    private static async Task Insert<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
        {
            if (property.GetValue(entity) == null)
            {
                property.SetValue(entity, string.Empty);
            }
        }

        await db.Insertable(entity).ExecuteCommandAsync();
    }

    private static void SetContext(long application, string action)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimConst.UserId, ApplicationTestHost.Member.ToString()),
                new Claim(ClaimConst.RealName, "profile-actor")
            }, "profile-regression"))
        };
        context.Request.Method = action == "detail" ? "GET" : "POST";
        context.Request.Path = "/api/gameUser/" + action;
        context.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = application.ToString();
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("api/gameUser/" + action), 0, new EndpointMetadataCollection(ReadServiceTestAuthorization.ResolveAction("api/gameUser/" + action)), action));
        new HttpContextAccessor().HttpContext = context;
    }
}