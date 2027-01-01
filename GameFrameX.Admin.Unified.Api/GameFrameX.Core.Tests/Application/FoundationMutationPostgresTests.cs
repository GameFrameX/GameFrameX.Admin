using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Authorization;
using GameFrameX.Entity.Global;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Job;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using GameFrameX.ObjectStorage.Abstract;
using GameFrameX.ObjectStorage.Local;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;
using GameFrameX.Core.Logging;
using GameFrameX.Core.EventBus;
using Microsoft.Extensions.Logging;
using GameFrameX.Core.Const;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实 MVC/JWT 授权链与独占 PostgreSQL 库的基础运营写入边界。</summary>
[Collection("MenuSeedCatalog")]
public sealed class FoundationMutationPostgresTests : IClassFixture<FoundationMutationPostgresTests.Fixture>
{
    private readonly Fixture _fixture;

    public FoundationMutationPostgresTests(Fixture fixture)
    {
        _fixture = fixture;
    }

    public static IEnumerable<object[]> ExplicitCatalogActions()
    {
        return ExplicitActionMenus.Build().Select(menu => new object[] { menu.Key!, menu.Permission! });
    }

    [SkippableTheory]
    [MemberData(nameof(ExplicitCatalogActions))]
    public async Task ExplicitCatalogAction_RejectsPageOnlyRole(string key, string permission)
    {
        var db = _fixture.Database.Db;
        var path = ApiEndpointIdentity.RouteNameToRoutePath(permission);
        var endpoint = await db.Queryable<GlobalApiEndpointEntity>().SingleAsync(row => row.RoutePath == path && row.IsEnabled == true);
        var menuId = StableSeedId.Menu(key);
        Assert.True(await db.Queryable<GlobalMenuEndpointEntity>().AnyAsync(row => row.EndpointId == endpoint.Id
                                                                                   && row.MenuId == menuId && !row.IsAuto && row.IsDeleted == false));
        using (var client = _fixture.CreateClient())
        {
            var action = permission.Split(':')[1];
            if (permission.StartsWith("file:", StringComparison.Ordinal))
            {
                using (var upload = await _fixture.UploadAsync(client, action, Member, _fixture.ApplicationB,
                           action.StartsWith("platform", StringComparison.Ordinal) ? "Platform" : "Application"))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);
                    return;
                }
            }

            var job = new SystemJobDetailEntity
            {
                Id = NextId(), JobId = "catalog_" + NextId(), JobScope = "Application",
                ApplicationId = _fixture.ApplicationB, CreateType = JobCreateTypeEnum.BuiltIn, Properties = "{}"
            };
            if (permission.StartsWith("systemJob:", StringComparison.Ordinal))
            {
                await db.Insertable(job).ExecuteCommandAsync();
            }

