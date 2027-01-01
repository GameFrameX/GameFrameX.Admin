using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Business.Game.Resource;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

// 实体名即表名：物理表名由实体类名（或 [SugarTable] 声明的表名）下划线化得到，
// 平台表以 System、全局定义表以 Global 开头，由此决定 system_ / global_ 物理前缀。
public class EntityTableNameAlignmentTests
{
    /// <summary>
    /// 实体类名按 UtilMethods.ToUnderLine 转换后必须等于真实物理表名。
    /// </summary>
    [Fact]
    public void AllEntities_ClassNameUnderlinedEqualsPhysicalTableName()
    {
        var failures = EntityTypes()
            .Select(type => new
            {
                Type = type,
                Expected = UtilMethods.ToUnderLine(type.Name),
                Actual = EntityTableMetadata.Names[type]
            })
            .Where(item => !string.Equals(item.Expected, item.Actual, StringComparison.Ordinal))
            .Select(item => $"{item.Type.Name}|className={item.Expected}|physical={item.Actual}")
            .ToList();

        Assert.Empty(failures);
    }

    [Fact]
    public void GameGoodsEntityFamily_UsesGameAppPrefixAndEntitySuffix()
    {
        var entityTypes = new[]
        {
            typeof(GameAppPackageEntity),
            typeof(GameAppOpenAccessEntity),
            typeof(GameAppAssetPackageEntity),
            typeof(GameAppAssetPackageVersionEntity),
            typeof(GameAppAssetPackageVersionHistoryEntity),
            typeof(GameAppRemoteConfigEntity),
            typeof(GameAppRemoteConfigKeyEntity),
            typeof(GameAppRemoteConfigModeEntity),
            typeof(GameAppReleaseVersionEntity),
            typeof(GameAppVersionDefinitionEntity)
        };

        var failures = entityTypes
            .Where(type => !type.Name.StartsWith("GameApp", StringComparison.Ordinal)
                           || !type.Name.EndsWith("Entity", StringComparison.Ordinal))
            .Select(type => type.Name)
            .ToList();

        Assert.Empty(failures);
    }

    private static IEnumerable<Type> EntityTypes()
    {
        return typeof(SystemUserEntity).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                           && type.IsDefined(typeof(SugarTable), false));
    }
}