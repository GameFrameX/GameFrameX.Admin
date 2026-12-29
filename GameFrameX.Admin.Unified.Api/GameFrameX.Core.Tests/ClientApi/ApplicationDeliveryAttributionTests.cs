using GameFrameX.Core.Service.Business;
using GameFrameX.Core.SqlSugar;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.ClientDelivery.FeatureSwitch;
using GameFrameX.Client.Api.GameAnnouncement;
using GameFrameX.Client.Api.GameAnnouncement.Dto;
using GameFrameX.Client.Api.GameAppVersion;
using GameFrameX.Client.Api.GameAppVersion.Dto;
using GameFrameX.Client.Api.GameArea;
using GameFrameX.Client.Api.GameArea.Dto;
using GameFrameX.Client.Api.GameAssetPackageVersion;
using GameFrameX.Client.Api.GameAssetPackageVersion.Dto;
using GameFrameX.Client.Api.GameFeatureSwitch;
using GameFrameX.Client.Api.GameFeatureSwitch.Dto;
using GameFrameX.Client.Api.RemoteConfig;
using GameFrameX.Client.Api.RemoteConfig.Dto;
using GameFrameX.Client.Api.Services.PackageVersion;
using GameFrameX.Client.Api.Services.RemoteConfig;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Hub.Api.Controllers;
using GameFrameX.Hub.Api.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ApplicationDeliveryAttributionTests
{
    [Fact]
    public async Task Startup_DefaultFallbacksStayInRegisteredApplication_UnknownPackageFails()
    {
        using (var db = Fixture())
        {
            foreach (var entry in new[] { new { Owner = 110L, Package = "pkg-a" }, new { Owner = 220L, Package = "pkg-b" } })
            {
                var owner = entry.Owner;
                var package = entry.Package;
                db.SeedPackage(owner + 10, "default", owner);
                var release = db.SeedAppVersion(owner + 1, "default", owner);
                release.ApplicationId = owner;
                release.Platform = release.OldVersion = release.Language = release.Channel = "default";
                release.DownloadUrl = $"https://example.test/{owner}";
                db.MainDb.Updateable(release).ExecuteCommand();
                var asset = db.SeedAssetPackageVersion(owner + 2, "default", owner);
                asset.ApplicationId = owner;
                asset.Platform = asset.AppVersion = asset.Language = asset.Channel = "default";
                asset.ResourceVersion = owner.ToString();
                db.MainDb.Updateable(asset).ExecuteCommand();
                var remote = db.SeedRemoteConfig(owner + 3, "default", owner.ToString(), owner);
                remote.ApplicationId = owner;
                remote.Platform = remote.AppVersion = remote.Language = remote.Channel = "default";
                db.MainDb.Updateable(remote).ExecuteCommand();
            }
            var resolver = new GameAppPackageResolver(db.MainDb);
            var versions = new GameAppVersionController(db.Repository<GameAppReleaseVersionEntity>(), new AppVersionFallbackMatcher(db.Repository<GameAppReleaseVersionEntity>(), resolver));
            var assets = Assets(db, resolver);
            var config = new GameRemoteConfigController(db.Repository<GameAppRemoteConfigEntity>(), new RemoteConfigDeliveryService(db.Repository<GameAppRemoteConfigEntity>(), resolver));
            db.AttachContext(config);
            using (var server = Client(db))
            {
                using (var client = server.CreateClient())
                {
                    foreach (var entry in new[] { new { Owner = 110L, Package = "pkg-a" }, new { Owner = 220L, Package = "pkg-b" } })
                    {
                        var owner = entry.Owner;
                        var package = entry.Package;
                        Assert.Equal($"https://example.test/{owner}", Data(await versions.GetInfo(new GameAppVersionRequest { PackageName = package, Platform = "ios" })).GetProperty("AppDownloadUrl").GetString());
                        Assert.Equal(owner.ToString(), Data(await assets.GetInfo(new AssetPackageVersionRequest { PackageName = package, Platform = "ios", AssetPackageName = "main" })).GetProperty("Version").GetString());
                        Assert.Equal(owner.ToString(), Data(await config.GetInfo(new RemoteConfigRequest { PackageName = package, Platform = "ios" })).GetProperty("Content").GetString());
                        var body = new { PackageName = package, Platform = "ios", AppVersion = "1", Language = "zh-CN", Channel = "official", AssetPackageName = "main" };
                        Assert.Equal($"https://example.test/{owner}", (await HttpData(await client.PostAsJsonAsync("/api/GameAppVersion/GetInfo", body))).GetProperty("AppDownloadUrl").GetString());
                        Assert.Equal(owner.ToString(), (await HttpData(await client.PostAsJsonAsync("/api/GameAssetPackageVersion/GetInfo", body))).GetProperty("Version").GetString());
                        Assert.Equal(owner.ToString(), (await HttpData(await client.PostAsJsonAsync("/api/GameRemoteConfig/GetInfo", body))).GetProperty("Content").GetString());
                    }
                    Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await versions.GetInfo(new GameAppVersionRequest { PackageName = "unknown" }))));
                    Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await assets.GetInfo(new AssetPackageVersionRequest { PackageName = "unknown" }))));
                    Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await config.GetInfo(new RemoteConfigRequest { PackageName = "unknown" }))));
                }
            }
        }
    }

    [Fact]
    public void PackageOwnership_AmbiguousNamesAndCrossApplicationParentsNeverFallback()
    {
        using (var db = Fixture())
        {
            var master = db.MainDb.Queryable<GameAppPackageEntity>().Single(p => p.Id == 22);
            master.PackageKind = GameFrameX.Entity.Enum.PackageKindEnum.Master;
            db.MainDb.Updateable(master).ExecuteCommand();
            var child = db.MainDb.Queryable<GameAppPackageEntity>().Single(p => p.Id == 11);
            child.ParentPackageId = master.Id;
            child.PlatformInheritanceMode = GameFrameX.Entity.Enum.InheritanceModeEnum.Inherit;
            var violation = Assert.Throws<Npgsql.PostgresException>(() => db.MainDb.Updateable(child).ExecuteCommand());
            Assert.Equal(Npgsql.PostgresErrorCodes.ForeignKeyViolation, violation.SqlState);
            Assert.Equal("fk_business_parent_package_id", violation.ConstraintName);
            var resolver = new GameAppPackageResolver(db.MainDb);
            Assert.Equal("pkg-a", resolver.Resolve("pkg-a"));
            db.SeedPackage(33, "pkg-a", 220);
            Assert.Null(resolver.ResolveApplicationId("pkg-a"));
            Assert.Equal("pkg-a", resolver.Resolve("pkg-a"));
            Assert.Null(resolver.ResolveApplicationId("missing"));
            Assert.Null(resolver.ResolveApplicationId(null));
        }
    }

    [Fact]
    public async Task SignedDelivery_AnnouncementsAreasDevicesAndSwitchesStayInApplication()
    {
        using (var db = Fixture())
        {
            foreach (var owner in new[] { 110L, 220L })
            {
                var category = db.SeedAreaClassify(owner + 1, owner);
                var area = db.SeedArea(owner + 2, category.Id); area.ApplicationId = owner; db.MainDb.Updateable(area).ExecuteCommand();
                db.SeedAnnouncement(owner + 3, null, "default", owner.ToString(), applicationId: owner);
                db.SeedAnnouncement(owner + 4, area.Id, "default", $"area-{owner}");
                db.SeedFeatureSwitch(Switch(owner));
            }
            var resolver = new GameAppPackageResolver(db.MainDb);
            var announcements = new GameAnnouncementController(db.Repository<GameAnnouncementEntity>());
            var areas = new GameAreaController(db.Repository<GameAreaEntity>(), FakeOptionsProvider.WithAreaPolicy(false));
            var devices = Assets(db, resolver);
            var switches = new GameFeatureSwitchController(new FeatureSwitchDeliveryResolver(db.Repository<GameAppFeatureSwitchEntity>()), resolver);
            long? firstDevice = null;
            foreach (var entry in new[] { new { Owner = 110L, Package = "pkg-a" }, new { Owner = 220L, Package = "pkg-b" } })
            {
                var owner = entry.Owner;
                var package = entry.Package;
                foreach (var controller in new Controller[] { announcements, areas, devices, switches }) { Trusted(db, controller, owner); }
                Assert.Equal(owner.ToString(), Data(await announcements.List(new GameAnnouncementListRequest()))[0].GetProperty("Title").GetString());
                var local = Data(await announcements.ListByAreaId(new GameAnnouncementListRequest { Id = owner + 2 }));
                Assert.Equal(2, local.GetArrayLength());
                Assert.Equal($"area-{owner}", local[0].GetProperty("Title").GetString());
                var result = Data(await areas.GetAreaList(new GameAreaGetAreaListRequest { PackageName = package }));
                Assert.Single(result.EnumerateArray());
                Assert.Equal(owner + 2, result[0].GetProperty("GameAreaList")[0].GetProperty("Id").GetInt64());
                var device = Data(await devices.RegisterDevice(new DeviceRegisterRequest { DeviceUniqueIdentifier = "same-device" })).GetProperty("DeviceId").GetInt64();
                Assert.Equal(device, Data(await devices.RegisterDevice(new DeviceRegisterRequest { DeviceUniqueIdentifier = "same-device" })).GetProperty("DeviceId").GetInt64());
                if (firstDevice.HasValue) { Assert.NotEqual(firstDevice.Value, device); }
                firstDevice = device;
                Assert.Equal(owner.ToString(), Data(await switches.GetInfo(new FeatureSwitchRequest { PackageName = package })).GetProperty("Switches")[0].GetProperty("ValueJson").GetString());
            }
            db.SeedPackage(33, "pkg-a", 220);
            Trusted(db, switches, 110);
            Assert.Equal("110", Data(await switches.GetInfo(new FeatureSwitchRequest { PackageName = "pkg-a" })).GetProperty("Switches")[0].GetProperty("ValueJson").GetString());
            Trusted(db, announcements, 110);
            Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => announcements.ListByAreaId(new GameAnnouncementListRequest { Id = 222 }))).StatusCode);
            Trusted(db, areas, 110);
            Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => areas.GetAreaList(new GameAreaGetAreaListRequest { PackageName = "pkg-b" }))).StatusCode);
            Trusted(db, switches, 110);
            Assert.Equal(404, (await Assert.ThrowsAsync<BadHttpRequestException>(() => switches.GetInfo(new FeatureSwitchRequest { PackageName = "pkg-b" }))).StatusCode);
            db.AttachContext(devices);
            Assert.Equal(403, (await Assert.ThrowsAsync<BadHttpRequestException>(() => devices.RegisterDevice(new DeviceRegisterRequest { DeviceUniqueIdentifier = "unowned" }))).StatusCode);
            Assert.Equal(2, db.MainDb.Queryable<GameAppDeviceEntity>().Count());
        }
    }

    [Theory]
    [InlineData("asset")]
    [InlineData("release")]
    public async Task Hub_HttpHmac_ReportRetryIsOwned_CrossPackageRetiredOwnerAndReplayFail(string reportType)
    {
        using (var db = Fixture())
        {
            SeedMachine(db, 110, "machine-a");
            SeedMachine(db, 220, "machine-b");
            SeedMachine(db, 999, "machine-unknown");
            using (var server = Hub(db))
            {
                using (var client = server.CreateClient())
                {
                    var request = new PackageBuildReportRequest { PackageId = 11, ReportType = reportType, AppVersion = "1", AssetPackageName = "main", ResourceVersion = "2", RootPath = "https://example.test/assets", DownloadUrl = "https://example.test/release", Language = "default" };
                    var first = Signed("/api/PackageBuildReport/Report", request, "machine-a");
                    var signature = first.Headers.GetValues("Signature").Single();
                    Assert.Equal(0, await Code(await client.SendAsync(first)));
                    Assert.Equal(0, await Code(await client.SendAsync(Signed("/api/PackageBuildReport/Report", request, "machine-a"))));
                    var replay = Signed("/api/PackageBuildReport/Report", request, "machine-a");
                    replay.Headers.Remove("Signature"); replay.Headers.Add("Signature", signature);
                    Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(replay)).StatusCode);
                    request.PackageId = 22;
                    Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Signed("/api/PackageBuildReport/Report", request, "machine-a"))).StatusCode);
                    Assert.Equal(0, db.MainDb.Queryable<GameAppAssetPackageVersionEntity>().Count(x => x.ApplicationId == 220));
                    Assert.Equal(0, db.MainDb.Queryable<GameAppReleaseVersionEntity>().Count(x => x.ApplicationId == 220));
                    Assert.Equal(0, await Code(await client.SendAsync(Signed("/api/PackageBuildReport/Report", request, "machine-b"))));
                    Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Signed("/api/PackageBuildReport/Report", request, "machine-unknown"))).StatusCode);
                    if (reportType == "asset") { Assert.Equal(new[] { 110L, 220L }, db.MainDb.Queryable<GameAppAssetPackageVersionEntity>().OrderBy(x => x.ApplicationId).ToList().Select(x => x.ApplicationId)); }
                    else { Assert.Equal(new[] { 110L, 220L }, db.MainDb.Queryable<GameAppReleaseVersionEntity>().OrderBy(x => x.ApplicationId).ToList().Select(x => x.ApplicationId)); }
                }
            }
        }
    }

    [Fact]
    public async Task Hub_HttpHmac_SyncOnlyOwnConfigurationAndVersion()
    {
        using (var db = Fixture())
        {
            SeedMachine(db, 110, "machine-a"); SeedMachine(db, 220, "machine-b");
            SeedMachine(db, 999, "machine-unknown");
            db.SeedFeatureSwitch(Switch(110)); db.SeedFeatureSwitch(Switch(220));
            using (var server = Hub(db))
            { using (var client = server.CreateClient())
                                        {
                var first = await HttpData(await client.SendAsync(Signed("/api/FeatureSwitchSync/Sync", new { }, "machine-a")));
                Assert.Equal("110", first.GetProperty("Switches")[0].GetProperty("ValueJson").GetString());
                var version = first.GetProperty("Version").GetString();
                db.MainDb.Updateable<GameAppFeatureSwitchEntity>().SetColumns(x => x.ValueJson == "changed").Where(x => x.ApplicationId == 220).ExecuteCommand();
                var next = await HttpData(await client.SendAsync(Signed("/api/FeatureSwitchSync/Sync", new { Version = version }, "machine-a")));
                Assert.True(next.GetProperty("Unchanged").GetBoolean());
                var other = await HttpData(await client.SendAsync(Signed("/api/FeatureSwitchSync/Sync", new { }, "machine-b")));
                Assert.Equal("changed", other.GetProperty("Switches")[0].GetProperty("ValueJson").GetString());
                var tampered = Signed("/api/FeatureSwitchSync/Sync", new { }, "machine-a"); tampered.Content = JsonContent.Create(new { Version = "tampered" });
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(tampered)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Signed("/api/FeatureSwitchSync/Sync", new { }, "machine-unknown"))).StatusCode);
                var duplicate = db.MainDb.Queryable<GameAppOpenAccessEntity>().Single(x => x.ApplicationId == 220);
                duplicate.AccessKey = "machine-a";
                db.MainDb.Updateable(duplicate).ExecuteCommand();
                Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Signed("/api/FeatureSwitchSync/Sync", new { }, "machine-a"))).StatusCode);
              }
            }
        }
    }

    private static ClientApiTestDb Fixture()
    {
        var db = new ClientApiTestDb();
        db.InitBusinessTables(typeof(ApplicationEntity), typeof(GameAppPackageEntity), typeof(GameAppAssetPackageVersionEntity), typeof(GameAppReleaseVersionEntity), typeof(GameAppDeviceEntity), typeof(GameAppOpenAccessEntity), typeof(UserEntity));
        foreach (var entry in new[] { new { Owner = 110L, Id = 11L, Package = "pkg-a" }, new { Owner = 220L, Id = 22L, Package = "pkg-b" } })
        {
            var owner = entry.Owner;
            var id = entry.Id;
            var package = entry.Package;
            db.MainDb.Insertable(new ApplicationEntity { Id = owner, Code = package, Name = package, IsEnabled = true, IsDeleted = false }).ExecuteCommand();
            db.SeedPackage(id, package, owner);
        }
        // 外键禁止悬空凭证。保留关联行，模拟凭证签发后应用退场。
        var retired = db.SeedApplication(999, "retired-owner");
        retired.IsDeleted = true;
        db.MainDb.Updateable(retired).ExecuteCommand();
        return db;
    }

    private static GameAppFeatureSwitchEntity Switch(long owner) => new() { Id = owner, ApplicationId = owner, SwitchKey = "same-key", DisplayName = "switch", Audience = "both", ValueJson = owner.ToString(), Platform = "default", Package = "default", Language = "default", Channel = "default", RolloutPercent = 100, IsEnabled = true, IsDeleted = false };
    private static GameAssetPackageVersionController Assets(ClientApiTestDb db, GameAppPackageResolver resolver) => new(db.Repository<GameAppAssetPackageVersionEntity>(), db.Repository<GameAppDeviceEntity>(), new AssetPackageVersionFallbackMatcher(db.Repository<GameAppAssetPackageVersionEntity>(), resolver));
    private static void Trusted(ClientApiTestDb db, Controller controller, long owner) { db.AttachContext(controller); controller.HttpContext.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = owner; }
    private static JsonElement Data<T>(T result) => ClientApiResultReader.Data(ClientApiResultReader.Read(result));

    private static void SeedMachine(ClientApiTestDb db, long owner, string key)
    {
        var user = new UserEntity { Id = owner + 1000, Account = key, RealName = key, Password = "test-only" }; UserService.NormalizeNewUser(user); db.MainDb.Insertable(user).ExecuteCommand();
        db.MainDb.Insertable(new GameAppOpenAccessEntity { Id = owner + 2000, ApplicationId = owner, BindUserId = user.Id, Scenario = "test", Purpose = "test", SubjectName = key, AccessKey = key, AccessSecret = "test-only-machine-secret", ScopesJson = "[\"PackageBuildReport\",\"FeatureSwitchSync\"]", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
    }

    private static TestServer Client(ClientApiTestDb db) => new(new WebHostBuilder().ConfigureServices(services =>
    {
        services.AddMainDatabase(db.MainDb);
        services.AddSingleton<GameAppPackageResolver>();
        services.AddScoped<IFallbackMatcher<GameAppVersionRequest, GameAppReleaseVersionEntity>, AppVersionFallbackMatcher>();
        services.AddScoped<IFallbackMatcher<AssetPackageVersionRequest, GameAppAssetPackageVersionEntity>, AssetPackageVersionFallbackMatcher>();
        services.AddScoped<RemoteConfigDeliveryService>();
        services.AddControllers(options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
            .AddJsonOptions(options => options.JsonSerializerOptions.PropertyNamingPolicy = null)
            .AddApplicationPart(typeof(GameAppVersionController).Assembly);
    }).Configure(app =>
    {
        app.UseRouting();
        app.UseEndpoints(endpoints => endpoints.MapControllers());
    }));

    private static TestServer Hub(ClientApiTestDb db) => new(new WebHostBuilder().ConfigureServices(services =>
    {
        services.AddMainDatabase(db.MainDb);
        services.AddScoped<ApplicationRuntimeResolver>();
        services.AddScoped<PackageBuildReportService>();
        services.AddScoped<FeatureSwitchDeliveryResolver>(); services.AddSingleton(new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions())));
        services.AddControllers(options =>
        {
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            options.Filters.Add<GameFrameX.Core.Filter.ApplicationRuntimeRejectionFilter>();
        }).AddJsonOptions(options => options.JsonSerializerOptions.PropertyNamingPolicy = null)
            .AddApplicationPart(typeof(PackageBuildReportController).Assembly);
    }).Configure(app =>
    {
        app.UseRouting(); app.UseMiddleware<GameAppOpenAccessAuthMiddleware>(); app.UseEndpoints(endpoints => endpoints.MapControllers());
    }));

    private static HttpRequestMessage Signed(string path, object value, string key)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(value); var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); var nonce = Guid.NewGuid().ToString("N");
        var signature = CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes("test-only-machine-secret"), CanonicalRequestBuilder.BuildV2Message("POST", path, "", key, time, nonce, body));
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(body) }; request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("Signature", $"v2;{key};{time};{nonce};{Convert.ToBase64String(signature)}"); return request;
    }
    private static async Task<int> Code(HttpResponseMessage response) { response.EnsureSuccessStatusCode(); using (var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                                                                                                            { return ClientApiResultReader.Code(json.RootElement);     }
                                                                                                                                                                                                                                                  }
    private static async Task<JsonElement> HttpData(HttpResponseMessage response) { response.EnsureSuccessStatusCode(); using (var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                                                                                                                        { Assert.Equal(0, ClientApiResultReader.Code(json.RootElement)); return ClientApiResultReader.Data(json.RootElement).Clone();     }
                                                                                                                                                                                                                                                                                                                                     }
}
