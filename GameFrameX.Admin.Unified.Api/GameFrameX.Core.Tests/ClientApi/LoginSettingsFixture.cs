using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

internal static class LoginSettingsFixture
{
    public static void Configure(ISqlSugarClient database, long applicationId, long packageId, string grants, long area = 0)
    {
        var enabled = string.Join(",", grants.Split(',').Select(entry => entry.Split(':')[1]).Distinct());
        database.Updateable<ApplicationEntity>().SetColumns(item => item.LoginProviders == enabled)
            .Where(item => item.Id == applicationId).ExecuteCommand();
        database.Updateable<GameAppPackageEntity>()
            .SetColumns(item => new GameAppPackageEntity { LoginGrants = grants, LoginAreaId = area })
            .Where(item => item.Id == packageId && item.ApplicationId == applicationId).ExecuteCommand();
    }
}
