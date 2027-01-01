using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Tests.ClientApi;

[Collection("MenuSeedCatalog")]
public sealed class PaymentConfigVersionTests
{
    [Fact]
    public async Task MerchantChange_PreservesEncryptedVersionAndOriginalPaymentKey()
    {
        var oldKey = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);
        try
        {
            using (var db = ClientApiTestDb.CreatePostgres())
            {
                db.InitBusinessTables(typeof(GamePaymentConfigEntity), typeof(GamePaymentConfigVersionEntity));
                var package = db.SeedPackage(7001, "mini.game");
                var app = package.ApplicationId;
                var channel = WeChatMiniGameDeliveryTests.Options("sandbox", app);
                var config = new GamePaymentConfigEntity
                {
                    Id = 501, PackageId = 7001, ApplicationId = app,
                    PayChannel = "wechatminigame", IsSandbox = true, IsEnabled = true, IsDeleted = false, Remark = ""
                };
                Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, null);
                Assert.Throws<InvalidOperationException>(() => PaymentConfigCrypto.EncryptConfigJson(config.PayChannel, JsonSerializer.Serialize(channel)));
                Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "offline-test-only");

                async Task Publish()
                {
                    var json = JsonSerializer.Serialize(channel);
                    config.ConfigJson = PaymentConfigCrypto.EncryptConfigJson(config.PayChannel, json);
                    Assert.True(SecretCrypto.IsEncrypted(config.ConfigJson));
                    var result = await db.MainDb.Ado.UseTranAsync(async () =>
                    {
                        if (config.CurrentVersionId == null)
                        {
                            await db.MainDb.Insertable(config).ExecuteCommandAsync();
                        }
                        else
                        {
                            await db.MainDb.Updateable(config).ExecuteCommandAsync();
                        }

                        await PaymentVersions.PublishAsync(db.MainDb, config, json);
                    });
                    Assert.True(result.IsSuccess, result.ErrorMessage);
                }

