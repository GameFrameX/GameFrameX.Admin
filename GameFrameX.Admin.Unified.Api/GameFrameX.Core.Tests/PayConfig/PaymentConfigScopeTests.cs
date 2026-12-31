using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.PayConfig;

public class PaymentConfigScopeTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void BuildScope_RejectsInvalidPackage(long? packageId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GamePaymentConfigService.BuildScope(packageId));
    }

    [Fact]
    public void BuildScope_PackageRequiresNoApplication()
    {
        var scope = GamePaymentConfigService.BuildScope(200);
        Assert.Equal(200, scope.PackageId);
    }

    [Fact]
    public void PickBestConfig_PrefersPackage()
    {
        var configs = new[]
        {
            new GamePaymentConfigEntity { Id = 1, PayChannel = "apple", PackageId = 0 },
            new GamePaymentConfigEntity { Id = 2, PayChannel = "apple", PackageId = 200 },
        };
        Assert.Equal(2, GamePaymentConfigService.PickBestConfig(configs, 200)?.Id);
    }

    [Fact]
    public void PickBestConfig_RejectsDefaultAndOtherPackage()
    {
        var configs = new[]
        {
            new GamePaymentConfigEntity { Id = 1, PayChannel = "apple", PackageId = 0 },
            new GamePaymentConfigEntity { Id = 2, PayChannel = "apple", PackageId = 300 },
        };
        Assert.Null(GamePaymentConfigService.PickBestConfig(configs, 200));
    }

    [Fact]
    public void PackageMatchesScope_RequiresExistingEnabledPackage()
    {
        var package = new GameAppPackageEntity { ApplicationId = 123, IsEnabled = true, IsDeleted = false };
        Assert.True(GamePlayerOrderPaymentPackage.PackageMatchesScope(package));
        Assert.False(GamePlayerOrderPaymentPackage.PackageMatchesScope(null));
        Assert.False(GamePlayerOrderPaymentPackage.PackageMatchesScope(new GameAppPackageEntity { IsEnabled = true }));
        package.IsEnabled = false;
        Assert.False(GamePlayerOrderPaymentPackage.PackageMatchesScope(package));
    }
}
