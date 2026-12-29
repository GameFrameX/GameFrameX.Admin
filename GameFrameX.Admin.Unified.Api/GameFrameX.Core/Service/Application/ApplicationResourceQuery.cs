using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Service.Application;

/// <summary>按已验证的应用限定可用资源。调用方负责验证凭证和动作权限。</summary>
public static class ApplicationResourceQuery
{
    public static ISugarQueryable<GameAppPackageEntity> EnabledPackages(ISqlSugarClient database, long applicationId)
    {
        return database.Queryable<GameAppPackageEntity>()
            .Where(package => package.ApplicationId == applicationId && package.IsEnabled == true && package.IsDeleted == false);
    }

    public static ISugarQueryable<GameAreaEntity> EnabledAreas(ISqlSugarClient database, long applicationId)
    {
        return database.Queryable<GameAreaEntity>()
            .Where(area => area.ApplicationId == applicationId && area.IsEnabled == true && area.IsDeleted == false);
    }
}
