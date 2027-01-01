using System.Reflection;
using System.Reflection.Metadata;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

internal static class OrderPackageFixture
{
    internal static async Task BindAsync(ISqlSugarClient db, GamePlayerOrderEntity order)
    {
        if (order.ApplicationId <= 0)
        {
            return;
        }

        var package = new GameAppPackageEntity
        {
            ApplicationId = order.ApplicationId, PackageName = Guid.NewGuid().ToString("N"),
            Name = "order", PlatformCode = "ios", PlatformName = "iOS", ChannelCode = "official",
            ChannelName = "Official", PackageVersion = "1", Remark = "", IsEnabled = true
        };
        await db.Insertable(package).ExecuteCommandAsync();
        order.SourcePackageId = order.EffectivePackageId = package.Id;
    }

    /// <summary>
    /// 按实体映射的同一口径判断字符串列是否可空：SugarColumn 显式可空，或引用类型带可空标注。
    /// 测试填充必填字符串时据此跳过可空列，避免唯一索引把多行的空串判成重复。
    /// </summary>
    internal static bool IsNullableString(PropertyInfo property)
    {
        if (property.GetCustomAttribute<SugarColumn>()?.IsNullable == true)
        {
            return true;
        }

        return new NullabilityInfoContext().Create(property).WriteState == NullabilityState.Nullable;
    }
}