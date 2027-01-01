using GameFrameX.Core.Service.File;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>同一静态入口在业务 SQLite 与正式 PostgreSQL 映射下执行公开用途边界。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ManagedFileStaticAccessTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StaticFiles_ExposeOnlyPublicAvatarAndUnmanagedBrandAssets(bool postgres)
    {
        PostgresTestDatabase? isolated = null;
        Cache.SqlSugarCache.Configure(new Cache.MemoryCacheService());
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out isolated, out var reason);
            Skip.IfNot(available, reason);
        }

        using (var ownedDatabase = isolated)
        {
            var sqlitePath = Path.Combine(Path.GetTempPath(), $"gfx_private_files_{Guid.NewGuid():N}.db");
            var config = isolated?.BuildDbConfig("main", false) ?? new GameFrameX.Core.Option.DbConnectionConfig
            {
                ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = $"DataSource={sqlitePath}"
            };
            SqlSugarSetup.SetDbConfig(config);
            try
            {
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
            finally
            {
                if (!postgres)
                {
                    File.Delete(sqlitePath);
                }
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