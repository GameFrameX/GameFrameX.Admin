using System.Reflection;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Apple.Option;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class PaymentOptionSettingSingleMainTests : IDisposable
{
    private readonly ClientApiTestDb _database = new();

    public PaymentOptionSettingSingleMainTests()
    {
        _ = Assembly.Load("GameFrameX.Payment.Apple");
        _database.InitBusinessTables(typeof(GamePaymentConfigEntity));
    }

    [Fact]
    public void NoHttpContext_DoesNotExposePaymentConfiguration()
    {
        _database.SeedPackage(20, "payment.no.context");
        Seed(1, false, 20, "production");
        Seed(2, true, 20, "sandbox");
        var settings = Provider(null).GetOptionSettings<ApplePaymentOptionSetting>("apple").ToList();
        Assert.Empty(settings);
    }

    [Theory]
    [InlineData("sandbox", true)]
    [InlineData("production", false)]
    public void Environment_UsesServerValueAndIgnoresContradictoryHeader(string environment, bool sandbox)
    {
        _database.SeedPackage(20, "payment.environment");
        Seed(1, false, 20, "production");
        Seed(2, true, 20, "sandbox");
        var context = new DefaultHttpContext();
        context.Items[PaymentOptionSettingProvider.PackageIdKey] = 20L;
        context.Request.Headers["GameFrameX-Payment-Env"] = environment;
        context.Items[PaymentOptionSettingProvider.PaymentIsSandboxKey] = !sandbox;
        var setting = Assert.Single(Provider(context).GetOptionSettings<ApplePaymentOptionSetting>("apple"));
        Assert.Equal(!sandbox ? "sandbox" : "production", setting.ApplePaymentSharedSecret);
    }

    [Fact]
    public void ValidPackage_OverridesApplicationDefault_AndDisabledPackageIsRejected()
    {
        var package = _database.SeedPackage(20, "com.example.package");
        _database.SeedPackage(30, "com.example.other");

        Seed(2, false, 20, "package");
        Seed(3, false, 30, "other");
        var context = new DefaultHttpContext();
        context.Items[PaymentOptionSettingProvider.PackageIdKey] = 20L;
        Assert.Equal("package", Provider(context).GetOptionSetting<ApplePaymentOptionSetting>("apple").ApplePaymentSharedSecret);

        package.IsEnabled = false;
        _database.MainDb.Updateable(package).ExecuteCommand();
        Assert.Empty(Provider(context).GetOptionSettings<ApplePaymentOptionSetting>("apple"));
    }

    [Fact]
    public void DisabledConfiguration_IsNeverReturned()
    {
        _database.SeedPackage(20, "payment.disabled");
        Seed(1, false, 20, "disabled");
        _database.MainDb.Updateable<GamePaymentConfigEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 1).ExecuteCommand();
        Assert.Empty(Provider(_database.CreateHttpContext(20)).GetOptionSettings("apple"));
    }

    [Fact]
    public void ApplicationDefault_CannotLeakIntoAnotherApplicationsPackage()
    {
        _database.SeedPackage(20, "payment.a");
        _database.SeedApplication(8_000_000_002, "payment-b");
        _database.SeedPackage(30, "payment.b", 8_000_000_002);
        Seed(1, false, 20, "application-a");
        Seed(2, false, 30, "application-b", 8_000_000_002);
        var context = _database.CreateHttpContext(20);
        Assert.Equal("application-a", Assert.Single(Provider(context).GetOptionSettings<ApplePaymentOptionSetting>("apple")).ApplePaymentSharedSecret);
        context.Items[PaymentOptionSettingProvider.PackageIdKey] = 30L;
        Assert.Equal("application-b", Assert.Single(Provider(context).GetOptionSettings<ApplePaymentOptionSetting>("apple")).ApplePaymentSharedSecret);
    }

    [Fact]
    public void VerifiedApplication_RequiresExplicitPackage_AndRejectsForeignPackage()
    {
        _database.SeedPackage(20, "payment.a");
        _database.SeedApplication(8_000_000_002, "payment-b");
        _database.SeedPackage(30, "payment.b", 8_000_000_002);
        _database.InitBusinessTables(typeof(AppSignatureKeyEntity));
        _database.MainDb.Insertable(new AppSignatureKeyEntity { Kid = "payment-test", Secret = "test-key", ApplicationId = _database.TestApplication.Id, IsEnabled = true, IsDeleted = false }).ExecuteCommand();
        Seed(1, false, 20, "application-a");
        var context = _database.CreateHttpContext();
        var key = _database.MainDb.Queryable<AppSignatureKeyEntity>().Single(x => x.Kid == "payment-test");
        context.Items[GameFrameX.Core.Middleware.ApplicationRuntimeResolver.VerifiedSignatureKeyItem] = new GameFrameX.Core.Middleware.VerifiedSignatureKey(key.Id, key.ApplicationId, key.Kid);
        // 缺分包不再回退到应用唯一启用分包：支付配置按分包定位，缺分包读不到配置。
        Assert.Empty(Provider(context).GetOptionSettings("apple"));
        context.Items[PaymentOptionSettingProvider.PackageIdKey] = 30L;
        Assert.Empty(Provider(context).GetOptionSettings("apple"));
        context.Items[PaymentOptionSettingProvider.PackageIdKey] = 20L;
        Assert.Single(Provider(context).GetOptionSettings("apple"));
        _database.SeedPackage(40, "payment.a.second");
        // 分包显式给定后不再受"应用唯一启用分包"回退影响。
        Assert.Single(Provider(context).GetOptionSettings("apple"));
    }

    private PaymentOptionSettingProvider Provider(HttpContext? context)
    {
        return new PaymentOptionSettingProvider(_database.MainDb, new HttpContextAccessor { HttpContext = context });
    }

    private void Seed(long id, bool sandbox, long packageId, string secret, long? applicationId = null)
    {
        _database.MainDb.Insertable(new GamePaymentConfigEntity
        {
            ApplicationId = applicationId ?? _database.TestApplication.Id,
            Id = id, PayChannel = "apple", IsSandbox = sandbox, PackageId = packageId,
            ConfigJson = "{\"ApplePaymentSharedSecret\":\"" + secret + "\"}", IsEnabled = true,
        }).ExecuteCommand();
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
