using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

internal static class OrderPackageFixture
{
    internal static async Task BindAsync(ISqlSugarClient db, GameOrderEntity order)
    {
        if (order.ApplicationId <= 0) { return; }
        var package = new GameAppPackageEntity
        {
            ApplicationId = order.ApplicationId, PackageName = Guid.NewGuid().ToString("N"),
            Name = "order", PlatformCode = "ios", PlatformName = "iOS", ChannelCode = "official",
            ChannelName = "Official", PackageVersion = "1", Remark = "", IsEnabled = true
        };
        await db.Insertable(package).ExecuteCommandAsync();
        order.SourcePackageId = order.EffectivePackageId = package.Id;
    }
}
