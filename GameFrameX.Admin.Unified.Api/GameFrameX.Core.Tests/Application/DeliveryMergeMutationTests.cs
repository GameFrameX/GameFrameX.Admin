using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Core.Tests.HttpTesting;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Application.ServerCenter.GameAreaMerge;
using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Application;

/// <summary>合服的真实授权、数据库状态与本机 HTTP 协议回归；不连接实际游戏服。</summary>
[Collection("MenuSeedCatalog")]
public sealed class DeliveryMergeMutationTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public DeliveryMergeMutationTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture() : base("c411_owner_merge")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddHttpClient<GameAreaMergeClient>();
            services.AddScoped<IOnlineServerEndpointResolver, OnlineServerEndpointResolver>();
        }

        public async Task PrepareAsync()
        {
            await InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAreaEntity), typeof(GameAreaMergePlanEntity));
            var buttons = new List<long>();
            foreach (var action in new[] { "add", "cancel", "dryRun", "approve", "execute" })
            {
                var key = $"gameAreaMerge:{action}";
                var button = await Database.Db.Queryable<Entity.Global.GlobalMenuEntity>()
                    .Where(menu => menu.Key == key).Select(menu => menu.Id).FirstAsync();
                if (button <= 0)
                {
                    button = 84000L + buttons.Count;
                    await Database.SeedButtonAsync(button, key);
                    await Database.BindEndpointAsync("POST", $"api/gameareamerge/{action}".ToLowerInvariant(), button);
                }

                buttons.Add(button);
            }

            var role = await Database.SeedRoleAsync("MERGE-WRITER", RoleUsageEnum.ApplicationTemplate, false, buttons.ToArray());
            await Database.SeedMembershipAsync(ApplicationA, Member, role);
            await ReloadEndpointCatalogAsync();
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Merge_ClaimsBeforeHttp_UsesTwoOperatorsAndAtomicCompletion_UnknownOutcomeStaysClaimed(bool unknown)
    {
        var fixture = new Fixture();
        WebApplication? remote = null;
        try
        {
            await fixture.PrepareAsync();
            var calls = new List<string>();
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            remote = IsolatedControllerHost<RemoteDispatchTestController>.Build<RequestDelegate>(builder, async (HttpContext context) =>
            {
                var action = context.Request.Path.Value!.Split('/').Last();
                var payload = await context.Request.ReadFromJsonAsync<JsonElement>();
                var target = payload.GetProperty("TargetServerId").GetInt64();
                var sources = payload.GetProperty("SourceServerIds").GetString()!;
                var plan = await fixture.Database.Db.Queryable<GameAreaMergePlanEntity>().SingleAsync(row => row.TargetServerId == target);
                Assert.NotNull(plan);
                Assert.Equal(sources, plan.SourceServerIds);
                Assert.False(string.IsNullOrWhiteSpace(plan.FailureMessage));
                if (action == "execute_server_merge")
                {
                    Assert.Equal(GameAreaMergePlanStatus.Executing, plan.Status);
                }

                calls.Add(action);
                if (unknown && action == "execute_server_merge")
                {
                    context.Response.StatusCode = 503;
                    return;
                }

                var report = new GameAreaMergeReportResponse
                {
                    PlanId = "local-protocol-plan", TargetServerId = target,
                    SourceServerIds = sources.Split(',').Select(long.Parse).ToList(),
                    DryRun = action == "dry_run_server_merge", GlobalDomainRowsTouched = 0
                };
                var inner = JsonSerializer.Serialize(new OnlineApiResponse<GameAreaMergeReportResponse> { Code = 0, Data = report });
                await context.Response.WriteAsJsonAsync(new { code = 0, data = inner });
            });
            await remote.StartAsync();
            var db = fixture.Database.Db;
            var participants = new List<GameAreaEntity>();
            foreach (var name in new[] { "target", "source-one", "source-two" })
            {
                var area = new GameAreaEntity
                {
                    ApplicationId = fixture.ApplicationA, Name = name, HttpManageUrl = remote.Urls.Single(),
                    OnlineAdminApiPrefix = "online/admin", IsEnabled = true, IsDeleted = false, RowVersion = 0
                };
                foreach (var property in typeof(GameAreaEntity).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
                {
                    if (property.GetValue(area) == null)
                    {
                        property.SetValue(area, string.Empty);
                    }
                }

                await db.Insertable(area).ExecuteCommandAsync();
                participants.Add(area);
            }

            var controls = new List<GameAreaEntity>();
            foreach (var name in new[] { "other-target", "other-source" })
            {
                var area = new GameAreaEntity
                {
                    ApplicationId = fixture.ApplicationB, Name = name, HttpManageUrl = remote.Urls.Single(),
                    OnlineAdminApiPrefix = "online/admin", IsEnabled = true, IsDeleted = false, RowVersion = 0
                };
                foreach (var property in typeof(GameAreaEntity).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
                {
                    if (property.GetValue(area) == null)
                    {
                        property.SetValue(area, string.Empty);
                    }
                }

                await db.Insertable(area).ExecuteCommandAsync();
                controls.Add(area);
            }

            var controlPlan = new GameAreaMergePlanEntity
            {
                TargetServerId = controls[0].Id, SourceServerIds = controls[1].Id.ToString(),
                Status = GameAreaMergePlanStatus.Approved, PlanId = "other-plan", Reason = "other-application", IsDeleted = false, RowVersion = 0
            };
            await db.Insertable(controlPlan).ExecuteCommandAsync();
            using (var client = fixture.CreateClient())
            {
                using (var added = await fixture.SendAsync(client, "api/gameAreaMerge/add", Member,
                           new { targetServerId = participants[0].Id, sourceServerIds = participants.Skip(1).Select(row => row.Id).ToArray(), reason = "normal merge" }, applicationId: fixture.ApplicationA))
                {
                    var id = (await Data(added)).GetProperty(nameof(EntityBase.Id)).GetInt64();
                    using (var dryRun = await fixture.SendAsync(client, "api/gameAreaMerge/dryRun", Member, new { id }, applicationId: fixture.ApplicationA))
                    {
                        await Data(dryRun);
                        using (var approved = await fixture.SendAsync(client, "api/gameAreaMerge/approve", OperatorA,
                                   new { id, reviewerOperatorId = OperatorA, reason = "reviewed" }, applicationId: fixture.ApplicationA))
                        {
                            await Data(approved);
                            using (var denied = await fixture.SendAsync(client, "api/gameAreaMerge/execute", Member,
                                       new { id = controlPlan.Id, backupConfirmed = true, backupIdentifier = "backup" }, applicationId: fixture.ApplicationB))
                            {
                                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                                Assert.Equal(new[] { "plan_server_merge", "dry_run_server_merge" }, calls);
                                using (var executed = await fixture.SendAsync(client, "api/gameAreaMerge/execute", Member,
                                           new { id, backupConfirmed = true, backupIdentifier = "backup" }, applicationId: fixture.ApplicationA))
                                {
                                    var stored = await db.Queryable<GameAreaMergePlanEntity>().InSingleAsync(id);
                                    if (unknown)
                                    {
                                        Assert.NotEqual(HttpStatusCode.OK, executed.StatusCode);
                                        Assert.Equal(GameAreaMergePlanStatus.Executing, stored.Status);
                                        Assert.NotNull(stored.FailureMessage);
                                        using (var repeated = await fixture.SendAsync(client, "api/gameAreaMerge/execute", Member,
                                                   new { id, backupConfirmed = true, backupIdentifier = "backup" }, applicationId: fixture.ApplicationA))
                                        {
                                            Assert.NotEqual(HttpStatusCode.OK, repeated.StatusCode);
                                            Assert.Equal(1, calls.Count(action => action == "execute_server_merge"));
                                            foreach (var source in participants.Skip(1))
                                            {
                                                Assert.NotEqual(GameServerStatus.Merged, (await db.Queryable<GameAreaEntity>().InSingleAsync(source.Id)).ServerStatus);
                                            }
                                        }
                                    }
                                    else
                                    {
                                        await Data(executed);
                                        Assert.Equal(GameAreaMergePlanStatus.Completed, stored.Status);
                                        Assert.Null(stored.FailureMessage);
                                        foreach (var source in participants.Skip(1))
                                        {
                                            var row = await db.Queryable<GameAreaEntity>().InSingleAsync(source.Id);
                                            Assert.Equal(GameServerStatus.Merged, row.ServerStatus);
                                            Assert.Equal(participants[0].Id, row.MergedIntoServerId);
                                            Assert.False(row.IsEnabled);
                                        }

                                        using (var repeated = await fixture.SendAsync(client, "api/gameAreaMerge/execute", Member,
                                                   new { id, backupConfirmed = true, backupIdentifier = "backup" }, applicationId: fixture.ApplicationA))
                                        {
                                            await Data(repeated);
                                            Assert.Equal(1, calls.Count(action => action == "execute_server_merge"));
                                        }
                                    }

                                    _output.WriteLine(JsonSerializer.Serialize(new
                                    {
                                        fixture.ApplicationA, fixture.ApplicationB, applicant = Member, reviewer = OperatorA,
                                        stored.Id, stored.TargetServerId, stored.SourceServerIds, stored.RowVersion, stored.Status,
                                        stored.ExecutionStartedTime, stored.CompletedTime, stored.FailureMessage, calls
                                    }));
                                    var control = await db.Queryable<GameAreaMergePlanEntity>().InSingleAsync(controlPlan.Id);
                                    Assert.Equal(GameAreaMergePlanStatus.Approved, control.Status);
                                    Assert.Equal(controlPlan.RowVersion, control.RowVersion);
                                    foreach (var area in controls)
                                    {
                                        Assert.True((await db.Queryable<GameAreaEntity>().InSingleAsync(area.Id)).IsEnabled);
                                    }

                                    _output.WriteLine(JsonSerializer.Serialize(new
                                    {
                                        kind = "other-application-control", fixture.ApplicationB,
                                        control.Id, control.TargetServerId, control.SourceServerIds, control.Status, control.RowVersion
                                    }));
                                }
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            if (remote != null)
            {
                await remote.DisposeAsync();
            }

            await fixture.DisposeAsync();
        }
    }

    [SkippableFact]
    public async Task Cancel_RecordsOperatorAndReason_LeavesParticipatingServersEnabled()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var areas = new List<GameAreaEntity>();
            foreach (var name in new[] { "cancel-target", "cancel-source" })
            {
                var area = new GameAreaEntity { Name = name, ApplicationId = fixture.ApplicationA, IsDeleted = false, IsEnabled = true, RowVersion = 0 };
                foreach (var property in typeof(GameAreaEntity).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
                {
                    if (property.GetValue(area) == null)
                    {
                        property.SetValue(area, string.Empty);
                    }
                }

                await db.Insertable(area).ExecuteCommandAsync();
                areas.Add(area);
            }

            var plan = new GameAreaMergePlanEntity
            {
                TargetServerId = areas[0].Id, SourceServerIds = areas[1].Id.ToString(), PlanId = "cancellation-plan",
                Reason = "created", Status = GameAreaMergePlanStatus.Draft, RowVersion = 0, IsDeleted = false
            };
            await db.Insertable(plan).ExecuteCommandAsync();
            using (var client = fixture.CreateClient())
            {
                using (var response = await fixture.SendAsync(client, "api/gameAreaMerge/cancel", Member,
                           new { id = plan.Id, reason = "cancelled after review" }, applicationId: fixture.ApplicationA))
                {
                    await Data(response);
                    var stored = await db.Queryable<GameAreaMergePlanEntity>().InSingleAsync(plan.Id);
                    Assert.Equal(GameAreaMergePlanStatus.Cancelled, stored.Status);
                    Assert.Equal(Member, stored.CancelledByOperatorId);
                    Assert.Equal("cancelled after review", stored.CancellationReason);
                    Assert.NotNull(stored.CancelledTime);
                    _output.WriteLine(JsonSerializer.Serialize(new
                    {
                        kind = "merge-cancel", fixture.ApplicationA, stored.Id, stored.RowVersion,
                        stored.Status, stored.CancelledByOperatorId, stored.CancelledTime, stored.CancellationReason
                    }));
                    foreach (var area in areas)
                    {
                        Assert.True((await db.Queryable<GameAreaEntity>().InSingleAsync(area.Id)).IsEnabled);
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"HTTP {(int)response.StatusCode}: {text}");
        using (var document = JsonDocument.Parse(text))
        {
            Assert.Equal(0, document.RootElement.GetProperty("code").GetInt32());
            return document.RootElement.GetProperty("data").Clone();
        }
    }
}