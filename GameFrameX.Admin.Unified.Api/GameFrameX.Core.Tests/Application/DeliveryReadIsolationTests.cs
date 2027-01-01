using Microsoft.AspNetCore.Http;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using System.Net;
using System.Reflection;
using System.Text.Json;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Payment.Abstract;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch;
using GameFrameX.Application.ServerCenter.GameAreaMerge;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Application;

/// <summary>正式 MVC 与 SqlSugar 读取回归，覆盖双分包、双区服、分页、选择器及父链，全部使用独立数据库。</summary>
[Collection("MenuSeedCatalog")]
public sealed class DeliveryReadIsolationTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public DeliveryReadIsolationTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    private const long First = 71001, Second = 71002, Other = 71003, Mixed = 71004;

    private sealed record QuerySample(string Sql, SugarParameter[] Parameters);

    private sealed record Route(string Group, string Entity, string Action, string Verb = "POST")
    {
        public string Path => $"api/{Group}/{Action}";
    }

    private static readonly Route[] Routes = BuildRoutes();

    private static Route[] BuildRoutes()
    {
        var result = new List<Route>();

        void Add(string group, string entity, params string[] actions)
        {
            foreach (var action in actions)
            {
                result.Add(new Route(group, entity, action, action is "detail" or "list" or "available" or "channels" or "schema" or "providers" or "templates" or "preview" or "status" ? "GET" : "POST"));
            }
        }

        Add("channelDefinition", "ChannelDefinitionEntity", "detail", "export", "page", "select", "selectString", "available");
        Add("clientApiPolicy", "ClientApiPolicyEntity", "detail", "page");
        Add("deviceGroup", "GameAppDeviceGroupEntity", "detail", "page", "select", "selectString");
        Add("gameAppDevice", "GameAppDeviceEntity", "detail", "page", "select", "selectString");
        Add("gameAppFeatureSwitch", "GameAppFeatureSwitchEntity", "detail", "page");
        Add("gameAppAssetPackage", "GameAppAssetPackageEntity", "detail", "page", "select", "selectString");
        Add("gameAppAssetPackageVersion", "GameAppAssetPackageVersionEntity", "detail", "page", "select");
        Add("gameAppPackage", "GameAppPackageEntity", "detail", "list", "page", "select", "selectString");
        Add("gameAppReleaseVersion", "GameAppReleaseVersionEntity", "detail", "page");
        Add("gameAppRemoteConfig", "GameAppRemoteConfigEntity", "detail", "page");
        Add("gameAppRemoteConfigKey", "GameAppRemoteConfigKeyEntity", "detail", "page");
        Add("gameAppRemoteConfigMode", "GameAppRemoteConfigModeEntity", "detail", "page");
        Add("gameAppServerConfig", "GameAppServerConfigEntity", "detail", "page");
        Add("gameAppVersionDefinition", "GameAppVersionDefinitionEntity", "detail", "page", "select", "selectString");
        Add("gamePaymentConfig", "GamePaymentConfigEntity", "channels", "detail", "page", "schema");
        Add("gameLoginTicketKey", "GameLoginTicketKeyEntity", "detail", "page");
        Add("appSignatureKey", "AppSignatureKeyEntity", "page");
        Add("sessionKey", "SessionKeyEntity", "detail", "page");
        Add("advertisementCallbackConfig", "AdvertisementCallbackConfigEntity", "detail", "page", "providers", "schema");
        Add("gameAdvertisementReward", "GameAdvertisementRewardEntity", "detail", "export", "page");
        Add("gameAppAssetPackageVersionHistory", "GameAppAssetPackageVersionHistoryEntity", "detail", "page");
        Add("gameArea", "GameAreaEntity", "detail", "page", "select", "selectString");
        Add("gameAreaClassify", "GameAreaClassifyEntity", "detail", "page", "select", "selectString");
        Add("gameAreaProvision", "GameAreaEntity", "preview", "status", "templates");
        Add("gameDockerTag", "GameDockerTagEntity", "detail", "page", "select", "selectString");
        Add("gameAreaMerge", "GameAreaMergePlanEntity", "detail", "page");
        return result.ToArray();
    }

    private sealed class QueryRecorder : IStartupFilter
    {
        private readonly Fixture _fixture;

        public QueryRecorder(Fixture fixture)
        {
            _fixture = fixture;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, run) =>
                {
                    if (context.Request.Path == "/api/GameAppPackage/Page" || context.Request.Path == "/api/GameArea/Page")
                    {
                        var db = context.RequestServices.GetRequiredService<ISqlSugarClient>().GetMainDatabaseScope();
                        db.Aop.OnLogExecuting = (sql, parameters) =>
                        {
                            if (sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                                && (sql.Contains("game_app_package_entity", StringComparison.OrdinalIgnoreCase) || sql.Contains("game_area_entity", StringComparison.OrdinalIgnoreCase)))
                            {
                                _fixture.Queries.Enqueue(new QuerySample(sql, parameters.Select(p => new SugarParameter(p.ParameterName, p.Value)).ToArray()));
                            }
                        };
                    }

                    await run();
                });
                next(app);
            };
        }
    }

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public readonly global::System.Collections.Concurrent.ConcurrentQueue<QuerySample> Queries = new();

        public Fixture() : base("c412_delivery_reads")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddSingleton<IStartupFilter>(new QueryRecorder(this));
            services.AddHttpClient();
            services.AddScoped<IPaymentConfigSchemaProvider, PaymentConfigSchemaProvider>();
            services.AddScoped<IAdvertisementCallbackConfigSchemaProvider, AdvertisementCallbackConfigSchemaProvider>();
            services.AddScoped<IOnlineServerEndpointResolver, OnlineServerEndpointResolver>();
            services.AddHttpClient<IOnlineServerClient, OnlineServerClient>();
            services.AddScoped<IOnlineLiveOpsDispatchService, OnlineLiveOpsDispatchService>();
            services.AddGameAreaMergeClient();
        }

        public async Task PrepareAsync()
        {
            await InitializeAsync();
            EnsureAvailable();
            var entityAssembly = typeof(GameAreaEntity).Assembly;
            var types = Routes.Select(route => entityAssembly.GetTypes().Single(type => type.Name == route.Entity)).Distinct().ToArray();
            Database.Db.CodeFirst.InitTables(types.Append(typeof(GlobalChannelDefinitionEntity)).Append(typeof(GameFrameX.Entity.Business.Device.GameAppDeviceGroupRelationEntity)).ToArray());
            var buttons = new List<long>();
            foreach (var route in Routes)
            {
                var button = 87000L + buttons.Count;
                await Database.SeedButtonAsync(button, $"c412:{route.Group}:{route.Action}");
                await Database.BindEndpointAsync(route.Verb, route.Path.ToLowerInvariant(), button);
                buttons.Add(button);
            }

            var role = await Database.SeedRoleAsync("DELIVERY-READS", RoleUsageEnum.ApplicationTemplate, false, buttons.ToArray());
            await Database.SeedMembershipAsync(ApplicationA, Member, role);
            foreach (var type in types)
            {
                foreach (var id in type == typeof(GameAdvertisementRewardEntity) || type == typeof(GameAreaMergePlanEntity)
                             ? new[] { First, Second, Other, Mixed }
                             : new[] { First, Second, Other })
                {
                    var applicationId = id == Other ? ApplicationB : ApplicationA;
                    var entity = (EntityBase)Activator.CreateInstance(type)!;
                    foreach (var property in type.GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)))
                    {
                        property.SetValue(entity, $"{(id == Other ? "B-hidden" : "A-visible")}-{id}");
                    }

                    entity.Id = id;
                    Set(entity, "ApplicationId", applicationId);
                    Set(entity, "IsEnabled", true);
                    Set(entity, "IsDeleted", false);
                    Set(entity, "RowVersion", (long?)1);
                    Set(entity, "Scope", ChannelScopeEnum.Business);
                    Set(entity, "PackageName", id == Second ? "second-package" : "shared-package");
                    Set(entity, "Package", "shared-package");
                    Set(entity, "PackageId", id == Other ? Other : First);
                    Set(entity, "AreaId", id is Other or Mixed ? Other : First);
                    Set(entity, "ClassifyId", id == Other ? Other : First);
                    Set(entity, "VersionId", id == Other ? Other : First);
                    Set(entity, "Provider", "TopOn");
                    Set(entity, "ConfigJson", "{}");
                    Set(entity, "ServerParams", "{}");
                    Set(entity, "ServerContainerId", "");
                    Set(entity, "SourceServerIds", (id is Other or Mixed ? Other : Second).ToString());
                    Set(entity, "TargetServerId", id == Other ? Other : First);
                    Set(entity, "DryRunReportSnapshot", "{}");
                    Set(entity, "ExecutionReportSnapshot", "{}");
                    await (Task)typeof(Fixture).GetMethod(nameof(InsertAsync), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(type).Invoke(this, new object[] { entity })!;
                }
            }

            await Database.Db.Insertable(new GameFrameX.Entity.Business.Device.GameAppDeviceGroupRelationEntity
                { Id = 72101, DeviceId = First, DeviceGroupId = Other, IsDeleted = false }).ExecuteCommandAsync();
            await ReloadEndpointCatalogAsync();
        }

        private Task InsertAsync<T>(T entity) where T : class, new()
        {
            return Database.Db.Insertable(entity).ExecuteCommandAsync();
        }

        private static void Set(object entity, string name, object value)
        {
            var property = entity.GetType().GetProperty(name);
            if (property?.CanWrite == true && (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType).IsInstanceOfType(value))
            {
                property.SetValue(entity, value);
            }
        }
    }

    [SkippableFact]
    public async Task EveryRead_RequiresOwnActionAndApplication_AndFiltersBeforeCount()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.PrepareAsync();
            var queryEvidence = fixture.Queries;
            using (var client = fixture.CreateClient())
            {
                foreach (var route in Routes)
                {
                    async Task<HttpResponseMessage> Send(long user, long app, long id = First, int page = 1)
                    {
                        var path = route.Path;
                        if (route.Verb == "GET")
                        {
                            path += $"?id={id}&provider=TopOn&payChannel=GooglePay";
                        }

                        object body = route.Action == "export"
                            ? new { query = new { }, columns = new[] { new { field = route.Group == "channelDefinition" ? "Name" : "TransactionId", header = "导出字段" } }, range = 0 }
                            : new { id, page, pageSize = route.Action == "page" ? 1 : 100, appPackageId = First };
                        return await fixture.SendAsync(client, new HttpMethod(route.Verb), path, user, body, applicationId: app);
                    }

                    using (var absent = await Send(Outsider, fixture.ApplicationA))
                    {
                        Assert.True(absent.StatusCode == HttpStatusCode.NotFound, route.Path + " zero membership: " + await absent.Content.ReadAsStringAsync());
                        using (var missingAction = await Send(Member, fixture.ApplicationB))
                        {
                            Assert.True(missingAction.StatusCode == HttpStatusCode.Forbidden, route.Path + " missing action: " + await missingAction.Content.ReadAsStringAsync());
                            using (var rootWithoutGrant = await fixture.SendAsync(client, new HttpMethod(route.Verb), route.Path + (route.Verb == "GET" ? "?id=71001&provider=TopOn&payChannel=GooglePay" : ""), SuperAdministrator, superAdministrator: true, applicationId: fixture.ApplicationA))
                            {
                                Assert.Equal(HttpStatusCode.NotFound, rootWithoutGrant.StatusCode);
                                using (var success = await Send(Member, fixture.ApplicationA))
                                {
                                    Assert.True(success.StatusCode == HttpStatusCode.OK, route.Path + " positive: " + await success.Content.ReadAsStringAsync());
                                    if (route.Action == "export")
                                    {
                                        using (var archive = new global::System.IO.Compression.ZipArchive(await success.Content.ReadAsStreamAsync()))
                                        {
                                            var xml = string.Join("\n", archive.Entries.Where(entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
                                                .Select(entry =>
                                                {
                                                    using (var reader = new StreamReader(entry.Open()))
                                                    {
                                                        return reader.ReadToEnd();
                                                    }
                                                }));
                                            Assert.Contains("A-visible", xml);
                                            Assert.DoesNotContain("B-hidden", xml);
                                            _output.WriteLine(route.Verb + " " + route.Path + " verified scoped workbook and independent authorization");
                                            continue;
                                        }
                                    }

                                    var text = await success.Content.ReadAsStringAsync();
                                    Assert.DoesNotContain("B-hidden", text);
                                    using (var json = JsonDocument.Parse(text))
                                    {
                                        Assert.True(json.RootElement.GetProperty("code").GetInt32() == 0, route.Path + ": " + text);
                                        var data = json.RootElement.GetProperty("data");
                                        if (route.Action == "page")
                                        {
                                            Assert.True(Field(data, "total").GetInt64() == 2, route.Path + " count: " + text);
                                            var firstId = Field(Field(data, "items")[0], "id").ToString();
                                            using (var next = await Send(Member, fixture.ApplicationA, page: 2))
                                            {
                                                using (var nextJson = JsonDocument.Parse(await next.Content.ReadAsStringAsync()))
                                                {
                                                    Assert.NotEqual(firstId, Field(Field(nextJson.RootElement.GetProperty("data"), "items")[0], "id").ToString());
                                                }
                                            }
                                        }
                                        else
                                        {
                                            if (route.Action is "detail" or "preview" or "status")
                                            {
                                                using (var hidden = await Send(Member, fixture.ApplicationA, Other))
                                                {
                                                    using (var unknown = await Send(Member, fixture.ApplicationA, 79999))
                                                    {
                                                        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                                                        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
                                                        using (var hiddenJson = JsonDocument.Parse(await hidden.Content.ReadAsStringAsync()))
                                                        {
                                                            using (var unknownJson = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync()))
                                                            {
                                                                Assert.Equal(hiddenJson.RootElement.GetProperty("code").GetInt32(), unknownJson.RootElement.GetProperty("code").GetInt32());
                                                                Assert.Equal(hiddenJson.RootElement.GetProperty("message").GetString(), unknownJson.RootElement.GetProperty("message").GetString());
                                                            }
                                                        }
                                                    }
                                                }
                                            }
                                            else
                                            {
                                                if (route.Action is "select" or "selectString" or "list" or "templates" or "available")
                                                {
                                                    Assert.True(data.ValueKind == JsonValueKind.Array && data.GetArrayLength() == 2, route.Path + " both local rows: " + text);
                                                    foreach (var row in data.EnumerateArray())
                                                    {
                                                        Assert.NotEqual(Other.ToString(), Field(row, "id").ToString());
                                                    }
                                                }
                                            }
                                        }

                                        _output.WriteLine(route.Verb + " " + route.Path + " verified normal data, scope and independent authorization");
                                    }
                                }
                            }
                        }
                    }
                }

                using (var crossGroup = await fixture.SendAsync(client, "api/gameAppDevice/page", Member,
                           new { groupId = Other, page = 1, pageSize = 100 }, applicationId: fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.OK, crossGroup.StatusCode);
                    using (var document = JsonDocument.Parse(await crossGroup.Content.ReadAsStringAsync()))
                    {
                        Assert.Equal(0, Field(document.RootElement.GetProperty("data"), "total").GetInt64());
                        _output.WriteLine("Cross-application device-group relation excluded before count");
                    }
                }

                await fixture.Database.Db.Updateable<GameAreaEntity>().SetColumns(area => area.ClassifyId == Other)
                    .Where(area => area.Id == First).ExecuteCommandAsync();
                using (var crossClassification = await fixture.SendAsync(client, "api/gameArea/page", Member,
                           new { page = 1, pageSize = 100 }, applicationId: fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.OK, crossClassification.StatusCode);
                    var content = await crossClassification.Content.ReadAsStringAsync();
                    Assert.DoesNotContain("B-hidden", content);
                    using (var document = JsonDocument.Parse(content))
                    {
                        Assert.Equal(2, Field(document.RootElement.GetProperty("data"), "total").GetInt64());
                        _output.WriteLine("Foreign classification label suppressed without losing either owned server");
                    }
                }

                await fixture.Database.RevokeMembershipAsync(fixture.ApplicationA, Member);
                using (var revoked = await fixture.SendAsync(client, HttpMethod.Get, "api/gameAppPackage/list", Member,
                           applicationId: fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
                }

                foreach (var export in new[] { "api/channelDefinition/export", "api/gameAdvertisementReward/export" })
                {
                    using (var revokedExport = await fixture.SendAsync(client, export, Member, applicationId: fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, revokedExport.StatusCode);
                    }
                }

                _output.WriteLine("Revocation blocks subsequent package reads and both export paths");
                Assert.NotEmpty(queryEvidence);
                foreach (var query in queryEvidence.DistinctBy(query => query.Sql))
                {
                    _output.WriteLine("SQL " + query.Sql);
                    var plan = await fixture.Database.Db.Ado.SqlQueryAsync<dynamic>("EXPLAIN " + query.Sql, query.Parameters);
                    _output.WriteLine("PLAN " + JsonSerializer.Serialize(plan));
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static JsonElement Field(JsonElement value, string name)
    {
        return value.EnumerateObject().Single(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
    }
}