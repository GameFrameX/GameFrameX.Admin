using GameFrameX.Application.Platform.Job.Dto;
using GameFrameX.Application.Platform.TimeJob.GameTimeJob.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Service.Cache.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using GameFrameX.Core.Job;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Logging;

/// <summary>独占 PostgreSQL 与正式 MVC 目录证明审计、文件和任务读取范围及来源动作。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationAuditReadPostgresTests : IClassFixture<ApplicationAuditReadPostgresTests.Fixture>
{
    private readonly Fixture _fixture;

    public ApplicationAuditReadPostgresTests(Fixture fixture)
    {
        _fixture = fixture;
    }

    [SkippableFact]
    public async Task AuthenticatedSuccessHeader_ChangesAfterOnlyOneGrantIsRemoved()
    {
        using (var scope = _fixture.App.Services.CreateScope())
        {
            var db = _fixture.Database.Db;
            var route = "api/file/page";
            var role = _fixture.MailAuditorRole;
            var actor = Fixture.MailAuditor;

            async Task<string> Version()
            {
                ReadServiceTestAuthorization.Enter(route, actor, _fixture.ApplicationA);
                var accessor = new Microsoft.AspNetCore.Http.HttpContextAccessor();
                var context = accessor.HttpContext!;
                context.RequestServices = scope.ServiceProvider;
                try
                {
                    var middleware = new GameFrameX.Core.Service.Application.ApplicationAuthorizationVersionMiddleware(http => Task.CompletedTask);
                    await middleware.InvokeAsync(context);
                    Assert.Equal(200, context.Response.StatusCode);
                    return context.Response.Headers[Service.Application.ApplicationAuthorizationVersionMiddleware.HeaderName].Single()!;
                }
                finally
                {
                    accessor.HttpContext = null;
                }
            }

            var initial = await Version();
            Assert.Matches("^[A-F0-9]{64}$", initial);
            Assert.Equal(initial, await Version());
            var current = await db.Queryable<RoleMenuEntity>().SingleAsync(row => row.RoleId == role && row.MenuId == MailButton);
            await db.Deleteable<RoleMenuEntity>().Where(row => row.Id == current.Id).ExecuteCommandAsync();
            string revoked;
            try
            {
                revoked = await Version();
                Assert.NotEqual(initial, revoked);
            }
            finally
            {
                await db.Insertable(current).ExecuteCommandAsync();
            }

            var restored = await Version();
            Assert.NotEqual(revoked, restored);
            Assert.Equal(initial, restored);
            Assert.True(await db.Queryable<RoleMenuEntity>().AnyAsync(row => row.Id == current.Id));
            await db.Ado.BeginTranAsync();
            try
            {
                await db.Deleteable<RoleMenuEntity>().Where(row => row.Id == current.Id).ExecuteCommandAsync();
            }
            finally
            {
                await db.Ado.RollbackTranAsync();
            }

            Assert.Equal(restored, await Version());
        }
    }

    [SkippableTheory]
    [InlineData("logOperation")]
    [InlineData("logException")]
    [InlineData("logVisit")]
    [InlineData("logDiff")]
    public async Task AuditPage_CountSearchAndExport_UseObjectScopeAndSourceRead(string controller)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var table = controller switch { "logOperation" => "log_operation_entity", "logException" => "log_exception_entity", "logVisit" => "log_visit_entity", _ => "log_diff_entity" };
            var idA = NextId();
            var idB = NextId();
            var idUnknown = NextId();
            var idRestricted = NextId();
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {table} (id, application_id, source_module, event_scope, created_time, is_deleted) VALUES (@a, @appA, 'gameMail', 'Application', 1797100000, false), (@b, @appB, 'gameMail', 'Application', 1797100000, false), (@r, @appA, 'gamePlayerOrder', 'Application', 1797100000, false)",
                new { a = idA, b = idB, r = idRestricted, appA = _fixture.ApplicationA, appB = _fixture.ApplicationB });
            await db.Ado.ExecuteCommandAsync($"INSERT INTO system_{table} (id, event_scope, created_time, is_deleted) VALUES (@id, 'Unknown', 1797100000, false)", new { id = idUnknown });
            var body = new { Page = 1, PageSize = 100 };
            var response = await _fixture.SendAsync(client, $"/api/{controller}/page", Fixture.MailAuditor, body, applicationId: _fixture.ApplicationA);
            var data = await DataAsync(response);
            var ids = data.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Select(row => row.GetProperty(nameof(EntityBase.Id)).GetInt64()).ToArray();
            Assert.Contains(idA, ids);
            Assert.DoesNotContain(idB, ids);
            Assert.DoesNotContain(idUnknown, ids);
            Assert.DoesNotContain(idRestricted, ids);
            Assert.Equal(ids.Length, data.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            var empty = await DataAsync(await _fixture.SendAsync(client, $"/api/{controller}/page", Fixture.AuditOnly, body, applicationId: _fixture.ApplicationA));
            Assert.Empty(empty.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray());
            Assert.Equal(0, empty.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, $"/api/{controller}/page", Outsider, body, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, $"/api/{controller}/page", SuperAdministrator, body, true, _fixture.ApplicationA)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, $"/api/{controller}/page", Fixture.MailAuditor, body, applicationId: _fixture.ApplicationB)).StatusCode);
            if (controller is "logOperation" or "logException")
            {
                var export = await _fixture.SendAsync(client, $"/api/{controller}/export", Fixture.MailAuditor, applicationId: _fixture.ApplicationA);
                Assert.Equal(HttpStatusCode.OK, export.StatusCode);
                Assert.NotEmpty(await export.Content.ReadAsByteArrayAsync());
                if (export.Headers.TryGetValues(GameFrameX.Core.Export.ExportFilePersistence.ExportFileIdHeader, out var exportIds)
                    && long.TryParse(exportIds.SingleOrDefault(), out var persistedFileId))
                {
                    await db.Deleteable<FileEntity>().Where(row => row.Id == persistedFileId).ExecuteCommandAsync();
                }

                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, $"/api/{controller}/export", Fixture.AuditOnly, applicationId: _fixture.ApplicationA)).StatusCode);
            }
        }
    }

    [SkippableTheory]
    [InlineData("logOperation", "log_operation_entity")]
    [InlineData("logException", "log_exception_entity")]
    public async Task StoredAuditWorkbook_RequiresOriginalActorAndEverySource(string module, string table)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var app = _fixture.ApplicationA;
            var root = Path.Combine(Path.GetTempPath(), "u15-audit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            await using (var storage = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = root }).Build())
            {
                GameFrameX.ObjectStorage.Local.LocalObjectStorageAdapter.Configure(storage.Environment);
                db.CodeFirst.InitTables<GameFrameX.Entity.Business.ObjectStorage.ObjectStorageConfigEntity>();
                long fileId = 0;
                long originalId = 0;
                var second = NextId();
                var owner = Fixture.MailAuditor;
                long? removedGrant = null;
                try
                {
                    var grant = await db.Queryable<RoleMenuEntity>().SingleAsync(row => row.RoleId == _fixture.MailAuditorRole && row.MenuId == MailButton);
                    await _fixture.Database.SeedBusinessUserAsync(second, "peer-" + second);
                    await _fixture.Database.SeedMembershipAsync(app, second, _fixture.MailAuditorRole);
                    await _fixture.Database.SeedMembershipAsync(app, SuperAdministrator, _fixture.MailAuditorRole);
                    await db.Ado.ExecuteCommandAsync($"INSERT INTO {table} (id,application_id,source_module,event_scope,created_time,is_deleted) VALUES (@id,@app,'gameMail','Application',1797100000,false),(@other,@app,'logOperation','Application',1797100000,false)",
                        new { id = NextId(), other = NextId(), app });
                    using (var exported = await _fixture.SendAsync(client, $"/api/{module}/export", owner, applicationId: app))
                    {
                        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
                        fileId = long.Parse(exported.Headers.GetValues(GameFrameX.Core.Export.ExportFilePersistence.ExportFileIdHeader).Single());
                        originalId = fileId;
                        var bytes = await exported.Content.ReadAsByteArrayAsync();
                        var workbook = await db.Queryable<FileEntity>().InSingleAsync(fileId);
                        Assert.Equal(owner, workbook.OwnerUserId);
                        Assert.False(workbook.AuditSuperAdmin);
                        Assert.Contains("gameMail", workbook.AuditSources!.Split(','));
                        Assert.Contains("logOperation", workbook.AuditSources.Split(','));

                        async Task Verify(long actor, bool visible, bool super = false)
                        {
                            var page = await DataAsync(await _fixture.SendAsync(client, "/api/File/Page", actor, new { page = 1, pageSize = 100, fileName = workbook.FileName }, super, app));
                            Assert.Equal(visible, page.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Any(row => row.GetProperty(nameof(EntityBase.Id)).GetInt64() == fileId));
                            using (var download = await _fixture.SendAsync(client, "/api/File/DownloadFile", actor, new { id = fileId }, super, app))
                            {
                                using (var exportDownload = await _fixture.SendAsync(client, HttpMethod.Get, $"/api/File/ExportDownload?id={fileId}", actor, superAdministrator: super, applicationId: app))
                                {
                                    foreach (var result in new[] { download, exportDownload })
                                    {
                                        Assert.Equal(visible ? HttpStatusCode.OK : HttpStatusCode.Forbidden, result.StatusCode);
                                        var payload = await result.Content.ReadAsByteArrayAsync();
                                        if (visible)
                                        {
                                            Assert.Equal(bytes, payload);
                                        }
                                        else
                                        {
                                            Assert.Null(result.Content.Headers.ContentDisposition);
                                            Assert.False(payload.AsSpan().StartsWith(new byte[] { 0x50, 0x4b }));
                                        }
                                    }
                                }
                            }
                        }

                        await Verify(owner, true);
                        await Verify(second, false);
                        // 只撤同应用另一操作者的邮件来源，保留日志导出和两个文件读取动作。
                        var peerGrants = await db.Queryable<RoleMenuEntity>()
                            .Where(row => row.RoleId == _fixture.MailAuditorRole && row.MenuId != MailButton)
                            .Select(row => row.MenuId).ToListAsync();
                        var peerRole = await _fixture.Database.SeedRoleAsync("AUDIT_PEER_" + second, RoleUsageEnum.ApplicationTemplate, false, peerGrants.ToArray());
                        await db.Updateable<ApplicationMemberEntity>().SetColumns(row => row.RoleId == peerRole)
                            .Where(row => row.ApplicationId == app && row.UserId == second).ExecuteCommandAsync();
                        await Verify(second, false);
                        await Verify(SuperAdministrator, false, true);
                        await db.Deleteable<RoleMenuEntity>().Where(row => row.Id == grant.Id).ExecuteCommandAsync();
                        removedGrant = grant.Id;
                        await Verify(owner, false);
                        await db.Insertable(grant).ExecuteCommandAsync();
                        removedGrant = null;
                        await Verify(owner, true);
                        await db.Updateable<FileEntity>().SetColumns(row => row.AuditSources == null).Where(row => row.Id == fileId).ExecuteCommandAsync();
                        await Verify(owner, false);
                        using (var privileged = await _fixture.SendAsync(client, $"/api/{module}/export", SuperAdministrator, superAdministrator: true, applicationId: app))
                        {
                            Assert.Equal(HttpStatusCode.OK, privileged.StatusCode);
                            fileId = long.Parse(privileged.Headers.GetValues(GameFrameX.Core.Export.ExportFilePersistence.ExportFileIdHeader).Single());
                            workbook = await db.Queryable<FileEntity>().InSingleAsync(fileId);
                            bytes = await privileged.Content.ReadAsByteArrayAsync();
                            Assert.True(workbook.AuditSuperAdmin);
                            await Verify(SuperAdministrator, true, true);
                            await Verify(owner, false);
                        }
                    }
                }
                finally
                {
                    if (removedGrant.HasValue)
                    {
                        await db.Insertable(new RoleMenuEntity { Id = removedGrant.Value, RoleId = _fixture.MailAuditorRole, MenuId = MailButton }).ExecuteCommandAsync();
                    }

                    await db.Deleteable<FileEntity>().Where(row => row.Id == fileId || row.Id == originalId).ExecuteCommandAsync();
                    await db.Deleteable<ApplicationMemberEntity>().Where(row => row.ApplicationId == app
                                                                                && (row.UserId == second || (row.UserId == SuperAdministrator && row.RoleId == _fixture.MailAuditorRole))).ExecuteCommandAsync();
                    Directory.Delete(root, true);
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("Operation", "operation")]
    [InlineData("Exception", "exception")]
    [InlineData("Visit", "visit")]
    [InlineData("Diff", "diff")]
    public async Task GlobalAudit_UsesExplicitPlatformPermission_AndCannotSwitchIntoApplications(string kind, string tableKind)
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var globalId = NextId();
            var unknownId = NextId();
            var applicationId = NextId();
            var table = $"system_log_{tableKind}_entity";
            var appTable = $"log_{tableKind}_entity";
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {table}(id,event_scope,created_time,is_deleted) VALUES(@globalId,'Global',1797100000,false),(@unknownId,'Unknown',1797100000,false)", new { globalId, unknownId });
            await db.Ado.ExecuteCommandAsync($"INSERT INTO {appTable}(id,event_scope,application_id,source_module,created_time,is_deleted) VALUES(@id,'Application',@application,'gameMail',1797100000,false)", new { id = applicationId, application = _fixture.ApplicationB });
            var route = $"/api/globalLog{kind}/";
            var data = await DataAsync(await _fixture.SendAsync(client, route + "page", PlatformOperator, new { Page = 1, PageSize = 100, ApplicationId = _fixture.ApplicationB }, applicationId: _fixture.ApplicationB));
            var ids = data.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Select(row => row.GetProperty(nameof(EntityBase.Id)).GetInt64()).ToArray();
            Assert.Contains(globalId, ids);
            Assert.DoesNotContain(unknownId, ids);
            Assert.DoesNotContain(applicationId, ids);
            Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, route + "page", Fixture.MailAuditor)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, $"/api/log{kind}/page", PlatformOperator, applicationId: _fixture.ApplicationB)).StatusCode);
            if (kind is "Operation" or "Exception")
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await _fixture.SendAsync(client, route + "export", PlatformOperator)).StatusCode);
                var exported = await _fixture.SendAsync(client, route + "export", SuperAdministrator, superAdministrator: true);
                Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
                Assert.NotEmpty(await exported.Content.ReadAsByteArrayAsync());
            }

            Assert.Equal(HttpStatusCode.OK, (await _fixture.SendAsync(client, route + "clear", SuperAdministrator, superAdministrator: true)).StatusCode);
            Assert.Equal(1, await db.Ado.GetIntAsync($"SELECT count(*) FROM {table} WHERE id=@id", new { id = unknownId }));
            Assert.Equal(1, await db.Ado.GetIntAsync($"SELECT count(*) FROM {appTable} WHERE id=@id", new { id = applicationId }));
        }
    }

    [SkippableFact]
    public async Task FileListAndDownload_CheckScopeAndLiveSourceGrants_BeforeStorage()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var files = new[]
            {
                new FileEntity { FileScope = "Application", ApplicationId = _fixture.ApplicationA, SourceModule = "gameMail", FileName = "mail-visible", Url = "private-a" },
                new FileEntity { FileScope = "Application", ApplicationId = _fixture.ApplicationA, SourceModule = "gamePlayerOrder", FileName = "order-hidden", Url = "private-order" },
                new FileEntity { FileScope = "Application", ApplicationId = _fixture.ApplicationB, SourceModule = "gameMail", FileName = "other-hidden", Url = "private-b" },
                new FileEntity { FileScope = "Unknown", SourceModule = "file", FileName = "unknown-hidden", Url = "private-unknown" },
                new FileEntity { FileScope = "Platform", SourceModule = "file", FileName = "platform-visible", Url = "private-platform" }
            };
            await db.Insertable(files).ExecuteCommandAsync();
            var data = await DataAsync(await _fixture.SendAsync(client, "/api/File/Page", Fixture.MailAuditor, new { Page = 1, PageSize = 100 }, applicationId: _fixture.ApplicationA));
            var ids = data.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Select(row => row.GetProperty(nameof(EntityBase.Id)).GetInt64()).ToArray();
            Assert.Equal(new[] { files[0].Id }, ids);
            foreach (var file in files.Skip(1))
            {
                var byId = await _fixture.SendAsync(client, "/api/File/DownloadFile", Fixture.MailAuditor, new { Id = file.Id }, applicationId: _fixture.ApplicationA);
                var byUrl = await _fixture.SendAsync(client, "/api/File/DownloadFile", Fixture.MailAuditor, new { Url = file.Url }, applicationId: _fixture.ApplicationA);
                Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, byUrl.StatusCode);
            }

            var forbiddenExport = await _fixture.SendAsync(client, "/api/File/DownloadFile", Fixture.MailAuditor, new { Id = files[0].Id }, applicationId: _fixture.ApplicationA);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenExport.StatusCode);
            var absent = await _fixture.SendAsync(client, "/api/File/DownloadFile", Fixture.MailAuditor, new { Id = long.MaxValue }, applicationId: _fixture.ApplicationA);
            Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
            var global = await DataAsync(await _fixture.SendAsync(client, "/api/File/PlatformPage", SuperAdministrator, new { Page = 1, PageSize = 100 }, true));
            Assert.Equal(new[] { files[4].Id }, global.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Select(row => row.GetProperty(nameof(EntityBase.Id)).GetInt64()));
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "/api/File/PlatformDownload", SuperAdministrator, new { Id = files[0].Id }, true)).StatusCode);
            await _fixture.Database.RevokeMembershipAsync(_fixture.ApplicationA, Fixture.MailAuditor);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "/api/File/DownloadFile", Fixture.MailAuditor, new { Id = files[0].Id }, applicationId: _fixture.ApplicationA)).StatusCode);
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, Fixture.MailAuditor, _fixture.MailAuditorRole);
        }
    }

    [SkippableFact]
    public async Task JobListsAndTriggers_FilterBeforeCount_AndRejectUnknownOrCrossParent()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var a = new SystemJobDetailEntity { JobId = "read-a", JobScope = "Application", ApplicationId = _fixture.ApplicationA };
            var b = new SystemJobDetailEntity { JobId = "read-b", JobScope = "Application", ApplicationId = _fixture.ApplicationB };
            var platform = new SystemJobDetailEntity { JobId = "read-platform", JobScope = "Platform" };
            var unknown = new SystemJobDetailEntity { JobId = "read-unknown", JobScope = "Unknown" };
            await db.Insertable(new[] { a, b, platform, unknown }).ExecuteCommandAsync();
            var triggers = new[]
            {
                new SystemJobTriggerEntity { JobId = a.JobId, TriggerId = "read-trigger-a" },
                new SystemJobTriggerEntity { JobId = b.JobId, TriggerId = "read-trigger-b" },
                new SystemJobTriggerEntity { JobId = "read-orphan", TriggerId = "read-trigger-forged" },
                new SystemJobTriggerEntity { JobId = platform.JobId, TriggerId = "read-trigger-platform" }
            };
            await db.Insertable(triggers).ExecuteCommandAsync();
            var data = await DataAsync(await _fixture.SendAsync(client, "/api/SystemJob/PageJobDetail", OperatorA, new { Page = 1, PageSize = 100 }, applicationId: _fixture.ApplicationA));
            Assert.Equal(1, data.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Equal("read-a", data.GetProperty(nameof(SqlSugarPagedList<object>.Items))[0].GetProperty(nameof(JobResponse.JobDetail)).GetProperty(nameof(SystemJobDetailEntity.JobId)).GetString());
            var triggerData = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemJob/JobTriggerList", OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Equal(new[] { "read-trigger-a" }, triggerData.EnumerateArray().Select(row => row.GetProperty(nameof(SystemJobTriggerResponse.TriggerId)).GetString()));
            var platformData = await DataAsync(await _fixture.SendAsync(client, "/api/GlobalSystemJob/Page", SuperAdministrator, new { Page = 1, PageSize = 100 }, true));
            Assert.Equal(1, platformData.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Equal("read-platform", platformData.GetProperty(nameof(SqlSugarPagedList<object>.Items))[0].GetProperty(nameof(JobResponse.JobDetail)).GetProperty(nameof(SystemJobDetailEntity.JobId)).GetString());
        }
    }

    [SkippableFact]
    public async Task AuthorizedFileDownload_ServesBytes_ThenRevocationAndStaticUrlCannotReuseThem()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            var root = Path.Combine(Path.GetTempPath(), "c412-private-files-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = root });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<ISqlSugarClient>(db);
            await using (var staticApp = builder.Build())
            {
                Service.File.ManagedFileStaticAccess.UseManagedFileStaticAccess(staticApp);
                StaticFileExtensions.UseStaticFiles(staticApp);
                GameFrameX.ObjectStorage.Local.LocalObjectStorageAdapter.Configure(staticApp.Environment);
                var file = new FileEntity { ApplicationId = _fixture.ApplicationA, FileScope = "Application", SourceModule = "file", FileName = "private-download", Suffix = ".txt", FilePath = "protected", Provider = "local" };
                var platform = new FileEntity { FileScope = "Platform", SourceModule = "file", FileName = "platform", Suffix = ".txt", FilePath = "protected", Provider = "local" };
                await db.Insertable(new[] { file, platform }).ExecuteCommandAsync();
                Directory.CreateDirectory(Path.Combine(root, "protected"));
                foreach (var row in new[] { file, platform })
                {
                    row.Url = $"/protected/{row.Id}.txt";
                    await db.Updateable(row).ExecuteCommandAsync();
                    await File.WriteAllTextAsync(root + row.Url, row.Id == file.Id ? "authorized-file-bytes" : "platform-file-bytes");
                }

                var membershipRevoked = false;
                await staticApp.StartAsync();
                try
                {
                    using (var staticClient = new HttpClient { BaseAddress = new Uri(staticApp.Urls.Single()) })
                    {
                        Assert.Equal(HttpStatusCode.NotFound, (await staticClient.GetAsync(file.Url)).StatusCode);
                        Assert.Equal(HttpStatusCode.NotFound, (await staticClient.GetAsync(platform.Url)).StatusCode);
                        var platformDownload = await _fixture.SendAsync(client, "/api/File/PlatformDownload", SuperAdministrator, new { Id = platform.Id }, true);
                        Assert.Equal(HttpStatusCode.OK, platformDownload.StatusCode);
                        Assert.Equal("platform-file-bytes", await platformDownload.Content.ReadAsStringAsync());
                        var positive = await _fixture.SendAsync(client, "/api/File/DownloadFile", OperatorA, new { Id = file.Id }, applicationId: _fixture.ApplicationA);
                        Assert.Equal(HttpStatusCode.OK, positive.StatusCode);
                        Assert.Equal("authorized-file-bytes", await positive.Content.ReadAsStringAsync());
                        var positiveUrl = await _fixture.SendAsync(client, "/api/File/DownloadFile", OperatorA, new { Url = file.Url }, applicationId: _fixture.ApplicationA);
                        Assert.Equal("authorized-file-bytes", await positiveUrl.Content.ReadAsStringAsync());
                        await _fixture.Database.RevokeMembershipAsync(_fixture.ApplicationA, OperatorA);
                        membershipRevoked = true;
                        Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "/api/File/DownloadFile", OperatorA, new { Id = file.Id }, applicationId: _fixture.ApplicationA)).StatusCode);
                        Assert.Equal(HttpStatusCode.NotFound, (await staticClient.GetAsync(file.Url)).StatusCode);
                    }
                }
                finally
                {
                    if (membershipRevoked)
                    {
                        await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, OperatorA, await _fixture.AdministratorTemplateIdAsync());
                    }

                    await db.Deleteable<FileEntity>().Where(row => row.Id == file.Id || row.Id == platform.Id).ExecuteCommandAsync();
                    await staticApp.StopAsync();
                    Directory.Delete(root, true);
                }
            }
        }
    }

    [SkippableFact]
    public async Task CacheManagement_SeparatesNamespacesAndSources_AndCannotDeleteOtherApplication()
    {
        using (var client = _fixture.CreateClient())
        {
            var cache = _fixture.App.Services.GetRequiredService<GameFrameX.Core.Service.Cache.SystemCacheService>();
            var a = $"cache:app:{_fixture.ApplicationA}:gameMail:visible";
            var b = $"cache:app:{_fixture.ApplicationB}:gameMail:hidden";
            var restricted = $"cache:app:{_fixture.ApplicationA}:gamePlayerOrder:hidden";
            var platform = "cache:platform:diagnostic:test";
            cache.Set(a, "a");
            cache.Set(b, "b");
            cache.Set(restricted, "restricted");
            cache.Set(platform, "platform");
            cache.Set("legacy-private", "secret");
            var data = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemCache/KeyList", OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Contains(a, data.EnumerateArray().Select(row => row.GetString()));
            Assert.DoesNotContain(b, data.EnumerateArray().Select(row => row.GetString()));
            Assert.DoesNotContain(platform, data.EnumerateArray().Select(row => row.GetString()));
            Assert.DoesNotContain("legacy-private", data.EnumerateArray().Select(row => row.GetString()));
            var value = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemCache/Value/" + Uri.EscapeDataString(a), OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Equal("a", value.GetProperty(nameof(CacheEntryResponse.Value)).GetString());
            var routeValue = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemCache/Value/" + Uri.EscapeDataString(a) + "?key=" + Uri.EscapeDataString(b), OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Equal("a", routeValue.GetProperty(nameof(CacheEntryResponse.Value)).GetString());
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemCache/Value/" + Uri.EscapeDataString(b), OperatorA, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, "/api/SystemCache/Delete?key=" + Uri.EscapeDataString(b), OperatorA, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.True(cache.ExistKey(b));
            var global = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/GlobalCache/KeyList", SuperAdministrator, superAdministrator: true));
            Assert.Equal(new[] { platform }, global.EnumerateArray().Select(row => row.GetString()));
            var globalValue = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/GlobalCache/Value/" + Uri.EscapeDataString(platform), SuperAdministrator, superAdministrator: true));
            Assert.Equal("platform", globalValue.GetProperty(nameof(CacheEntryResponse.Value)).GetString());
            var globalPrefix = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/GlobalCache/KeysByPrefixKey/" + Uri.EscapeDataString("cache:platform:diagnostic:"), SuperAdministrator, superAdministrator: true));
            Assert.Equal(new[] { platform }, globalPrefix.EnumerateArray().Select(row => row.GetString()));
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, "/api/GlobalCache/Value/" + Uri.EscapeDataString(a), SuperAdministrator, superAdministrator: true)).StatusCode);
            var deleted = await _fixture.SendAsync(client, "/api/SystemCache/Delete?key=" + Uri.EscapeDataString(a), OperatorA, applicationId: _fixture.ApplicationA);
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
            Assert.False(cache.ExistKey(a));
            Assert.True(cache.ExistKey(b));
            var prefixed = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/SystemCache/KeysByPrefixKey/" + Uri.EscapeDataString($"cache:app:{_fixture.ApplicationA}:"), OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Contains(restricted, prefixed.EnumerateArray().Select(row => row.GetString()));
            var prefixDeleted = await _fixture.SendAsync(client, "/api/SystemCache/DeleteByPreKey?prefixKey=" + Uri.EscapeDataString($"cache:app:{_fixture.ApplicationA}:"), OperatorA, applicationId: _fixture.ApplicationA);
            Assert.Equal(HttpStatusCode.OK, prefixDeleted.StatusCode);
            Assert.False(cache.ExistKey(restricted));
            Assert.True(cache.ExistKey(b));
        }
    }


    [SkippableFact]
    public async Task CredentialsAndTimeJobs_KeepApplicationCountsDetailsAndSelectors()
    {
        using (var client = _fixture.CreateClient())
        {
            var db = _fixture.Database.Db;
            db.CodeFirst.InitTables(typeof(GameFrameX.Entity.Business.Game.App.GameAppOpenAccessEntity), typeof(GameFrameX.Entity.Business.Game.GameTimeJobEntity));
            foreach (var applicationId in new[] { _fixture.ApplicationA, _fixture.ApplicationB })
            {
                var credential = new GameFrameX.Entity.Business.Game.App.GameAppOpenAccessEntity { ApplicationId = applicationId, AccessKey = Guid.NewGuid().ToString("N"), AccessSecret = "stored-not-visible", SubjectName = applicationId == _fixture.ApplicationA ? "credential-a" : "credential-b" };
                foreach (var property in credential.GetType().GetProperties())
                {
                    if (property.PropertyType == typeof(string) && property.CanWrite && property.GetValue(credential) == null)
                    {
                        property.SetValue(credential, string.Empty);
                    }
                }

                await db.Insertable(credential).ExecuteCommandAsync();
            }

            var credentials = await DataAsync(await _fixture.SendAsync(client, "/api/GameAppOpenAccess/Page", OperatorA, new { Page = 1, PageSize = 100 }, applicationId: _fixture.ApplicationA));
            Assert.Equal(1, credentials.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.Contains("credential-a", credentials.ToString());
            Assert.DoesNotContain("credential-b", credentials.ToString());
            Assert.DoesNotContain("stored-not-visible", credentials.ToString());
            var tasks = new[]
            {
                new GameFrameX.Entity.Business.Game.GameTimeJobEntity { ApplicationId = _fixture.ApplicationA, Source = "Manual", Name = "job-a-one", Cron = "0 0 0 * * ?" },
                new GameFrameX.Entity.Business.Game.GameTimeJobEntity { ApplicationId = _fixture.ApplicationA, Source = "Manual", Name = "job-a-two", Cron = "0 0 0 * * ?" },
                new GameFrameX.Entity.Business.Game.GameTimeJobEntity { ApplicationId = _fixture.ApplicationB, Source = "Manual", Name = "job-b-hidden", Cron = "0 0 0 * * ?" }
            };
            await db.Insertable(tasks).ExecuteCommandAsync();
            var first = await DataAsync(await _fixture.SendAsync(client, "/api/GameTimeJob/Page", OperatorA, new { Page = 1, PageSize = 1 }, applicationId: _fixture.ApplicationA));
            var second = await DataAsync(await _fixture.SendAsync(client, "/api/GameTimeJob/Page", OperatorA, new { Page = 2, PageSize = 1 }, applicationId: _fixture.ApplicationA));
            Assert.Equal(2, first.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
            Assert.NotEqual(first.GetProperty(nameof(SqlSugarPagedList<object>.Items))[0].GetProperty(nameof(EntityBase.Id)).GetInt64(), second.GetProperty(nameof(SqlSugarPagedList<object>.Items))[0].GetProperty(nameof(EntityBase.Id)).GetInt64());
            foreach (var action in new[] { "select", "selectString" })
            {
                var rows = await DataAsync(await _fixture.SendAsync(client, "/api/gameTimeJob/" + action, OperatorA, new { PageSize = 100 }, applicationId: _fixture.ApplicationA));
                Assert.Equal(new[] { "job-a-one", "job-a-two" }, rows.EnumerateArray().Select(row => row.GetProperty(nameof(BaseSelectPageResponse.Value)).GetString()).Order());
            }

            var detail = await DataAsync(await _fixture.SendAsync(client, HttpMethod.Get, "/api/GameTimeJob/Detail?id=" + tasks[0].Id, OperatorA, applicationId: _fixture.ApplicationA));
            Assert.Equal("job-a-one", detail.GetProperty(nameof(GameTimeJobResponse.Name)).GetString());
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, "/api/GameTimeJob/Detail?id=" + tasks[2].Id, OperatorA, applicationId: _fixture.ApplicationA)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _fixture.SendAsync(client, HttpMethod.Get, "/api/GameTimeJob/Detail?id=" + long.MaxValue, OperatorA, applicationId: _fixture.ApplicationA)).StatusCode);
        }
    }

    [SkippableFact]
    public async Task OnlineSampling_PersistsSeparateApplicationBuckets_WithoutExternalRequests()
    {
        _fixture.EnsureAvailable();
        var job = new GameFrameX.Application.Platform.Job.GameHomeOnlineSampleJob(
            _fixture.App.Services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<GameFrameX.Application.Platform.Job.GameHomeOnlineSampleJob>.Instance);
        await job.ExecuteAsync(null!, CancellationToken.None);
        var rows = await _fixture.Database.Db.Queryable<GameFrameX.Entity.Business.Game.GameHomeOnlineSampleEntity>().ToListAsync();
        Assert.Contains(rows, row => row.ApplicationId == _fixture.ApplicationA && row.OnlineCount == 0);
        Assert.Contains(rows, row => row.ApplicationId == _fixture.ApplicationB && row.OnlineCount == 0);
        Assert.DoesNotContain(rows, row => row.ApplicationId <= 0);
        var latest = rows.Max(row => row.SampleTime);
        Assert.Equal(2, rows.Count(row => row.SampleTime == latest));
    }

    private static long NextId()
    {
        return Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId();
    }

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        return JsonSerializer.Deserialize<JsonElement>(text).GetProperty("data");
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture, IAsyncLifetime
    {
        public const long MailAuditor = 36601;
        public const long AuditOnly = 36602;
        public long MailAuditorRole { get; private set; }

        public Fixture() : base("c412_audit_read")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<GameFrameX.ObjectStorage.Abstract.IObjectStorageAdapter, GameFrameX.ObjectStorage.Local.LocalObjectStorageAdapter>();
            services.AddSingleton<ISchedulerFactory, ProjectSchedulerFactory>();
            services.AddHttpClient();
            services.AddSingleton<GameFrameX.Core.Extension.Cache.ICache>(new Cache.MemoryCacheService());
            services.AddSingleton<DynamicJobCompiler>();
            services.AddSingleton<GameFrameX.ObjectStorage.Abstract.IObjectStorageAdapterFactory, GameFrameX.ObjectStorage.Abstract.DefaultObjectStorageAdapterFactory>();
        }

        public new async Task InitializeAsync()
        {
            await base.InitializeAsync();
            EnsureAvailable();
            var db = Database.Db;
            db.CodeFirst.InitTables(typeof(LogDiffEntity), typeof(LogExceptionEntity), typeof(LogVisitEntity), typeof(SystemLogDiffEntity), typeof(SystemLogExceptionEntity), typeof(SystemLogVisitEntity), typeof(FileEntity), typeof(SystemJobDetailEntity), typeof(SystemJobTriggerEntity));
            db.CodeFirst.InitTables(typeof(GameFrameX.Entity.Business.Game.GameAreaEntity), typeof(GameFrameX.Entity.Business.Game.GameHomeOnlineSampleEntity));
            await Database.SeedBusinessUserAsync(MailAuditor, "mail-auditor");
            await Database.SeedBusinessUserAsync(AuditOnly, "audit-only");
            // 差异日志既有按钮键由真实权限种子解析，避免测试借用其他动作。
            var logButtons = await db.Queryable<Entity.Global.GlobalMenuEntity>()
                .Where(menu => menu.Permission == "logOperation:page" || menu.Permission == "logException:page" || menu.Permission == "logVisit:page" || menu.Permission == "logDiff:page")
                .Select(menu => menu.Id).ToListAsync();
            Assert.Equal(4, logButtons.Count);
            var auditOnlyRole = await Database.SeedRoleAsync("AUDIT_ONLY", RoleUsageEnum.ApplicationTemplate, false, logButtons.ToArray());
            await Database.SeedMembershipAsync(ApplicationA, AuditOnly, auditOnlyRole);
            var allButtons = logButtons.Concat(new[] { StableSeedId.Menu("systemLogOp:export"), StableSeedId.Menu("systemLogEx:export"), StableSeedId.Menu("systemFile:page"), StableSeedId.Menu("systemFile:downloadFile"), MailButton }).ToArray();
            MailAuditorRole = await Database.SeedRoleAsync("MAIL_AUDITOR", RoleUsageEnum.ApplicationTemplate, false, allButtons);
            await Database.SeedMembershipAsync(ApplicationA, MailAuditor, MailAuditorRole);
            await Database.BindEndpointAsync("POST", "api/gamemail/page", MailButton);
            var platformRole = await Database.SeedRoleAsync("GLOBAL_AUDIT_VIEW", RoleUsageEnum.Platform, false,
                new[] { "Operation", "Exception", "Visit", "Diff" }.Select(kind => StableSeedId.Menu($"globalLog{kind}:page")).ToArray());
            await Database.GrantPlatformRoleAsync(PlatformOperator, platformRole);
            await ReloadEndpointCatalogAsync();
        }
    }
}