                await Publish();
                var source = new DatabaseMiniGameOptions(db.MainDb);
                source.ValidateStartup();
                Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, null);
                Assert.Throws<InvalidOperationException>(source.ValidateStartup);
                Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "offline-test-only");
                // 模拟旧库绕过发布检查写入另一环境。启动必须读两个实际版本并拒绝共享凭据冲突。
                await db.MainDb.Ado.BeginTranAsync();
                try
                {
                    var release = WeChatMiniGameDeliveryTests.Options("release", app);
                    var json = JsonSerializer.Serialize(release);
                    var peer = new GamePaymentConfigEntity
                    {
                        Id = 502, PackageId = 7001, ApplicationId = app,
                        PayChannel = "wechatminigame", IsSandbox = false, IsEnabled = true, IsDeleted = false, Remark = "",
                        ConfigJson = PaymentConfigCrypto.EncryptConfigJson(config.PayChannel, json)
                    };
                    await db.MainDb.Insertable(peer).ExecuteCommandAsync();
                    await PaymentVersions.PublishAsync(db.MainDb, peer, json);
                    source.ValidateStartup();
                    release.MessagePushToken = "different-token";
                    var cipher = PaymentConfigCrypto.EncryptConfigJson(peer.PayChannel, JsonSerializer.Serialize(release));
                    await db.MainDb.Updateable<GamePaymentConfigVersionEntity>().SetColumns(v => v.ConfigJson == cipher)
                        .Where(v => v.ConfigId == peer.Id).ExecuteCommandAsync();
                    var conflict = Assert.Throws<InvalidOperationException>(source.ValidateStartup);
                    Assert.Contains("凭据不一致", conflict.Message);
                }
                finally
                {
                    await db.MainDb.Ado.RollbackTranAsync();
                }

                await db.MainDb.Ado.BeginTranAsync();
                try
                {
                    var duplicate = new GamePaymentConfigEntity
                    {
                        Id = 503, PackageId = 7003, ApplicationId = app,
                        PayChannel = "wechatminigame", IsSandbox = true, IsEnabled = true, IsDeleted = false, Remark = "",
                        ConfigJson = config.ConfigJson
                    };
                    db.SeedPackage(7003, "mini.duplicate");
                    await db.MainDb.Insertable(duplicate).ExecuteCommandAsync();
                    await PaymentVersions.PublishAsync(db.MainDb, duplicate, JsonSerializer.Serialize(channel));
                    Assert.Contains("多个分包", Assert.Throws<InvalidOperationException>(source.ValidateStartup).Message);
                }
                finally
                {
                    await db.MainDb.Ado.RollbackTranAsync();
                }

                var original = source.FindPayment(app, 7001, "sandbox");
                Assert.NotNull(original);
                channel.MessagePushToken = "rotated-token";
                channel.AppKey = "second-key";
                channel.OfferId = "second-merchant";
                await Publish();
                var current = source.FindPayment(app, 7001, "sandbox");
                Assert.NotNull(current);
                Assert.NotEqual(original.VersionId, current.VersionId);
                Assert.Equal("second-key", current.AppKey);
                Assert.Equal(original.AppKey, source.FindBound(app, 7001, 7001, "sandbox", original.VersionId)?.AppKey);
                Assert.Null(source.FindBound(app, 7001, 7001, "release", original.VersionId));
                Assert.Null(source.FindBound(app, 7001, 7002, "sandbox", original.VersionId));
                db.InitBusinessTables(typeof(GamePlayerOrderEntity));
                var order = WeChatMiniGameDeliveryTests.NewOrder();
                order.ApplicationId = app;
                order.CatalogVersion = order.ProductType = order.GrantDigest = "fixture";
                order.Content = "{}";
                order.ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 300;
                order.PaymentConfigVersionId = order.ChannelConfigRevision = original.VersionId;
                order.MerchantScope = original.MerchantScope;
                await db.MainDb.Insertable(order).ExecuteCommandAsync();
                var push = source.PushCredentials(app, 7001).ToArray();
                Assert.Contains(push, x => x.MessagePushToken == original.MessagePushToken);
                Assert.Contains(push, x => x.MessagePushToken == current.MessagePushToken);
                Assert.All(push, x => Assert.True(string.IsNullOrEmpty(x.AppKey)));
                await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(o => o.ExpiresAt == 1).Where(o => o.Id == order.Id).ExecuteCommandAsync();
                Assert.DoesNotContain(source.PushCredentials(app, 7001), x => x.MessagePushToken == original.MessagePushToken);
                package.PackageKind = PackageKindEnum.Master;
                await db.MainDb.Updateable(package).ExecuteCommandAsync();
                var child = db.SeedPackage(7002, "child");
                child.ParentPackageId = 7001;
                child.PackageKind = PackageKindEnum.Derived;
                child.PlatformInheritanceMode = InheritanceModeEnum.Inherit;
                await db.MainDb.Updateable(child).ExecuteCommandAsync();
                Assert.Equal(7001, source.FindPayment(app, 7002, "sandbox")?.EffectivePackageId);
                Assert.NotEqual(current.MerchantScope, source.FindPayment(app, 7002, "sandbox")?.MerchantScope);
                child.PlatformInheritanceMode = InheritanceModeEnum.Disable;
                await db.MainDb.Updateable(child).ExecuteCommandAsync();
                Assert.Null(source.FindPayment(app, 7002, "sandbox"));
                db.InitBusinessTables(typeof(GamePlayerOrderEntity));
                await Assert.ThrowsAsync<InvalidOperationException>(() => PaymentVersions.RevokeAsync(db.MainDb, app, config.Id, current.VersionId));
                var revoke = await db.MainDb.Ado.UseTranAsync(() => PaymentVersions.RevokeAsync(db.MainDb, app, config.Id, current.VersionId));
                Assert.True(revoke.IsSuccess, revoke.ErrorMessage);
                var disabled = db.MainDb.Queryable<GamePaymentConfigEntity>().ClearFilter().Single(c => c.Id == config.Id);
                Assert.Null(disabled.CurrentVersionId);
                Assert.False(disabled.IsEnabled);
                Assert.Null(source.FindBound(app, 7001, 7001, "sandbox", current.VersionId));
                Assert.Equal(original.AppKey, source.FindBound(app, 7001, 7001, "sandbox", original.VersionId)?.AppKey);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, oldKey);
        }
    }
}