using GameFrameX.Core.Const.MenuSeed;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;
using System.Text.Json;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Option;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Hub;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.PlatformJwt;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SignalR;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Enum;
using GameFrameX.Web.Api.ApiRouting;
using GameFrameX.Web.Api.DependencyInjection;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 宿主管线级授权回归（真实 PostgreSQL）：与 <see cref="AuthorizationPipelineTests"/> 同一套断言，数据库换成本机临时容器内新建的专用库。
/// 未配置 <see cref="PostgresTestDatabase.ConnectionStringEnvironmentVariable"/> 或数据库不可达时整类跳过。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class AuthorizationPipelinePostgresTests : AuthorizationPipelineTestSuite, IClassFixture<AuthorizationPipelinePostgresTests.PostgresFixture>
{
    public AuthorizationPipelinePostgresTests(PostgresFixture fixture)
    {
        Fixture = fixture;
    }

    protected override PipelineFixture Fixture { get; }


    [SkippableFact]
    public async Task DockerTagSelection_UsesPageOnlyWithinGrantedApplication()
    {
        var database = Fixture.Database;
        const long user = 42001;
        await database.SeedBusinessUserAsync(user, "tag-reader");
        var role = await database.SeedRoleAsync("tag-page", RoleUsageEnum.ApplicationTemplate, false, StableSeedId.Menu("gameDockerEntity:page"));
        await database.SeedMembershipAsync(Fixture.ApplicationA, user, role);
        foreach (var application in new[] { Fixture.ApplicationA, Fixture.ApplicationB })
        {
            await database.Db.Insertable(new GameFrameX.Entity.Business.Game.GameDockerTagEntity
            {
                Id = application, ApplicationId = application, Name = "selection-" + application,
                Description = "fixture", ServerVersion = "local", IsEnabled = true, IsDeleted = false,
            }).ExecuteCommandAsync();
        }
        using (var client = Fixture.CreateClient())
        {
            const string select = "/api/gameDockerTag/select";
            using (var response = await Fixture.SendAsync(client, select, user, new { pageSize = 10 }, applicationId: Fixture.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                {
                    var row = Assert.Single(document.RootElement.GetProperty("data").EnumerateArray());
                    Assert.Equal("selection-" + Fixture.ApplicationA, row.GetProperty("value").GetString());
                }
            }
            using (var other = await Fixture.SendAsync(client, select, user, applicationId: Fixture.ApplicationB))
            {
                Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
            }
            using (var withoutKey = await Fixture.SendAsync(client, select, Member, applicationId: Fixture.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.Forbidden, withoutKey.StatusCode);
            }
            using (var delete = await Fixture.SendAsync(client, "/api/gameDockerTag/delete", user, new { id = Fixture.ApplicationA }, applicationId: Fixture.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
            }
            Assert.Equal(2, await database.Db.Queryable<GameFrameX.Entity.Business.Game.GameDockerTagEntity>().Where(tag => tag.IsDeleted == false).CountAsync());
        }
    }

    [SkippableFact]
    public async Task DatabaseChanges_RequireExactPlatformGrantAndSuperAdministrator()
    {
        var database = Fixture.Database;
        var actions = new[] { "addTable", "updateTable", "addColumn", "updateColumn", "deleteColumn", "deleteTable" };
        const string first = "system_permission_original";
        const string second = "system_permission_renamed";
        var bodies = new object[]
        {
            new { tableName = first, configId = "main", dbColumnInfoList = new[] { new { dbColumnName = "identifier", dataType = "integer", isPrimarykey = 1 } } },
            new { oldTableName = first, tableName = second, configId = "main", description = "permission" },
            new { tableName = second, configId = "main", dbColumnName = "material", dataType = "integer", isNullable = 1 },
            new { tableName = second, configId = "main", oldColumnName = "material", columnName = "replacement", description = "permission" },
            new { tableName = second, configId = "main", dbColumnName = "replacement" },
            new { tableName = second, configId = "main" },
        };
        string State() => database.Db.Ado.GetString(@"
            select coalesce(string_agg(table_name || '.' || column_name, ',' order by column_name), '')
            from information_schema.columns where table_schema = 'public'
            and table_name in ('system_permission_original', 'system_permission_renamed')
            ");
        var states = new[] { "", first + ".identifier", second + ".identifier",
            second + ".identifier," + second + ".material", second + ".identifier," + second + ".replacement",
            second + ".identifier", "" };
        using (var client = Fixture.CreateClient())
        {
            for (var index = 0; index < actions.Length; index++)
            {
                var action = actions[index];
                var key = "systemDatabase:" + action;
                var route = "/api/systemDatabase/" + action;
                var account = 41000L + index * 10;
                var exact = await database.SeedRoleAsync("exact-" + action, RoleUsageEnum.Platform, false, StableSeedId.Menu(key));
                await database.SeedBusinessUserAsync(account, "regular-" + action);
                await database.GrantPlatformRoleAsync(account, exact);
                for (var scenario = 0; scenario <= 5; scenario++)
                {
                    var user = account + scenario;
                    if (scenario != 0)
                    {
                        await database.SeedSuperAdministratorAsync(user, "administrator-" + user);
                    }
                    if (scenario == 2 || scenario == 3)
                    {
                        var other = scenario == 2 ? "list" : actions[(index + 1) % actions.Length];
                        var role = await database.SeedRoleAsync("other-" + user, RoleUsageEnum.Platform, false, StableSeedId.Menu("systemDatabase:" + other));
                        await database.GrantPlatformRoleAsync(user, role);
                    }
                    if (scenario == 4)
                    {
                        var application = await database.SeedRoleAsync("application-" + user, RoleUsageEnum.ApplicationTemplate, false, StableSeedId.Menu(key));
                        await database.SeedMembershipAsync(Fixture.ApplicationA, user, application);
                    }
                    if (scenario == 5)
                    {
                        await database.GrantPlatformRoleAsync(user, exact);
                    }
                    var allowed = scenario == 5;
                    using (var buttons = await Fixture.SendAsync(client, HttpMethod.Get, "/api/globalMenu/ownButtonPermList", user,
                               superAdministrator: scenario != 0, applicationId: Fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.OK, buttons.StatusCode);
                        using (var json = JsonDocument.Parse(await buttons.Content.ReadAsStringAsync()))
                        {
                            var keys = json.RootElement.GetProperty("data").EnumerateArray().Select(item => item.GetString()).ToList();
                            Assert.True(keys.Contains(key) == allowed, $"{action} buttons {scenario}");
                        }
                    }
                    if (allowed)
                    {
                        var invalid = JsonSerializer.SerializeToNode(bodies[index])!.AsObject();
                        invalid["tableName"] = "outside_permission_scope";
                        using (var rejected = await Fixture.SendAsync(client, route, user, invalid, true, Fixture.ApplicationA))
                        {
                            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
                            Assert.Equal(states[index], State());
                            Assert.False(database.Db.DbMaintenance.IsAnyTable("outside_permission_scope", false));
                        }
                    }
                    using (var result = await Fixture.SendAsync(client, route, user, bodies[index], scenario != 0, Fixture.ApplicationA))
                    {
                        Assert.True(result.StatusCode == (allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden),
                            $"{action} scenario {scenario} status {result.StatusCode}");
                        Assert.Equal(states[allowed ? index + 1 : index], State());
                        if (allowed && action == "addTable")
                        {
                            using (var duplicate = await Fixture.SendAsync(client, route, user, bodies[index], true, Fixture.ApplicationA))
                            {
                                Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
                                using (var failure = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync()))
                                {
                                    Assert.Equal(20000004, failure.RootElement.GetProperty("code").GetInt32());
                                }
                                Assert.Equal(states[1], State());
                            }
                        }
                        if (allowed && action == "updateColumn")
                        {
                            Assert.Equal("permission", database.Db.Ado.GetString(
                                "select col_description('system_permission_renamed'::regclass, attnum) from pg_attribute where attrelid = 'system_permission_renamed'::regclass and attname = 'replacement'"));
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 每个夹具实例新建一个专用 PostgreSQL 测试库，销毁时删除。
    /// </summary>
    public sealed class PostgresFixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public PostgresFixture() : base(usePostgres: true)
        {
        }
    }
}