            using (var response = await _fixture.SendAsync(client, new HttpMethod(endpoint.HttpMethod), path, Member,
                       new { jobId = job.JobId, triggerId = "catalog", id = job.Id, args = "[]", triggerType = "Interval" }, applicationId: _fixture.ApplicationB))
            {
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{permission} {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            }
        }
    }

    [SkippableTheory]
    [InlineData("uploadFile", "platformUploadFile")]
    [InlineData("uploadFileFromBase64", "platformUploadFileFromBase64")]
    [InlineData("uploadFiles", "platformUploadFiles")]
    public async Task ScopedUpload_RequiresItsOwnGrant_AndHonorsRevocation(string action, string platformAction)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var user = NextId();
            await _fixture.Database.SeedBusinessUserAsync(user, "upload" + user);
            var pageRole = await _fixture.Database.SeedRoleAsync("upload" + user, RoleUsageEnum.ApplicationTemplate, false,
                StableSeedId.Menu("route:systemUserCenter"));
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, user, pageRole);
            var button = StableSeedId.Menu("systemFile:" + action);
            using (var personalOnly = await _fixture.UploadAsync(client, action, user, _fixture.ApplicationA))
            {
                Assert.Equal(HttpStatusCode.Forbidden, personalOnly.StatusCode);
                await db.Insertable(new RoleMenuEntity { RoleId = pageRole, MenuId = StableSeedId.Menu("route:systemFile") }).ExecuteCommandAsync();
                using (var pageOnly = await _fixture.UploadAsync(client, action, user, _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, pageOnly.StatusCode);
                    await db.Insertable(new RoleMenuEntity { RoleId = pageRole, MenuId = button }).ExecuteCommandAsync();
                    using (var allowed = await _fixture.UploadAsync(client, action, user, _fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
                        using (var cross = await _fixture.UploadAsync(client, action, user, _fixture.ApplicationB))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, cross.StatusCode);
                            using (var platformOnly = await _fixture.UploadAsync(client, platformAction, user, _fixture.ApplicationA, "Platform"))
                            {
                                Assert.Equal(HttpStatusCode.Forbidden, platformOnly.StatusCode);
                                using (var platform = await _fixture.UploadAsync(client, platformAction, SuperAdministrator, null, "Platform", true))
                                {
                                    Assert.True(platform.StatusCode == HttpStatusCode.OK, await platform.Content.ReadAsStringAsync());
                                    await db.Deleteable<RoleMenuEntity>().Where(row => row.RoleId == pageRole && row.MenuId == button).ExecuteCommandAsync();
                                    using (var revoked = await _fixture.UploadAsync(client, action, user, _fixture.ApplicationA))
                                    {
                                        Assert.Equal(HttpStatusCode.Forbidden, revoked.StatusCode);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("globalMenu/list")]
    [InlineData("systemDatabase/columnList")]
    public async Task PlatformMetadata_RequiresLogin(string route)
    {
        using (var client = _fixture.CreateClient())
        {
            using (var response = await client.GetAsync("/api/" + route))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    [SkippableTheory]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("enable")]
    [InlineData("disable")]
    [InlineData("revoke")]
    [InlineData("refresh")]
    public async Task CredentialRoutes_EnforceApplicationAndAction_BeforeWriting(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var a = await _fixture.CredentialAsync(_fixture.ApplicationA);
            var b = await _fixture.CredentialAsync(_fixture.ApplicationB);
            var route = "/api/gameAppOpenAccess/" + action;
            var body = new { Id = a.Id, BindUserId = Member, Scenario = "pipeline", Purpose = "test", SubjectName = "member", ScopesJson = "[\"package-report\"]", RowVersion = 0 };
            if (action != "add")
            {
                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, OperatorA, body, applicationId: _fixture.ApplicationB)).StatusCode);
            }

            var forbidden = await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationB);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            var invisible = await _fixture.SendAsync(client, route, SuperAdministrator, body, true, _fixture.ApplicationA);
            Assert.Equal(HttpStatusCode.NotFound, invisible.StatusCode);
            var forged = await _fixture.SendAsync(client, route, Member, body, applicationId: long.MaxValue);
            Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
            var positive = await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationA);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            Assert.Equal(b.AccessSecret, (await _fixture.Database.Db.Queryable<GameAppOpenAccessEntity>().ClearFilter().FirstAsync(row => row.Id == b.Id)).AccessSecret);
            if (action == "add")
            {
                var response = await positive.Content.ReadFromJsonAsync<JsonElement>();
                var id = response.GetProperty("data").GetProperty(nameof(EntityBase.Id)).GetInt64();
                Assert.Equal(_fixture.ApplicationA, (await _fixture.Database.Db.Queryable<GameAppOpenAccessEntity>().FirstAsync(row => row.Id == id)).ApplicationId);
            }
            else
            {
                if (action == "delete")
                {
                    Assert.False(await _fixture.Database.Db.Queryable<GameAppOpenAccessEntity>().FirstAsync(row => row.Id == a.Id) is { IsDeleted: false });
                }
                else
                {
                    var after = await _fixture.Database.Db.Queryable<GameAppOpenAccessEntity>().ClearFilter().FirstAsync(row => row.Id == a.Id);
                    Assert.Equal(_fixture.ApplicationA, after.ApplicationId);
                    if (action == "disable" || action == "revoke")
                    {
                        Assert.False(after.IsEnabled);
                    }

                    if (action == "enable")
                    {
                        Assert.True(after.IsEnabled);
                    }

                    if (action == "refresh")
                    {
                        Assert.NotEqual(a.AccessSecret, after.AccessSecret);
                    }

                    if (action == "update")
                    {
                        Assert.Equal("member", after.SubjectName);
                    }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("add")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task TimeJobRoutes_CheckMailAndExistingRecord_WithoutCrossApplicationWrites(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var mailA = await _fixture.MailAsync(_fixture.ApplicationA);
            var mailB = await _fixture.MailAsync(_fixture.ApplicationB);
            var job = Fill(new GameTimeJobEntity { ApplicationId = _fixture.ApplicationA, Name = "GameMailDeliveryJob", Cron = "0 0 0 1 1 *", Source = "Manual", MailId = mailA.Id, CreatedId = Member });
            await db.Insertable(job).ExecuteCommandAsync();
            var route = "/api/gameTimeJob/" + action;
            var body = new { Id = job.Id, Name = "GameMailDeliveryJob", Cron = "0 1 0 1 1 *", MailId = mailA.Id, RowVersion = 0 };
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, OperatorA, body, applicationId: _fixture.ApplicationB)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationB)).StatusCode);
            if (action != "delete")
            {
                var bad = new { Id = job.Id, Name = "GameMailDeliveryJob", Cron = "0 1 0 1 1 *", MailId = mailB.Id, RowVersion = 0 };
                var before = await db.Queryable<GameTimeJobEntity>().CountAsync();
                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, Member, bad, applicationId: _fixture.ApplicationA)).StatusCode);
                Assert.Equal(before, await db.Queryable<GameTimeJobEntity>().CountAsync());
                Assert.Equal(mailA.Id, (await db.Queryable<GameTimeJobEntity>().FirstAsync(row => row.Id == job.Id)).MailId);
            }

            var validBody = action == "add" ? (object)new { Name = "GameMailDeliveryJob", Cron = "0 1 0 1 1 *", MailId = mailA.Id } : body;
            if (action != "delete")
            {
                var sendRole = await _fixture.Database.SeedRoleAsync("SCHEDULE_SEND_" + action, RoleUsageEnum.ApplicationTemplate, false, MailButton);
                await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, Member, sendRole);
            }

            var positive = await _fixture.SendAsync(client, route, Member, validBody, applicationId: _fixture.ApplicationA);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            if (action == "add")
            {
                var payload = await positive.Content.ReadFromJsonAsync<JsonElement>();
                var createdId = payload.GetProperty("data").GetProperty(nameof(EntityBase.Id)).GetInt64();
                var created = await db.Queryable<GameTimeJobEntity>().FirstAsync(row => row.Id == createdId);
                Assert.Equal(_fixture.ApplicationA, created.ApplicationId);
                Assert.Equal(Member, created.CreatedId);
                Assert.Equal(mailA.Id, created.MailId);
                Assert.Equal("Manual", created.Source);
            }

            if (action == "delete")
            {
                Assert.False(await db.Queryable<GameTimeJobEntity>().ClearFilter().AnyAsync(row => row.Id == job.Id && row.IsDeleted == false));
            }

            if (action == "update")
            {
                var preserved = await _fixture.SendAsync(client, route, Member,
                    new { Id = job.Id, Name = "GameMailDeliveryJob", Cron = "0 2 0 1 1 *" }, applicationId: _fixture.ApplicationA);
                Assert.True(preserved.StatusCode == HttpStatusCode.OK, await preserved.Content.ReadAsStringAsync());
                Assert.Equal(mailA.Id, (await db.Queryable<GameTimeJobEntity>().FirstAsync(row => row.Id == job.Id)).MailId);
            }
        }
    }

    [SkippableFact]
    public async Task MailInstruction_EditRequiresEditorsSendGrant_AndPersistsActualActor()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var app = _fixture.ApplicationA;
            var oldMail = await _fixture.MailAsync(app);
            var newMail = await _fixture.MailAsync(app);
            var job = Fill(new GameTimeJobEntity
            {
                ApplicationId = app, CreatedId = Member, SubmittedBy = Member, InstructionVersion = 1,
                Name = "GameMailDeliveryJob", Cron = "0 0 0 1 1 *", Source = "Manual", MailId = oldMail.Id
            });
            await db.Insertable(job).ExecuteCommandAsync();
            var editor = NextId();
            await _fixture.Database.SeedBusinessUserAsync(editor, "editor-" + editor);
            var role = await _fixture.Database.SeedRoleAsync("editor-" + editor, RoleUsageEnum.ApplicationTemplate, false, 89111);
            await _fixture.Database.SeedMembershipAsync(app, editor, role);
            var body = new { job.Id, job.Name, job.Cron, MailId = newMail.Id, RowVersion = 0 };
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/GameTimeJob/Update", editor, body, applicationId: app)).StatusCode);
            var retained = await db.Queryable<GameTimeJobEntity>().InSingleAsync(job.Id);
            Assert.Equal(oldMail.Id, retained.MailId);
            Assert.Equal(Member, retained.SubmittedBy);
            Assert.Equal(1, retained.InstructionVersion);
            await db.Insertable(new RoleMenuEntity { MenuId = MailButton, RoleId = role }).ExecuteCommandAsync();
            using (var edited = await _fixture.SendAsync(client, "/api/GameTimeJob/Update", editor, body, applicationId: app))
            {
                Assert.True(edited.StatusCode == HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
                var updated = await db.Queryable<GameTimeJobEntity>().InSingleAsync(job.Id);
                Assert.Equal(Member, updated.CreatedId);
                Assert.Equal(editor, updated.SubmittedBy);
                Assert.Equal(2, updated.InstructionVersion);
                Assert.Equal(newMail.Id, updated.MailId);
                Assert.Equal(GameMailStatus.Draft, (await db.Queryable<GameMailEntity>().InSingleAsync(newMail.Id)).Status);
            }
        }
    }

    [SkippableTheory]
    [InlineData("logDiff")]
    [InlineData("logException")]
    [InlineData("logOperation")]
    [InlineData("logVisit")]
    public async Task ClearRoutes_KeepOtherApplicationAndPlatformRows(string service)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var type = service switch { "logDiff" => typeof(LogDiffEntity), "logException" => typeof(LogExceptionEntity), "logOperation" => typeof(LogOperationEntity), _ => typeof(LogVisitEntity) };
            var table = db.EntityMaintenance.GetTableName(type);
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {table} (id, application_id, source_module, event_scope, is_deleted, created_time) VALUES (@a, @appA, 'gameMail', 'Application', false, 1), (@b, @appB, 'gameMail', 'Application', false, 1)", new { a = NextId(), b = NextId(), appA = _fixture.ApplicationA, appB = _fixture.ApplicationB });
            var protectedId = NextId();
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {table} (id, application_id, source_module, event_scope, is_deleted, created_time, created_id) VALUES (@protectedId, @appA, 'gameMail', 'Application', false, 1, @actor)",
                new { protectedId, appA = _fixture.ApplicationA, actor = SuperAdministrator });
            // 普通运营的清空只影响可见记录。预先保存本应用内应保留的超管主键，含其他用例实际写入的审计。
            var protectedRows = await db.Ado.SqlQueryAsync<long>($@"SELECT a.id FROM {table} a
            WHERE a.application_id = @appA AND (
                to_jsonb(a)->>'account' = 'superadmin'
                OR EXISTS (SELECT 1 FROM system_user_entity u WHERE u.account_type = @superType
                    AND (u.id = a.created_id OR u.account = to_jsonb(a)->>'account')))
            ORDER BY a.id", new { appA = _fixture.ApplicationA, superType = (int)AccountTypeEnum.SuperAdmin });
            Assert.Contains(protectedId, protectedRows);
            var allApplicationRows = $"SELECT id FROM {table} WHERE application_id=@id ORDER BY id";
            var beforeB = await db.Ado.SqlQueryAsync<long>(allApplicationRows, new { id = _fixture.ApplicationB });
            var platformType = service switch { "logDiff" => typeof(SystemLogDiffEntity), "logException" => typeof(SystemLogExceptionEntity), "logOperation" => typeof(SystemLogOperationEntity), _ => typeof(SystemLogVisitEntity) };
            var platformTable = db.EntityMaintenance.GetTableName(platformType);
            var platformId = NextId();
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {platformTable} (id, event_scope, is_deleted, created_time) VALUES (@id, 'Global', false, 1)", new { id = platformId });
            var route = "/api/" + service + "/clear";
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, route, Member, applicationId: _fixture.ApplicationB)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, SuperAdministrator, superAdministrator: true, applicationId: _fixture.ApplicationA)).StatusCode);
            var positive = await _fixture.SendAsync(client, route, OperatorA, applicationId: _fixture.ApplicationA);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            Assert.Equal(protectedRows, await db.Ado.SqlQueryAsync<long>(allApplicationRows, new { id = _fixture.ApplicationA }));
            Assert.Equal(beforeB, await db.Ado.SqlQueryAsync<long>(allApplicationRows, new { id = _fixture.ApplicationB }));
            Assert.Equal(1, await db.Ado.GetIntAsync($"SELECT count(*) FROM {platformTable} WHERE id=@id", new { id = platformId }));
        }
    }

    [SkippableTheory]
    [InlineData("uploadFile")]
    [InlineData("uploadFileFromBase64")]
    [InlineData("uploadFiles")]
    [InlineData("uploadAvatar")]
    [InlineData("uploadSignature")]
    public async Task UploadRoutes_PersistTrustedScope_AndDoNotDeduplicateAcrossApplications(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var personal = action is "uploadAvatar" or "uploadSignature";
            Assert.Equal(HttpStatusCode.Unauthorized, (await _fixture.UploadAsync(client, action, 0, _fixture.ApplicationA)).StatusCode);
            var positive = await _fixture.UploadAsync(client, action, personal ? Outsider : Member, personal ? null : _fixture.ApplicationA);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            var payload = await positive.Content.ReadFromJsonAsync<JsonElement>();
            var data = payload.GetProperty("data");
            var id = (data.ValueKind == JsonValueKind.Array ? data[0] : data).GetProperty(nameof(EntityBase.Id)).GetInt64();
            var stored = await _fixture.Database.Db.Queryable<FileEntity>().FirstAsync(row => row.Id == id);
            Assert.Equal(personal ? "Self" : "Application", stored.FileScope);
            Assert.Equal(personal ? (long?)null : _fixture.ApplicationA, stored.ApplicationId);
            if (personal)
            {
                Assert.Equal(Outsider, stored.OwnerUserId);
                var forgedOwner = await _fixture.SendAsync(client, "/api/File/Delete", Member, new { Id = id, OwnerUserId = Outsider });
                Assert.Equal(HttpStatusCode.Forbidden, forgedOwner.StatusCode);
                Assert.True(await _fixture.Database.Db.Queryable<FileEntity>().AnyAsync(row => row.Id == id));
            }
            else
            {
                var before = await _fixture.Database.Db.Queryable<FileEntity>().CountAsync();
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.UploadAsync(client, action, Member, _fixture.ApplicationB)).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.UploadAsync(client, action, Member, long.MaxValue)).StatusCode);
                Assert.Equal(before, await _fixture.Database.Db.Queryable<FileEntity>().CountAsync());
                var second = await _fixture.UploadAsync(client, action, OperatorA, _fixture.ApplicationB);
                Assert.True(second.StatusCode == HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
                var secondPayload = await second.Content.ReadFromJsonAsync<JsonElement>();
                var secondData = secondPayload.GetProperty("data");
                var secondId = (secondData.ValueKind == JsonValueKind.Array ? secondData[0] : secondData).GetProperty(nameof(EntityBase.Id)).GetInt64();
                Assert.NotEqual(id, secondId);
                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.UploadAsync(client, action, SuperAdministrator, null, superAdministrator: true)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.UploadAsync(client, action, Member, null, "Platform")).StatusCode);
                var platform = await _fixture.UploadAsync(client, action, SuperAdministrator, null, "Platform", true);
                Assert.True(platform.StatusCode == HttpStatusCode.OK, await platform.Content.ReadAsStringAsync());
                var platformPayload = await platform.Content.ReadFromJsonAsync<JsonElement>();
                var platformData = platformPayload.GetProperty("data");
                var platformId = (platformData.ValueKind == JsonValueKind.Array ? platformData[0] : platformData).GetProperty(nameof(EntityBase.Id)).GetInt64();
                var platformFile = await _fixture.Database.Db.Queryable<FileEntity>().FirstAsync(row => row.Id == platformId);
                Assert.Equal("Platform", platformFile.FileScope);
                Assert.Null(platformFile.ApplicationId);
            }
        }
    }

    [SkippableFact]
    public async Task MixedActions_RemainApplicationActions_InRealRoleGrantMenu()
    {
        using (var client = _fixture.CreateClient())
        {
            var granted = await _fixture.SendAsync(client, "/api/Role/GrantMenu", SuperAdministrator,
                new { Id = _fixture.MutationRole, MenuIdList = new[] { 89111L } }, true);
            Assert.True(granted.StatusCode == HttpStatusCode.OK, await granted.Content.ReadAsStringAsync());
            var endpoint = await _fixture.Database.Db.Queryable<GlobalApiEndpointEntity>()
                .FirstAsync(row => row.HttpMethod == "POST" && row.RoutePath == "api/file/uploadfile");
            Assert.False(endpoint.IsAuthenticatedOnly);
            Assert.False(endpoint.IsPlatformScoped);
        }
    }

    [SkippableTheory]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task FileMutationRoutes_CheckPersistedScope_BeforeObjectStorage(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var file = Fill(new FileEntity { Id = NextId(), ApplicationId = _fixture.ApplicationA, FileScope = "Application", SourceModule = "file", FileName = "before", Suffix = ".txt", FilePath = "c411", Provider = "local", StorageConfigId = _fixture.StorageId });
            await _fixture.Database.Db.Insertable(file).ExecuteCommandAsync();
            var body = new { Id = file.Id, FileName = "after" };
            var route = "/api/file/" + action;
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, OperatorA, body, applicationId: _fixture.ApplicationB)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationB)).StatusCode);
            Assert.Equal("before", (await _fixture.Database.Db.Queryable<FileEntity>().FirstAsync(row => row.Id == file.Id)).FileName);
            var positive = await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationA);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            if (action == "update")
            {
                Assert.Equal("after", (await _fixture.Database.Db.Queryable<FileEntity>().FirstAsync(row => row.Id == file.Id)).FileName);
            }
        }
    }

    [SkippableFact]
    public async Task PlatformAndSelfRoutes_StillWork_WithoutImplicitApplicationPermission()
    {
        using (var client = _fixture.CreateClient())
        {
            Assert.Equal(HttpStatusCode.OK, (await _fixture.SendAsync(client, "/api/Role/Page", SuperAdministrator, superAdministrator: true)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await _fixture.SendAsync(client, "/api/Application/MyList", Outsider)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "/api/GameAppOpenAccess/Disable", SuperAdministrator, new { Id = 1 }, true, _fixture.ApplicationA)).StatusCode);
            using (var anonymous = await client.PostAsJsonAsync("/api/GameAppOpenAccess/Disable", new { Id = 1 }))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
                var dispatcher = new SystemJobDetailEntity
                {
                    Id = NextId(), JobId = "job_gameTimeJobDispatch", JobScope = "Application", ApplicationId = _fixture.ApplicationA,
                    JobType = typeof(GameTimeJobDispatchJob).FullName, AssemblyName = typeof(GameTimeJobDispatchJob).Assembly.GetName().Name
                };
                await _fixture.Database.Db.Insertable(dispatcher).ExecuteCommandAsync();
                var dispatcherBody = new { dispatcher.JobId };
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/SystemJob/PauseJob", Member, dispatcherBody, applicationId: _fixture.ApplicationA)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/SystemJob/PauseJob", SuperAdministrator, dispatcherBody, true)).StatusCode);
                await _fixture.Database.Db.Ado.ExecuteCommandAsync("UPDATE system_job_detail_entity SET job_scope='Platform', application_id=NULL WHERE id=@id", new { id = dispatcher.Id });
                var factory = _fixture.App.Services.GetRequiredService<ISchedulerFactory>();
                factory.AddJob(JobBuilder.Create(typeof(GameTimeJobDispatchJob)).LoadFrom(dispatcher));
                var platformDispatcher = await _fixture.SendAsync(client, "/api/SystemJob/PauseJob", SuperAdministrator, dispatcherBody, true);
                Assert.True(platformDispatcher.StatusCode == HttpStatusCode.OK, await platformDispatcher.Content.ReadAsStringAsync());
                Assert.True(factory.GetJob(dispatcher.JobId)!.IsPaused());
            }
        }
    }

    [SkippableTheory]
    [InlineData(JobCreateTypeEnum.Script)]
    [InlineData(JobCreateTypeEnum.Http)]
    public async Task UnattributableDynamicJobs_CannotBeCreatedActivatedOrPreloaded(JobCreateTypeEnum createType)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var id = NextId();
            var job = new SystemJobDetailEntity
            {
                Id = id, JobId = "c411_unknown_" + id,
                JobScope = "Platform", CreateType = createType, JobType = typeof(HttpJob).FullName,
                AssemblyName = typeof(HttpJob).Assembly.GetName().Name, ScriptCode = createType == JobCreateTypeEnum.Script ? "not executable C#" : null, Properties = "{}"
            };
            var before = await db.Queryable<SystemJobDetailEntity>().CountAsync();
            var create = await _fixture.SendAsync(client, "/api/SystemJob/AddJobDetail", SuperAdministrator, job, true);
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            Assert.Equal(before, await db.Queryable<SystemJobDetailEntity>().CountAsync());
            await db.Insertable(job).ExecuteCommandAsync();
            foreach (var action in new[] { "runJob", "startJob", "addJobTrigger", "updateJobTrigger", "startTrigger", "updateJobDetail" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/systemJob/" + action,
                    SuperAdministrator, job, true)).StatusCode);
            }

            using (var scope = _fixture.App.Services.CreateScope())
            {
                var persistence = scope.ServiceProvider.GetServices<IJobPersistence>().OfType<DbJobPersistence>().Single();
                var loaded = await persistence.PreloadAsync(CancellationToken.None);
                Assert.DoesNotContain(loaded, builder => builder.GetJobBuilder().JobId == job.JobId);
                Assert.True(await db.Queryable<SystemJobDetailEntity>().AnyAsync(row => row.Id == job.Id));
            }
        }
    }

    [SkippableTheory]
    [InlineData("addJobDetail")]
    [InlineData("updateJobDetail")]
    [InlineData("deleteJobDetail")]
    [InlineData("addJobTrigger")]
    [InlineData("updateJobTrigger")]
    [InlineData("deleteJobTrigger")]
    [InlineData("pauseAllJob")]
    [InlineData("pauseJob")]
    [InlineData("pauseTrigger")]
    [InlineData("runJob")]
    [InlineData("startAllJob")]
    [InlineData("startJob")]
    [InlineData("startTrigger")]
    public async Task SchedulerRoutes_ClassifyPersistedJobs_AndKeepApplicationJobsSeparate(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var id = NextId();
            var jobType = typeof(LogJob);
            var job = new SystemJobDetailEntity { Id = id, JobId = "c411_" + id, JobScope = "Platform", CreateType = JobCreateTypeEnum.BuiltIn, Properties = "{}", JobType = jobType.FullName, AssemblyName = jobType.Assembly.GetName().Name };
            await db.Insertable(job).ExecuteCommandAsync();
            var trigger = new SystemJobTriggerEntity { JobId = job.JobId, TriggerId = "c411_trigger_" + id, Args = "[]" };
            await db.Insertable(trigger).ExecuteCommandAsync();
            var factory = _fixture.App.Services.GetRequiredService<ISchedulerFactory>();
            factory.AddJob(SchedulerBuilder.Create(JobBuilder.Create(jobType).LoadFrom(job), TriggerBuilder.Create(trigger.TriggerId).LoadFrom(trigger)));
            var route = "/api/systemJob/" + action;
            var body = new { Id = action == "addJobTrigger" ? 0 : action.Contains("Trigger", StringComparison.Ordinal) ? trigger.Id : job.Id, JobId = job.JobId, TriggerId = action == "addJobTrigger" ? trigger.TriggerId + "_new" : trigger.TriggerId, CreateType = JobCreateTypeEnum.BuiltIn, Properties = "{}", JobType = job.JobType, JobScope = "Application", ApplicationId = _fixture.ApplicationB, AssemblyName = job.AssemblyName, TriggerType = "Interval", Args = "5" };
            // 平台脚本与全局扫描器不接受应用角色控制。
            var denied = await _fixture.SendAsync(client, route, Member, body, applicationId: _fixture.ApplicationB);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            ProjectScheduler? otherApplication = null;
            if (action is "pauseAllJob" or "startAllJob")
            {
                var a = new SystemJobDetailEntity { Id = NextId(), JobId = "c411_batch_a_" + id, JobScope = "Application", ApplicationId = _fixture.ApplicationA, CreateType = JobCreateTypeEnum.BuiltIn };
                var b = new SystemJobDetailEntity { Id = NextId(), JobId = "c411_batch_b_" + id, JobScope = "Application", ApplicationId = _fixture.ApplicationB, CreateType = JobCreateTypeEnum.BuiltIn };
                await db.Insertable(new[] { a, b }).ExecuteCommandAsync();
                factory.AddJob(JobBuilder.Create(typeof(HttpJob)).LoadFrom(a));
                factory.AddJob(JobBuilder.Create(typeof(HttpJob)).LoadFrom(b));
                var ownApplication = factory.GetJob(a.JobId)!;
                otherApplication = factory.GetJob(b.JobId)!;
                if (action == "startAllJob")
                {
                    ownApplication.Pause();
                    otherApplication.Pause();
                    factory.GetJob(job.JobId)!.Pause();
                }

                var malformed = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(new { }) };
                malformed.Headers.Add(TestAuthenticationHandler.UserHeader, SuperAdministrator.ToString());
                malformed.Headers.Add(TestAuthenticationHandler.SuperAdministratorHeader, "1");
                malformed.Headers.Add(ApplicationAuthorizationService.ApplicationIdHeaderName, "invalid");
                Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(malformed)).StatusCode);
                Assert.Equal(action == "startAllJob", factory.GetJob(job.JobId)!.IsPaused());
                var scoped = await _fixture.SendAsync(client, route, Member, applicationId: _fixture.ApplicationA);
                Assert.True(scoped.StatusCode == HttpStatusCode.OK, await scoped.Content.ReadAsStringAsync());
                Assert.Equal(action != "startAllJob", ownApplication.IsPaused());
                Assert.Equal(action == "startAllJob", otherApplication.IsPaused());
                Assert.Equal(action == "startAllJob", factory.GetJob(job.JobId)!.IsPaused());
            }

            if (action != "addJobDetail" && action != "pauseAllJob" && action != "startAllJob")
            {
                var scoped = new SystemJobDetailEntity { Id = NextId(), JobId = "c411_scoped_" + id, JobScope = "Application", ApplicationId = _fixture.ApplicationA, CreateType = JobCreateTypeEnum.BuiltIn };
                await db.Insertable(scoped).ExecuteCommandAsync();
                var cross = new { Id = scoped.Id, JobId = scoped.JobId, TriggerId = trigger.TriggerId };
                Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, OperatorA, cross, applicationId: _fixture.ApplicationB)).StatusCode);
                Assert.True(await db.Queryable<SystemJobDetailEntity>().AnyAsync(row => row.Id == scoped.Id && row.ApplicationId == _fixture.ApplicationA));
                if (action.EndsWith("Trigger", StringComparison.Ordinal) && action != "addJobTrigger")
                {
                    var foreignTrigger = new { Id = trigger.Id, JobId = scoped.JobId, TriggerId = trigger.TriggerId };
                    Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, route, OperatorA, foreignTrigger, applicationId: _fixture.ApplicationA)).StatusCode);
                    Assert.True(await db.Queryable<SystemJobTriggerEntity>().AnyAsync(row => row.Id == trigger.Id && row.JobId == job.JobId));
                }
            }

            var createdJobId = "c411_new_" + id;
            object positiveBody = action == "addJobDetail" ? new { JobId = createdJobId, CreateType = JobCreateTypeEnum.BuiltIn, Properties = "{}", JobType = job.JobType, AssemblyName = job.AssemblyName, JobScope = "Application", ApplicationId = _fixture.ApplicationB } : body;
            var oldLogId = NextId();
            if (action == "runJob")
            {
                await db.Ado.ExecuteCommandAsync("INSERT INTO log_diff_entity (id, created_time, event_scope, application_id, source_module, is_deleted) VALUES (@id, 1, 'Application', @app, 'gameMail', false)", new { id = oldLogId, app = _fixture.ApplicationA });
            }

            var positive = await _fixture.SendAsync(client, route, SuperAdministrator, positiveBody, true);
            Assert.True(positive.StatusCode == HttpStatusCode.OK, await positive.Content.ReadAsStringAsync());
            if (otherApplication != null)
            {
                Assert.Equal(action == "startAllJob", otherApplication.IsPaused());
            }

            if (action == "runJob")
            {
                Assert.False(await db.Queryable<LogDiffEntity>().ClearFilter().AnyAsync(row => row.Id == oldLogId));
            }

            if (action == "addJobDetail")
            {
                var created = await db.Queryable<SystemJobDetailEntity>().FirstAsync(row => row.JobId == createdJobId);
                Assert.Equal("Platform", created.JobScope);
                Assert.Null(created.ApplicationId);
            }

            if (action is "pauseAllJob" or "pauseJob")
            {
                Assert.True(factory.GetJob(job.JobId)!.IsPaused());
            }

            if (action is "startAllJob" or "startJob")
            {
                Assert.False(factory.GetJob(job.JobId)!.IsPaused());
            }

            if (action == "deleteJobDetail")
            {
                Assert.Null(factory.GetJob(job.JobId));
            }

            if (action == "addJobTrigger")
            {
                Assert.True(await db.Queryable<SystemJobTriggerEntity>().AnyAsync(row => row.JobId == job.JobId && row.TriggerId == trigger.TriggerId + "_new"));
            }

            if (action == "deleteJobTrigger")
            {
                Assert.False(await db.Queryable<SystemJobTriggerEntity>().AnyAsync(row => row.Id == trigger.Id));
            }

            if (action == "updateJobDetail")
            {
                var updated = await db.Queryable<SystemJobDetailEntity>().FirstAsync(row => row.Id == job.Id);
                Assert.Equal("Platform", updated.JobScope);
                Assert.Null(updated.ApplicationId);
            }
        }
    }

    [SkippableFact]
    public async Task AccountDeletion_RecordsBothApplications_UnderRequiredAuditScopeConstraint()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            await db.Ado.ExecuteCommandAsync("ALTER TABLE log_operation_entity ADD CONSTRAINT c411_required_scope CHECK (application_id > 0 AND source_module IS NOT NULL AND length(source_module) > 0 AND event_scope = 'Application') NOT VALID");
            const long deletedUser = 35511;
            await _fixture.Database.SeedBusinessUserAsync(deletedUser, "foundation-delete-target");
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, deletedUser, _fixture.MailRole);
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationB, deletedUser, _fixture.ReaderRole);
            var response = await _fixture.SendAsync(client, "/api/User/Delete", SuperAdministrator, new { Id = deletedUser }, true);
            Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            Assert.False(await db.Queryable<ApplicationMemberEntity>().AnyAsync(row => row.UserId == deletedUser));
            var rows = await db.Queryable<LogOperationEntity>().Where(row => row.SourceModule == "applicationMember" && row.Message.Contains("foundation-delete-target")).ToListAsync();
            Assert.Equal(new[] { _fixture.ApplicationA, _fixture.ApplicationB }.Order(), rows.Select(row => row.ApplicationId!.Value).Order());
            Assert.All(rows, row => Assert.Equal("Application", row.EventScope));
            var global = await db.Queryable<SystemLogOperationEntity>().Where(row => row.Message.Contains("foundation-delete-target")).SingleAsync();
            Assert.Equal("Global", global.EventScope);
            Assert.Null(global.ApplicationId);
            Assert.DoesNotContain("roleIds", global.Message);
        }
    }

    [SkippableFact]
    public async Task DatabaseAuditWriter_UsesTrustedObjectScope_ForSuperAdministratorEvents()
    {
        _fixture.EnsureAvailable();
        var marker = Guid.NewGuid().ToString("N");
        using (var writer = new DatabaseLoggingWriter(_fixture.App.Services.GetRequiredService<IServiceScopeFactory>()))
        {
            var claims = new[] { new { type = ClaimConst.UserId, value = SuperAdministrator.ToString() }, new { type = ClaimConst.AccountType, value = ((int)AccountTypeEnum.SuperAdmin).ToString() } };
            var appMonitor = JsonSerializer.Serialize(new { authorizedApplicationId = _fixture.ApplicationA, sourceModule = "gameMail", authorizationClaims = claims, actionName = marker, exception = new { message = marker } });
            var appMessage = new LogMessage { LogLevel = LogLevel.Error, Message = appMonitor };
            appMessage.Context["loggingMonitor"] = appMonitor;
            var globalMonitor = JsonSerializer.Serialize(new { authorizedPlatformAction = true, authorizationClaims = claims, actionName = marker, exception = new { message = marker } });
            var globalMessage = new LogMessage { LogLevel = LogLevel.Error, Message = globalMonitor };
            globalMessage.Context["loggingMonitor"] = globalMonitor;
            await writer.WriteAsync(new[] { appMessage, globalMessage }, true);
            var appRow = await _fixture.Database.Db.Queryable<LogExceptionEntity>().Where(row => row.Exception.Contains(marker)).SingleAsync();
            Assert.Equal(_fixture.ApplicationA, appRow.ApplicationId);
            Assert.Equal("gameMail", appRow.SourceModule);
            Assert.Equal("Application", appRow.EventScope);
            var globalRow = await _fixture.Database.Db.Queryable<SystemLogExceptionEntity>().Where(row => row.Exception.Contains(marker)).SingleAsync();
            Assert.Null(globalRow.ApplicationId);
            Assert.Equal("Global", globalRow.EventScope);
        }
    }

    private static long NextId()
    {
        return Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId();
    }

    [SkippableFact]
    public async Task AuditClear_RequiresSeparateClearAndSourceModulePermissions_WithoutDeletingRows()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            const long auditOnlyUser = 35512;
            const long viewer = 35513;
            const long viewButton = 89112;
            await _fixture.Database.SeedBusinessUserAsync(auditOnlyUser, "foundation-audit-only");
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, auditOnlyUser, _fixture.MutationRole);
            await _fixture.Database.SeedBusinessUserAsync(viewer, "foundation-audit-viewer");
            await _fixture.Database.SeedButtonAsync(viewButton, "foundation:audit-view");
            var viewRole = await _fixture.Database.SeedRoleAsync("FOUNDATION_AUDIT_VIEW", RoleUsageEnum.ApplicationTemplate, false, viewButton);
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, viewer, viewRole);
            await _fixture.Database.BindEndpointAsync("POST", "api/logoperation/page", viewButton);
            await _fixture.ReloadEndpointCatalogAsync();
            await db.Insertable(new LogOperationEntity { ApplicationId = _fixture.ApplicationA, SourceModule = "gameMail", EventScope = "Application", Message = "source-permission-proof" }).ExecuteCommandAsync();
            var before = await db.Queryable<LogOperationEntity>().Where(row => row.ApplicationId == _fixture.ApplicationA).CountAsync();
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/LogOperation/Clear", auditOnlyUser, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, "/api/LogOperation/Clear", viewer, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.Equal(before, await db.Queryable<LogOperationEntity>().Where(row => row.ApplicationId == _fixture.ApplicationA).CountAsync());
        }
    }

    private static T Fill<T>(T value)
    {
        foreach (var property in typeof(T).GetProperties())
        {
            if (property.PropertyType == typeof(string) && property.CanWrite && property.GetValue(value) == null)
            {
                property.SetValue(value, string.Empty);
            }
        }

        return value;
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture, IAsyncLifetime
    {
        public long StorageId { get; private set; }
        public long MutationRole { get; private set; }
        private string? _filesPath;

        public Fixture() : base("c411_foundation")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<IObjectStorageAdapterFactory, DefaultObjectStorageAdapterFactory>();
            services.AddSingleton<ISchedulerFactory, ProjectSchedulerFactory>();
            services.AddHttpClient();
            services.AddEventBus();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IJobPersistence, DbJobPersistence>());
        }

        public new async Task InitializeAsync()
        {
            await base.InitializeAsync();
            EnsureAvailable();
            var db = Database.Db;
            db.CodeFirst.InitTables(typeof(GameAppOpenAccessEntity), typeof(GameTimeJobEntity), typeof(GameMailEntity), typeof(FileEntity), typeof(ObjectStorageConfigEntity),
                typeof(SystemJobDetailEntity), typeof(SystemJobTriggerEntity), typeof(SystemJobClusterEntity), typeof(LogDiffEntity), typeof(LogExceptionEntity), typeof(LogVisitEntity),
                typeof(SystemLogDiffEntity), typeof(SystemLogExceptionEntity), typeof(SystemLogVisitEntity));
            var environment = App.Services.GetRequiredService<IWebHostEnvironment>();
            _filesPath = Path.Combine(Path.GetTempPath(), "c411_foundation_files_" + Guid.NewGuid().ToString("N"));
            environment.WebRootPath = _filesPath;
            Directory.CreateDirectory(environment.WebRootPath);
            LocalObjectStorageAdapter.Configure(environment);
            var storage = new ObjectStorageConfigEntity { Provider = "local", ConfigJson = "{}", PathTemplate = "c411", IsEnabled = true, IsDeleted = false, EnableMd5 = true };
            await db.Insertable(storage).ExecuteCommandAsync();
            StorageId = storage.Id;
            const long mutationButton = 89111;
            await Database.SeedButtonAsync(mutationButton, "foundation:mutation");
            var role = await Database.SeedRoleAsync("FOUNDATION_MUTATION", RoleUsageEnum.ApplicationTemplate, false, mutationButton);
            MutationRole = role;
            await Database.SeedMembershipAsync(ApplicationA, Member, role);
            foreach (var action in new[] { "add", "update", "delete", "enable", "disable", "revoke", "refresh" })
            {
                await Database.BindEndpointAsync("POST", ("api/gameAppOpenAccess/" + action).ToLowerInvariant(), mutationButton);
            }

            foreach (var action in new[] { "add", "update", "delete" })
            {
                await Database.BindEndpointAsync("POST", ("api/gameTimeJob/" + action).ToLowerInvariant(), mutationButton);
            }

            foreach (var service in new[] { "logDiff", "logException", "logOperation", "logVisit" })
            {
                await Database.BindEndpointAsync("POST", ("api/" + service + "/clear").ToLowerInvariant(), mutationButton);
            }

            foreach (var action in new[] { "uploadFile", "uploadFiles", "uploadFileFromBase64", "update", "delete" })
            {
                await Database.BindEndpointAsync("POST", ("api/file/" + action).ToLowerInvariant(), mutationButton);
            }

            foreach (var action in new[] { "addJobDetail", "updateJobDetail", "deleteJobDetail", "addJobTrigger", "updateJobTrigger", "deleteJobTrigger", "pauseAllJob", "startAllJob", "pauseJob", "startJob", "runJob", "pauseTrigger", "startTrigger" })
            {
                await Database.BindEndpointAsync("POST", ("api/systemJob/" + action).ToLowerInvariant(), mutationButton);
            }

            await Database.BindEndpointAsync("POST", "api/gamemail/send", MailButton);
            await Database.BindEndpointAsync("POST", "api/gamemail/page", MailButton);
            await ReloadEndpointCatalogAsync();
        }

        public new async Task DisposeAsync()
        {
            try
            {
                await base.DisposeAsync();
            }
            finally
            {
                if (_filesPath != null && Directory.Exists(_filesPath))
                {
                    Directory.Delete(_filesPath, true);
                }
            }
        }

        public async Task<GameAppOpenAccessEntity> CredentialAsync(long applicationId)
        {
            var entity = Fill(new GameAppOpenAccessEntity { ApplicationId = applicationId, BindUserId = Member, AccessKey = Guid.NewGuid().ToString("N"), AccessSecret = "stored", Scenario = "test", Purpose = "test", SubjectName = "before", ScopesJson = "[\"package-report\"]", IsEnabled = true, IsDeleted = false });
            await Database.Db.Insertable(entity).ExecuteCommandAsync();
            return entity;
        }

        public async Task<GameMailEntity> MailAsync(long applicationId)
        {
            var entity = Fill(new GameMailEntity { ApplicationId = applicationId, IsEnabled = true, IsDeleted = false });
            await Database.Db.Insertable(entity).ExecuteCommandAsync();
            return entity;
        }

        public async Task<HttpResponseMessage> UploadAsync(HttpClient client, string action, long userId, long? applicationId, string fileScope = "Application", bool superAdministrator = false)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/file/" + action + "?fileScope=" + fileScope);
            if (userId > 0)
            {
                request.Headers.Add(TestAuthenticationHandler.UserHeader, userId.ToString());
            }

            if (superAdministrator)
            {
                request.Headers.Add(TestAuthenticationHandler.SuperAdministratorHeader, "1");
            }

            if (applicationId.HasValue)
            {
                request.Headers.Add(ApplicationAuthorizationService.ApplicationIdHeaderName, applicationId.Value.ToString());
            }

            if (action.EndsWith("FromBase64", StringComparison.Ordinal))
            {
                request.Content = JsonContent.Create(new { FileDataBase64 = "aGVsbG8=", FileName = "proof.txt", ContentType = "text/plain" });
            }
            else
            {
                var form = new MultipartFormDataContent();
                var bytes = new ByteArrayContent(global::System.Text.Encoding.UTF8.GetBytes("hello"));
                bytes.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
                form.Add(bytes, action.EndsWith("Files", StringComparison.Ordinal) ? "files" : "file", action == "uploadSignature" ? "proof.png" : "proof.txt");
                request.Content = form;
            }

            return await client.SendAsync(request);
        }
    }
}