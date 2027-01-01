using GameFrameX.Core.Service.File;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

[Collection("MenuSeedCatalog")]
public sealed class ManagedFileStaticAccessTests
{
    [Fact]
    public async Task StaticFiles_ExposeOnlyPublicAvatarAndUnmanagedBrandAssets()
    {
        Cache.SqlSugarCache.Configure(new Cache.MemoryCacheService());
        using (var database = PostgresTestDatabase.CreateRequired())
        {
            var config = database.BuildDbConfig("main", false);
            using (var db = new SqlSugarClient(config))
            {
                db.CodeFirst.InitTables<FileEntity>();
                var rows = new[]
                {
                    Row(1001, "Self", "signature"), Row(1002, "Self", "avatar"),
                    Row(1003, "Platform", "file"), Row(1004, "Application", "file"),
                    Row(1005, "Unknown", "file"), Row(1006, "Self", "avatar")
                };
                rows[3].ApplicationId = 42;
                rows[5].IsDeleted = true;
                await db.Insertable(rows).ExecuteCommandAsync();
                foreach (var row in rows)
                {
                    var path = row.Url!;
                    Assert.Equal(row.Id == 1002, await ManagedFileStaticAccess.CanServeAsync(db, path, "https://admin.test" + path));
                }

                Assert.False(await ManagedFileStaticAccess.CanServeAsync(db, "/Upload/999999.png", "https://admin.test/Upload/999999.png"));
                Assert.False(await ManagedFileStaticAccess.CanServeAsync(db, "/Upload/legacy_orders.xlsx", "https://admin.test/Upload/legacy_orders.xlsx"));
                Assert.False(await ManagedFileStaticAccess.CanServeAsync(db, "/Export/gamePlayerOrder/orders_export.xlsx", "https://admin.test/Export/gamePlayerOrder/orders_export.xlsx"));
                Assert.True(await ManagedFileStaticAccess.CanServeAsync(db, "/images/logo.png", "https://admin.test/images/logo.png"));
            }
        }
    }

    private static FileEntity Row(long id, string scope, string source)
    {
        return new FileEntity
        {
            Id = id, FileScope = scope, SourceModule = source, OwnerUserId = scope == "Self" ? 71 : null,
            Url = $"/Upload/{id}.png", IsDeleted = false
        };
    }
}