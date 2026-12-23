using GameFrameX.Client.Api.RemoteConfig;
using GameFrameX.Client.Api.Services.RemoteConfig;
using GameFrameX.Client.Api.Services.PackageVersion;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Client.Api.GameAppVersion;
using GameFrameX.Client.Api.GameAssetPackageVersion;
using GameFrameX.Client.Api.GameArea;
using GameFrameX.Client.Api.GameWebShop;
using GameFrameX.Client.Api.GameAnnouncement;
using GameFrameX.Client.Api.GameAnnouncement.Dto;
using GameFrameX.Client.Api.GameLoginTicketKey;
using GameFrameX.Client.Api.GameLoginTicketKey.Dto;
using GameFrameX.Client.Api.GameAppVersion.Dto;
using GameFrameX.Client.Api.GameArea.Dto;
using GameFrameX.Client.Api.GameAssetPackageVersion.Dto;
using GameFrameX.Client.Api.RemoteConfig.Dto;
using GameFrameX.Client.Api.Services;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Business.Game.Release;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class ClientApiConfigEndpointTests
{
    [Fact]
    public async Task GameAppVersion_GetInfo_UsesMainDatabaseAndReturnsPascalCasePayload()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedPackage(10, "com.gameframex.c108");
            db.SeedAppVersion(1, "com.gameframex.c108");
            var resolver = new GameAppPackageResolver(db.MainDb);
            var matcher = new AppVersionFallbackMatcher(db.Repository<GameAppReleaseVersionEntity>(), resolver);
            var controller = new GameAppVersionController(db.Repository<GameAppReleaseVersionEntity>(), matcher);
            db.AttachContext(controller);

            var result = await controller.GetInfo(new GameAppVersionRequest
            {
                Platform = "ios",
                PackageName = "com.gameframex.c108",
                AppVersion = "1.0.0",
                Language = "zh-CN",
                Channel = "official",
            });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.True(data.GetProperty("IsForce").GetBoolean());
            Assert.True(data.GetProperty("IsUpgrade").GetBoolean());
            Assert.Equal("https://client.example.test/app.ipa", data.GetProperty("AppDownloadUrl").GetString());
        }
    }

    [Fact]
    public async Task GameAssetPackageVersion_GetInfo_BuildsPascalCaseAssetPathWithoutSideEffect()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedPackage(10, "com.gameframex.c108");
            db.SeedAssetPackageVersion(1, "com.gameframex.c108");
            var resolver = new GameAppPackageResolver(db.MainDb);
            var matcher = new AssetPackageVersionFallbackMatcher(db.Repository<GameAppAssetPackageVersionEntity>(), resolver);
            var controller = new GameAssetPackageVersionController(
                db.Repository<GameAppAssetPackageVersionEntity>(),
                db.Repository<GameAppDeviceEntity>(),
                matcher);
            db.AttachContext(controller);

            var result = await controller.GetInfo(new AssetPackageVersionRequest
            {
                AssetPackageName = "main",
                DeviceUniqueIdentifier = "device-c108",
                Platform = "ios",
                PackageName = "com.gameframex.c108",
                AppVersion = "1.0.0",
                Language = "zh-CN",
                Channel = "official",
            });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            // ：GetInfo 纯只读——设备注册副作用已拆至 RegisterDevice，携带标识调用也不写设备表
            var deviceCount = await db.MainDb.Queryable<GameAppDeviceEntity>().CountAsync();
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(0, deviceCount);
            Assert.Equal("2026.07.18", data.GetProperty("Version").GetString());
            Assert.EndsWith("/com.gameframex.c108/ios/1.0.0/main/2026.07.18/", data.GetProperty("AssetPackagePath").GetString());
        }
    }

    [Fact]
    public async Task GameAssetPackageVersion_RegisterDevice_IdempotentByIdentifier()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedPackage(10, "com.gameframex.c108");
            db.SeedAssetPackageVersion(1, "com.gameframex.c108");
            var resolver = new GameAppPackageResolver(db.MainDb);
            var matcher = new AssetPackageVersionFallbackMatcher(db.Repository<GameAppAssetPackageVersionEntity>(), resolver);
            var controller = new GameAssetPackageVersionController(
                db.Repository<GameAppAssetPackageVersionEntity>(),
                db.Repository<GameAppDeviceEntity>(),
                matcher);
            db.AttachContext(controller);
            controller.HttpContext.Items[GameFrameX.Core.Middleware.ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = db.TestApplication.Id;

            var first = await controller.RegisterDevice(new DeviceRegisterRequest
            {
                DeviceUniqueIdentifier = "device-c108",
            });
            var second = await controller.RegisterDevice(new DeviceRegisterRequest
            {
                DeviceUniqueIdentifier = "device-c108",
            });

            var firstRoot = ClientApiResultReader.Read(first);
            var secondRoot = ClientApiResultReader.Read(second);
            var deviceCount = await db.MainDb.Queryable<GameAppDeviceEntity>().CountAsync();
            Assert.Equal(0, ClientApiResultReader.Code(firstRoot));
            Assert.Equal(0, ClientApiResultReader.Code(secondRoot));
            // 幂等：两次注册仅落一行，DeviceId 一致
            Assert.Equal(1, deviceCount);
            Assert.Equal(
                ClientApiResultReader.Data(firstRoot).GetProperty("DeviceId").GetInt64(),
                ClientApiResultReader.Data(secondRoot).GetProperty("DeviceId").GetInt64());
            Assert.True(ClientApiResultReader.Data(firstRoot).GetProperty("DeviceId").GetInt64() > 0);
        }
    }

    [Fact]
    public async Task GameRemoteConfig_GetInfo_ReturnsMainDatabaseContentAndPascalCasePayload()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(GameAppPackageEntity));
            db.SeedPackage(10, "com.gameframex.c108");
            db.SeedRemoteConfig(1, "com.gameframex.c108", "{\"feature\":\"on\"}");
            var resolver = new GameAppPackageResolver(db.MainDb);
            var delivery = new RemoteConfigDeliveryService(db.Repository<GameAppRemoteConfigEntity>(), resolver);
            var controller = new GameRemoteConfigController(db.Repository<GameAppRemoteConfigEntity>(), delivery);
            db.AttachContext(controller);

            var result = await controller.GetInfo(new RemoteConfigRequest
            {
                Platform = "ios",
                PackageName = "com.gameframex.c108",
                AppVersion = "1.0.0",
                Language = "zh-CN",
                Channel = "official",
                DeviceId = "device-c108",
            });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal("{\"feature\":\"on\"}", data.GetProperty("Content").GetString());
            Assert.Equal("https://client.example.test/app", data.GetProperty("CheckAppVersionUrl").GetString());
            Assert.True(data.TryGetProperty("AotCodeList", out _));
        }
    }

    [Fact]
    public async Task GameArea_GetAreaList_FiltersDisabledAreaAndSuppressesManagerUrlByPolicy()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(100, 10);
            db.SeedArea(101, 10, false);
            var controller = new GameAreaController(db.Repository<GameAreaEntity>(), FakeOptionsProvider.WithAreaPolicy(false));
            db.AttachContext(controller);
            controller.HttpContext.Items[GameFrameX.Core.Middleware.ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = db.TestApplication.Id;

            var result = await controller.GetAreaList(new GameAreaGetAreaListRequest());

            var root = ClientApiResultReader.Read(result);
            var areas = ClientApiResultReader.Data(root)[0].GetProperty("GameAreaList");
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(1, areas.GetArrayLength());
            Assert.Equal(100, areas[0].GetProperty("Id").GetInt64());
            Assert.Equal(string.Empty, areas[0].GetProperty("HttpManageUrl").GetString());
        }
    }

    [Fact]
    public async Task Announcement_ListByAreaId_FallsBackToDefaultLanguageAndSkipsInactiveRows()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedAreaClassify(10);
            db.SeedArea(100, 10);
            db.SeedAnnouncement(1, 100, "default", "Area default");
            db.SeedAnnouncement(2, 100, "fr-FR", "Inactive localized", false);
            db.SeedAnnouncement(3, null, "default", "Global default");
            var controller = new GameAnnouncementController(db.Repository<GameAnnouncementEntity>());
            db.AttachContext(controller);
            controller.HttpContext.Items[GameFrameX.Core.Middleware.ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = db.TestApplication.Id;

            var result = await controller.ListByAreaId(new GameAnnouncementListRequest { Id = 100, Language = "fr-FR", });

            var root = ClientApiResultReader.Read(result);
            var data = ClientApiResultReader.Data(root);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal(2, data.GetArrayLength());
            Assert.Equal("Area default", data[0].GetProperty("Title").GetString());
            Assert.Equal("Global default", data[1].GetProperty("Title").GetString());
        }
    }

    [Fact]
    public async Task GameLoginTicketKey_PublicKeys_ReturnsPublicKeysWithoutPrivateMaterial()
    {
        var resolver = new StaticGameLoginTicketKeyResolver();
        var controller = new GameLoginTicketKeyController(resolver);
        using (var db = new ClientApiTestDb())
        {
            db.AttachContext(controller);

            var result = await controller.PublicKeys();

            var root = ClientApiResultReader.Read(result);
            var key = ClientApiResultReader.Data(root)[0];
            Assert.Equal(0, ClientApiResultReader.Code(root));
            Assert.Equal("10-app-20-test", key.GetProperty("Kid").GetString());
            Assert.Equal("public-key", key.GetProperty("PublicKeyPem").GetString());
            Assert.False(key.TryGetProperty("PrivateKeyPem", out _));
        }
    }

    [Fact]
    public async Task GameLoginTicketKey_PublicKeys_WithoutRequestScope_ReturnsKeys()
    {
        var resolver = new StaticGameLoginTicketKeyResolver();
        var controller = new GameLoginTicketKeyController(resolver);
        using (var db = new ClientApiTestDb())
        {
            db.AttachContext(controller);

            var result = await controller.PublicKeys();

            var root = ClientApiResultReader.Read(result);
            Assert.Equal(0, ClientApiResultReader.Code(root));
            var key = ClientApiResultReader.Data(root)[0];
            Assert.False(key.TryGetProperty("TenantId", out _)); // c406-keep
            Assert.False(key.TryGetProperty("AppId", out _)); // c406-keep
        }
    }

    [Fact]
    public async Task GameLoginTicketKeyResolver_PublicKeys_DoesNotAutoCreateSigningKey()
    {
        using (var db = new ClientApiTestDb())
        {
            db.InitBusinessTables(typeof(GameLoginTicketKeyEntity));
            var resolver = new GameLoginTicketKeyResolver(db.MainDb, FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60), ClientIdentityTestContext.Accessor(db));

            var publicKeys = await resolver.GetPublicKeysAsync();

            Assert.Empty(publicKeys);
            Assert.Equal(0, await db.MainDb.Queryable<GameLoginTicketKeyEntity>().CountAsync());

            var signingKey = await resolver.ResolveSigningKeyAsync();

            Assert.False(string.IsNullOrWhiteSpace(signingKey.Kid));
            Assert.Equal(1, await db.MainDb.Queryable<GameLoginTicketKeyEntity>().CountAsync());
            Assert.Single(await resolver.GetPublicKeysAsync());
        }
    }

    private sealed class StaticGameLoginTicketKeyResolver : IGameLoginTicketKeyResolver
    {
        public Task<GameLoginTicketSigningKey> ResolveSigningKeyAsync()
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyCollection<GameLoginTicketPublicKey>> GetPublicKeysAsync()
        {
            IReadOnlyCollection<GameLoginTicketPublicKey> keys = new[]
            {
                new GameLoginTicketPublicKey(
                    "10-app-20-test",
                    GameLoginTicketSigningKey.AlgorithmRs256,
                    "public-key",
                    DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds(),
                    DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()),
            };
            return Task.FromResult(keys);
        }
    }
}
