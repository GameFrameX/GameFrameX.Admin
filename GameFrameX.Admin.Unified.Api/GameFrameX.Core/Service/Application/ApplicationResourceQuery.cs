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

    private static ISugarQueryable<GameAreaEntity> Areas(ISqlSugarClient database, long applicationId)
    {
        return database.Queryable<GameAreaEntity>()
            .Where(area => area.ApplicationId == applicationId && area.IsDeleted == false);
    }

    /// <summary>归属校验只排除已删除的区服，停用不影响历史记录的归属。</summary>
    public static Task<bool> ContainsAreaAsync(ISqlSugarClient database, long applicationId, long areaId)
    {
        return Areas(database, applicationId).AnyAsync(area => area.Id == areaId);
    }

    /// <summary>仅对要求大区处于启用状态的入口增加可用性条件。</summary>
    public static ISugarQueryable<GameAreaEntity> EnabledAreas(ISqlSugarClient database, long applicationId)
    {
        return Areas(database, applicationId).Where(area => area.IsEnabled == true);
    }
}
