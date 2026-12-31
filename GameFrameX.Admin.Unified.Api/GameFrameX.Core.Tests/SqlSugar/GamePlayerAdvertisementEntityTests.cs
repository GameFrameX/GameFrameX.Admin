using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>角色广告索引必须在无作用域列的真实表上成功创建。</summary>
public sealed class GamePlayerAdvertisementEntityTests : IDisposable
{
    private readonly PostgresTestDatabase _database = PostgresTestDatabase.CreateRequired();
    private readonly SqlSugarScope _db;

    public GamePlayerAdvertisementEntityTests()
    {
        var config = _database.BuildDbConfig("main", false);
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _db = new SqlSugarScope(config);
    }

    [Fact]
    public void InitTables_AcceptsBusinessIndexesWithoutLegacyScopeColumns()
    {
        _db.CodeFirst.InitTables(typeof(GamePlayerAdvertisementEntity));

        var columns = _db.EntityMaintenance.GetEntityInfo<GamePlayerAdvertisementEntity>().Columns;
        Assert.DoesNotContain(columns, c => c.PropertyName is "AppId"); // c406-keep（负向断言：旧应用作用域字段不得回归）
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }
}
