using GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig.Dto;
using GameFrameX.Core.Service.Business;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GameFrameX.Advertisement.Abstract;
using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;

namespace GameFrameX.Core.Tests.Application;

/// <summary>真实授权管线及域服务的父链写入回归；每例使用独立 PostgreSQL。</summary>
[Collection("MenuSeedCatalog")]
public sealed class DeliveryParentMutationTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public DeliveryParentMutationTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    private sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture
    {
        public Fixture() : base("c411_owner_delivery")
        {
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IAdvertisementCallbackConfigSchemaProvider, AdvertisementCallbackConfigSchemaProvider>();
        }

        public async Task PrepareAsync()
        {
            await InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables(typeof(GameAppPackageEntity), typeof(AdvertisementCallbackConfigEntity),
                typeof(GameAdvertisementRewardEntity), typeof(GameAppAssetPackageVersionEntity), typeof(GameAppAssetPackageVersionHistoryEntity),
                typeof(GameAppDeviceEntity), typeof(GameAppDeviceGroupEntity), typeof(GameAppDeviceGroupRelationEntity),
                typeof(GameAreaEntity), typeof(GameAreaMergePlanEntity));
            var buttons = new List<long>();
            foreach (var group in new[] { "advertisementCallbackConfig", "deviceGroup" })
            {
                foreach (var action in group == "advertisementCallbackConfig" ? new[] { "add", "update", "delete", "detail" } : new[] { "add", "update", "delete" })
                {
                    var key = $"{group}:{action}";
                    var button = await Database.Db.Queryable<Entity.Global.GlobalMenuEntity>()
                        .Where(menu => menu.Key == key).Select(menu => menu.Id).FirstAsync();
                    if (button <= 0)
                    {
                        button = 83000L + buttons.Count;
                        await Database.SeedButtonAsync(button, key);
                        await Database.BindEndpointAsync(action == "detail" ? "GET" : "POST", $"api/{group}/{action}".ToLowerInvariant(), button);
                    }

                    buttons.Add(button);
                }
            }

            var role = await Database.SeedRoleAsync("DELIVERY-WRITER", RoleUsageEnum.ApplicationTemplate, false, buttons.ToArray());
            await Database.SeedMembershipAsync(ApplicationA, Member, role);
            await ReloadEndpointCatalogAsync();
        }
    }

    [Fact]
    public async Task CallbackConfig_AuthorizedCreateRebindAndDelete_PreservesSecretsAndVersion()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var first = await Insert(db, new GameAppPackageEntity { ApplicationId = fixture.ApplicationA, Name = "package-a", IsEnabled = true });
            var second = await Insert(db, new GameAppPackageEntity { ApplicationId = fixture.ApplicationA, Name = "package-a2", IsEnabled = true });
            var otherPackage = await Insert(db, new GameAppPackageEntity { ApplicationId = fixture.ApplicationB, Name = "package-b", IsEnabled = true });
            var otherConfig = await Insert(db, new AdvertisementCallbackConfigEntity { PackageId = otherPackage.Id, Provider = "TopOn", Remark = "other-application" });
            using (var client = fixture.CreateClient())
            {
                var config = JsonSerializer.Serialize(new { callbackUrl = "https://example.test/reward", signingSecret = "test-only-material" });
                using (var added = await fixture.SendAsync(client, "api/advertisementCallbackConfig/add", Member,
                           new { packageId = first.Id, provider = "TopOn", configJson = config, isEnabled = true, remark = "created" }, applicationId: fixture.ApplicationA))
                {
                    var id = await CreatedId(added);
                    var row = await Row<AdvertisementCallbackConfigEntity>(db, id);
                    Assert.Equal(first.Id, row.PackageId);
                    await AssertMaskedCallbackAsync(added);
                    var originalSecret = row.SigningSecret;
                    AssertStoredCallback(row);
                    using (var denied = await fixture.SendAsync(client, "api/advertisementCallbackConfig/update", Member,
                               new
                               {
                                   id = otherConfig.Id, rowVersion = otherConfig.RowVersion, packageId = otherPackage.Id,
                                   provider = "TopOn", configJson = config, isEnabled = true, remark = "read-only request"
                               }, applicationId: fixture.ApplicationB))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                        Assert.Equal(row.RowVersion, (await Row<AdvertisementCallbackConfigEntity>(db, id)).RowVersion);
                        var maskedConfig = JsonSerializer.Serialize(new { callbackUrl = "https://example.test/reward", signingSecret = "******" });
                        using (var updated = await fixture.SendAsync(client, "api/advertisementCallbackConfig/update", Member,
                                   new { id, rowVersion = row.RowVersion, packageId = second.Id, provider = "TopOn", configJson = maskedConfig, isEnabled = true, remark = "updated" }, applicationId: fixture.ApplicationA))
                        {
                            await Success(updated);
                            var changed = await Row<AdvertisementCallbackConfigEntity>(db, id);
                            Assert.Equal(second.Id, changed.PackageId);
                            Assert.Equal("updated", changed.Remark);
                            Assert.True(originalSecret == changed.SigningSecret);
                            AssertStoredCallback(changed);
                            Assert.True(row.ConfigJson == changed.ConfigJson);
                            using (var detail = await fixture.SendAsync(client, HttpMethod.Get, $"api/advertisementCallbackConfig/detail?id={id}",
                                       Member, applicationId: fixture.ApplicationA))
                            {
                                await AssertMaskedCallbackAsync(detail);
                            }

                            Assert.NotEqual(row.RowVersion, changed.RowVersion);
                            using (var staleUpdate = await fixture.SendAsync(client, "api/advertisementCallbackConfig/update", Member,
                                       new { id, rowVersion = row.RowVersion, packageId = first.Id, provider = "TopOn", configJson = maskedConfig, isEnabled = true, remark = "stale" }, applicationId: fixture.ApplicationA))
                            {
                                Assert.NotEqual(HttpStatusCode.OK, staleUpdate.StatusCode);
                                var afterStale = await Row<AdvertisementCallbackConfigEntity>(db, id);
                                Assert.Equal(changed.RowVersion, afterStale.RowVersion);
                                Assert.Equal(second.Id, afterStale.PackageId);
                                Assert.Equal("updated", afterStale.Remark);
                                var replacement = JsonSerializer.Serialize(new { callbackUrl = "https://example.test/reward", signingSecret = "replacement-material" });
                                using (var rotated = await fixture.SendAsync(client, "api/advertisementCallbackConfig/update", Member,
                                           new { id, rowVersion = changed.RowVersion, packageId = second.Id, provider = "TopOn", configJson = replacement, isEnabled = true, remark = "updated" }, applicationId: fixture.ApplicationA))
                                {
                                    await Success(rotated);
                                }

                                var rotatedRow = await Row<AdvertisementCallbackConfigEntity>(db, id);
                                Assert.False(changed.SigningSecret == rotatedRow.SigningSecret);
                                Assert.NotEqual(changed.RowVersion, rotatedRow.RowVersion);
                                AssertStoredCallback(rotatedRow, "replacement-material");
                                using (var deleted = await fixture.SendAsync(client, "api/advertisementCallbackConfig/delete", Member,
                                           new { id, rowVersion = rotatedRow.RowVersion }, applicationId: fixture.ApplicationA))
                                {
                                    await Success(deleted);
                                    var deletedRow = await Row<AdvertisementCallbackConfigEntity>(db, id);
                                    Assert.True(deletedRow.IsDeleted);
                                    var unchanged = await Row<AdvertisementCallbackConfigEntity>(db, otherConfig.Id);
                                    Assert.False(unchanged.IsDeleted);
                                    Assert.Equal("other-application", unchanged.Remark);
                                    Assert.Equal(otherConfig.RowVersion, unchanged.RowVersion);
                                    _output.WriteLine(JsonSerializer.Serialize(new
                                    {
                                        kind = "callback-config", fixture.ApplicationA, fixture.ApplicationB,
                                        id, deletedRow.PackageId, deletedRow.RowVersion, deletedRow.IsDeleted,
                                        control = new { unchanged.Id, unchanged.PackageId, unchanged.RowVersion, unchanged.IsDeleted }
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
            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task RetiredLedgerAndHistoryDelete_KeepBothApplicationsFacts()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var package = await Insert(db, new GameAppPackageEntity { ApplicationId = fixture.ApplicationA, Name = "ledger-package" });
            var ledger = await Insert(db, new GameAdvertisementRewardEntity { PackageId = package.Id, AreaId = 0, Provider = "TopOn", IdempotencyKey = $"adreward:{package.Id}:topon:normal-a", TransactionId = "normal-a" });
            var version = await Insert(db, new GameAppAssetPackageVersionEntity { ApplicationId = fixture.ApplicationA });
            var history = await Insert(db, new GameAppAssetPackageVersionHistoryEntity { VersionId = version.Id });
            var otherPackage = await Insert(db, new GameAppPackageEntity { ApplicationId = fixture.ApplicationB, Name = "ledger-b" });
            var otherLedger = await Insert(db, new GameAdvertisementRewardEntity { PackageId = otherPackage.Id, AreaId = 0, Provider = "TopOn", IdempotencyKey = $"adreward:{otherPackage.Id}:topon:normal-b", TransactionId = "normal-b" });
            var otherVersion = await Insert(db, new GameAppAssetPackageVersionEntity { ApplicationId = fixture.ApplicationB });
            var otherHistory = await Insert(db, new GameAppAssetPackageVersionHistoryEntity { VersionId = otherVersion.Id });
            using (var client = fixture.CreateClient())
            {
                foreach (var target in new[] { new { Route = "gameAdvertisementReward", Row = (EntityBase)ledger }, new { Route = "gameAppAssetPackageVersionHistory", Row = (EntityBase)history } })
                {
                    using (var denied = await fixture.SendAsync(client, $"api/{target.Route}/delete", Member,
                               new { id = target.Route == "gameAdvertisementReward" ? otherLedger.Id : otherHistory.Id, rowVersion = 0 }, applicationId: fixture.ApplicationB))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
                        using (var deleted = await fixture.SendAsync(client, $"api/{target.Route}/delete", Member,
                                   new { id = target.Row.Id, rowVersion = target.Row.RowVersion }, applicationId: fixture.ApplicationA))
                        {
                            Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);
                        }
                    }
                }

                var deletedLedger = await Row<GameAdvertisementRewardEntity>(db, ledger.Id);
                var deletedHistory = await Row<GameAppAssetPackageVersionHistoryEntity>(db, history.Id);
                Assert.False(deletedLedger.IsDeleted);
                Assert.Equal(ledger.RowVersion, deletedLedger.RowVersion);
                Assert.False(deletedHistory.IsDeleted);
                Assert.Equal(history.RowVersion, deletedHistory.RowVersion);
                Assert.False((await Row<GameAdvertisementRewardEntity>(db, otherLedger.Id)).IsDeleted);
                Assert.Equal(otherLedger.RowVersion, (await Row<GameAdvertisementRewardEntity>(db, otherLedger.Id)).RowVersion);
                Assert.False((await Row<GameAppAssetPackageVersionHistoryEntity>(db, otherHistory.Id)).IsDeleted);
                Assert.Equal(otherHistory.RowVersion, (await Row<GameAppAssetPackageVersionHistoryEntity>(db, otherHistory.Id)).RowVersion);
                _output.WriteLine(JsonSerializer.Serialize(new
                {
                    kind = "ledger-history", fixture.ApplicationA, fixture.ApplicationB,
                    ledger = new { deletedLedger.Id, deletedLedger.PackageId, deletedLedger.AreaId, deletedLedger.RowVersion, deletedLedger.IsDeleted },
                    history = new { deletedHistory.Id, deletedHistory.VersionId, deletedHistory.RowVersion, deletedHistory.IsDeleted },
                    controlLedger = otherLedger.Id, controlHistory = otherHistory.Id
                }));
                Assert.False((await Row<GameAppPackageEntity>(db, package.Id)).IsDeleted);
                Assert.False((await Row<GameAppAssetPackageVersionEntity>(db, version.Id)).IsDeleted);
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task DeviceGroup_CreateAndRebuildRelations_KeepOtherGroupAndRollbackStaleVersion()
    {
        var fixture = new Fixture();
        try
        {
            await fixture.PrepareAsync();
            var db = fixture.Database.Db;
            var first = await Insert(db, new GameAppDeviceEntity { ApplicationId = fixture.ApplicationA, DeviceUniqueIdentifier = "first" });
            var second = await Insert(db, new GameAppDeviceEntity { ApplicationId = fixture.ApplicationA, DeviceUniqueIdentifier = "second" });
            var otherDevice = await Insert(db, new GameAppDeviceEntity { ApplicationId = fixture.ApplicationB, DeviceUniqueIdentifier = "other" });
            var otherGroup = await Insert(db, new GameAppDeviceGroupEntity { ApplicationId = fixture.ApplicationB, Name = "other-group" });
            var otherRelation = await Insert(db, new GameAppDeviceGroupRelationEntity { DeviceGroupId = otherGroup.Id, DeviceId = otherDevice.Id });
            using (var client = fixture.CreateClient())
            {
                using (var added = await fixture.SendAsync(client, "api/deviceGroup/add", Member,
                           new { name = "devices", description = "original", deviceIds = new[] { first.Id } }, applicationId: fixture.ApplicationA))
                {
                    var id = await CreatedId(added);
                    var row = await Row<GameAppDeviceGroupEntity>(db, id);
                    Assert.Equal(fixture.ApplicationA, row.ApplicationId);
                    Assert.Equal(first.Id, (await db.Queryable<GameAppDeviceGroupRelationEntity>().SingleAsync(x => x.DeviceGroupId == id)).DeviceId);
                    using (var updated = await fixture.SendAsync(client, "api/deviceGroup/update", Member,
                               new { id, rowVersion = row.RowVersion, name = "devices-updated", description = "updated", deviceIds = new[] { second.Id } }, applicationId: fixture.ApplicationA))
                    {
                        await Success(updated);
                        var changed = await Row<GameAppDeviceGroupEntity>(db, id);
                        Assert.Equal("devices-updated", changed.Name);
                        Assert.Equal(second.Id, (await db.Queryable<GameAppDeviceGroupRelationEntity>().SingleAsync(x => x.DeviceGroupId == id)).DeviceId);
                        using (var stale = await fixture.SendAsync(client, "api/deviceGroup/update", Member,
                                   new { id, rowVersion = row.RowVersion, name = "stale", description = "stale", deviceIds = new[] { first.Id } }, applicationId: fixture.ApplicationA))
                        {
                            Assert.NotEqual(HttpStatusCode.OK, stale.StatusCode);
                            var disabled = await Insert(db, new GameAppDeviceEntity { ApplicationId = fixture.ApplicationA, DeviceUniqueIdentifier = "disabled", IsEnabled = false });
                            using (var disabledUpdate = await fixture.SendAsync(client, "api/deviceGroup/update", Member,
                                       new { id, rowVersion = changed.RowVersion, name = "disabled-selection", description = "disabled-selection", deviceIds = new[] { disabled.Id } }, applicationId: fixture.ApplicationA))
                            {
                                Assert.Equal(HttpStatusCode.NotFound, disabledUpdate.StatusCode);
                                Assert.Equal(changed.RowVersion, (await Row<GameAppDeviceGroupEntity>(db, id)).RowVersion);
                                Assert.Equal("devices-updated", (await Row<GameAppDeviceGroupEntity>(db, id)).Name);
                                Assert.Equal(otherRelation.DeviceId, (await Row<GameAppDeviceGroupRelationEntity>(db, otherRelation.Id)).DeviceId);
                                Assert.Equal(otherGroup.RowVersion, (await Row<GameAppDeviceGroupEntity>(db, otherGroup.Id)).RowVersion);
                                _output.WriteLine(JsonSerializer.Serialize(new
                                {
                                    kind = "device-group", changed.Id, changed.ApplicationId, changed.RowVersion,
                                    changed.Name, originalDevice = first.Id, boundDevice = second.Id, controlGroup = otherGroup.Id, controlDevice = otherRelation.DeviceId
                                }));
                                Assert.Equal(second.Id, (await db.Queryable<GameAppDeviceGroupRelationEntity>().SingleAsync(x => x.DeviceGroupId == id)).DeviceId);
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task<long> CreatedId(HttpResponseMessage response)
    {
        await Success(response);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("data").GetProperty(nameof(EntityBase.Id)).GetInt64();
    }

    private static async Task Success(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var document = JsonDocument.Parse(text))
        {
            Assert.Equal(0, document.RootElement.GetProperty("code").GetInt32());
        }
    }

    private static Task<T> Row<T>(ISqlSugarClient db, long id) where T : class, new()
    {
        return db.Queryable<T>().ClearFilter().InSingleAsync(id);
    }

    private static async Task<T> Insert<T>(ISqlSugarClient db, T entity) where T : EntityBase, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
        {
            if (property.GetValue(entity) == null)
            {
                property.SetValue(entity, string.Empty);
            }
        }

        entity.IsDeleted = false;
        entity.IsEnabled ??= true;
        entity.RowVersion = 0;
        await db.Insertable(entity).ExecuteCommandAsync();
        return entity;
    }

    private static async Task AssertMaskedCallbackAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var wire = await response.Content.ReadAsStringAsync();
        Assert.False(wire.Contains("test-only-material", StringComparison.Ordinal));
        Assert.False(wire.Contains(SecretCrypto.EncryptedPrefix, StringComparison.Ordinal));
        using (var document = JsonDocument.Parse(wire))
        {
            var data = document.RootElement.GetProperty("data");
            Assert.True(data.GetProperty(nameof(AdvertisementCallbackConfigResponse.SigningSecret)).GetString() == "******");
            using (var config = JsonDocument.Parse(data.GetProperty(nameof(AdvertisementCallbackConfigResponse.ConfigJson)).GetString()!))
            {
                Assert.True(config.RootElement.GetProperty("signingSecret").GetString() == "******");
            }
        }
    }

    private static void AssertStoredCallback(AdvertisementCallbackConfigEntity row, string expected = "test-only-material")
    {
        var encrypted = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable));
        Assert.Equal(encrypted, SecretCrypto.IsEncrypted(row.SigningSecret));
        using (var stored = JsonDocument.Parse(row.ConfigJson))
        {
            var storedSecret = stored.RootElement.GetProperty("signingSecret").GetString();
            Assert.Equal(encrypted, SecretCrypto.IsEncrypted(storedSecret));
            Assert.True(storedSecret == row.SigningSecret);
        }

        if (encrypted)
        {
            Assert.False(row.ConfigJson.Contains(expected, StringComparison.Ordinal));
            Assert.False(row.SigningSecret.Contains(expected, StringComparison.Ordinal));
        }

        Assert.True(SecretCrypto.Decrypt(row.SigningSecret) == expected);
        using (var resolved = JsonDocument.Parse(AdvertisementCallbackConfigCrypto.DecryptConfigJson(row.Provider, row.ConfigJson)))
        {
            Assert.True(resolved.RootElement.GetProperty("signingSecret").GetString() == expected);
        }
    }
}