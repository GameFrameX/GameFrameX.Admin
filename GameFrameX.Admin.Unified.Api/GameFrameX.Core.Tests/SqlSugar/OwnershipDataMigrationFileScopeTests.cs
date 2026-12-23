using System.Text.Json;
using GameFrameX.Application.OwnershipMigration;
using GameFrameX.Application.OwnershipMigration.Data;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using Microsoft.Extensions.Configuration;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
/// 存量 <c>file_entity</c> 历史行默认阻断契约与显式归类映射（PG + SQLite 双提供者）验证。
/// </summary>
public sealed class OwnershipDataMigrationFileScopeTests
{
    private static readonly OwnershipMigrationContext Target = new(915001);

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyFilesWithoutMap_BlockInspectAndApply_AndPartialMapStillBlocksUnmappedRows(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            SeedLegacyFiles(db, includeOwnershipColumns: false);
            var before = FileSnapshot(db);

            var defaultMigration = new OwnershipDataMigration();
            var defaultInspect = defaultMigration.Inspect(db, Target);
            Assert.True(defaultInspect.HasBlockingDifferences);
            Assert.Equal(3, defaultInspect.Differences.Count(d => d.Table == "file_entity" && d.Code == "UnknownFileScope" && d.Blocking));
            Assert.Throws<InvalidOperationException>(() => defaultMigration.Apply(db, Target));
            Assert.Equal(before, FileSnapshot(db));

            var partialMap = new OwnershipFileScopeMap(new[]
            {
                new OwnershipFileScopeMap.Entry(1001, "Application", "file"),
                new OwnershipFileScopeMap.Entry(1002, "Platform", "file"),
            });
            var partialMigration = new OwnershipDataMigration(partialMap);
            var partialInspect = partialMigration.Inspect(db, Target);
            Assert.True(partialInspect.HasBlockingDifferences);
            Assert.Contains(partialInspect.Differences, d => d.Table == "file_entity" && d.Key == "1003" && d.Code == "UnknownFileScope" && d.Blocking);
            Assert.Equal(2, partialInspect.Differences.Count(d => d.Table == "file_entity" && d.Code == "FileScopeClassified" && !d.Blocking));
            Assert.Throws<InvalidOperationException>(() => partialMigration.Apply(db, Target));
            Assert.Equal(before, FileSnapshot(db));
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitFileScopeMap_ClassifiesAllThreeScopes_SatisfiesSchemaCheck_AndIsIdempotent(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            SeedLegacyFiles(db, includeOwnershipColumns: false);
            var before = FileSnapshot(db);

            var map = OwnershipFileScopeMap.Parse(@"{
          ""files"": [
            { ""fileId"": 1001, ""fileScope"": ""Application"", ""sourceModule"": ""gameMail"" },
            { ""fileId"": 1002, ""fileScope"": ""Platform"", ""sourceModule"": ""file"" },
            { ""fileId"": 1003, ""fileScope"": ""Self"", ""sourceModule"": ""avatar"", ""ownerUserId"": 7001 }
          ]
        }");
            var migration = new OwnershipDataMigration(map);
            var inspected = migration.Inspect(db, Target);
            Assert.False(inspected.HasBlockingDifferences);
            Assert.Equal(3, inspected.Differences.Count(d => d.Table == "file_entity" && d.Code == "FileScopeClassified" && !d.Blocking));
            Assert.Equal(before, FileSnapshot(db));

            var schema = new OwnershipMigrationSchema();
            db.Ado.BeginTran();
            try
            {
                schema.Prepare(db);
                migration.Apply(db, Target);
                var afterFirst = FileSnapshot(db);
                migration.Apply(db, Target);
                Assert.Equal(afterFirst, FileSnapshot(db));

                var verifiedWithMap = migration.Verify(db, Target);
                Assert.False(verifiedWithMap.HasBlockingDifferences);
                var verifiedWithoutMap = new OwnershipDataMigration().Verify(db, Target);
                Assert.False(verifiedWithoutMap.HasBlockingDifferences);

                schema.Complete(db);
                Assert.DoesNotContain(schema.Verify(db).Differences, d => d.Table == "file_entity" && d.Blocking);
                db.Ado.CommitTran();
            }
            catch
            {
                db.Ado.RollbackTran();
                throw;
            }

            Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM file_entity WHERE id=1001 AND file_scope='Application' AND application_id=915001 AND source_module='gameMail' AND owner_user_id IS NULL"));
            Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM file_entity WHERE id=1002 AND file_scope='Platform' AND application_id IS NULL AND source_module='file' AND owner_user_id IS NULL"));
            Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM file_entity WHERE id=1003 AND file_scope='Self' AND application_id IS NULL AND source_module='avatar' AND owner_user_id=7001"));

            var conflictingMap = new OwnershipFileScopeMap(new[]
            {
                new OwnershipFileScopeMap.Entry(1001, "Platform", "file"),
            });
            var conflictResult = new OwnershipDataMigration(conflictingMap).Verify(db, Target);
            Assert.Contains(conflictResult.Differences, d => d.Table == "file_entity" && d.Key == "1001" && d.Code == "ConflictingFileScope" && d.Blocking);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidOrConflictingFileMappings_AreBlockedWithoutWrites(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            SeedLegacyFiles(db, includeOwnershipColumns: true);
            db.Ado.ExecuteCommand("UPDATE file_entity SET file_scope='Platform',application_id=NULL,source_module='file',owner_user_id=NULL WHERE id=1002");
            var before = FileSnapshot(db);

            var badMap = new OwnershipFileScopeMap(new[]
            {
                new OwnershipFileScopeMap.Entry(1001, "Application", "file", ApplicationId: 999999),
                new OwnershipFileScopeMap.Entry(1002, "Application", "file"),
                new OwnershipFileScopeMap.Entry(1003, "Self", "signature", OwnerUserId: 999999),
                new OwnershipFileScopeMap.Entry(9999, "Platform", "file"),
            });
            var migration = new OwnershipDataMigration(badMap);
            var inspect = migration.Inspect(db, Target);
            Assert.Contains(inspect.Differences, d => d.Table == "file_entity" && d.Key == "1001" && d.Code == "ConflictingApplication" && d.Blocking);
            Assert.Contains(inspect.Differences, d => d.Table == "file_entity" && d.Key == "1002" && d.Code == "ConflictingFileScope" && d.Blocking);
            Assert.Contains(inspect.Differences, d => d.Table == "file_entity" && d.Key == "1003" && d.Code == "DanglingFileOwner" && d.Blocking);
            Assert.Contains(inspect.Differences, d => d.Table == "file_entity" && d.Key == "9999" && d.Code == "UnknownMappedFile" && d.Blocking);
            Assert.Throws<InvalidOperationException>(() => migration.Apply(db, Target));
            Assert.Equal(before, FileSnapshot(db));
        }
    }

    [Fact]
    public void FileScopeMapParser_RejectsMalformedAndUnsafeInputs()
    {
        Assert.Same(OwnershipFileScopeMap.Empty, OwnershipFileScopeMap.Load(null));
        Assert.Same(OwnershipFileScopeMap.Empty, OwnershipFileScopeMap.Load("   "));
        Assert.Throws<ArgumentException>(() => OwnershipFileScopeMap.Load("relative/file-map.json"));
        Assert.Throws<ArgumentException>(() => OwnershipFileScopeMap.Load(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json")));

        var badPayloads = new[]
        {
            "[]-invalid",
            "{}",
            @"[{""fileId"":0,""fileScope"":""Platform"",""sourceModule"":""file""}]",
            @"[{""fileId"":1,""fileScope"":""Unknown"",""sourceModule"":""file""}]",
            @"[{""fileId"":1,""fileScope"":""Platform"",""sourceModule"":""gameMail""}]",
            @"[{""fileId"":1,""fileScope"":""Platform"",""sourceModule"":""file"",""ownerUserId"":10}]",
            @"[{""fileId"":1,""fileScope"":""Platform"",""sourceModule"":""file"",""applicationId"":915001}]",
            @"[{""fileId"":1,""fileScope"":""Self"",""sourceModule"":""file"",""ownerUserId"":10}]",
            @"[{""fileId"":1,""fileScope"":""Self"",""sourceModule"":""avatar""}]",
            @"[{""fileId"":1,""fileScope"":""Self"",""sourceModule"":""avatar"",""ownerUserId"":10,""applicationId"":915001}]",
            @"[{""fileId"":1,""fileScope"":""Application"",""sourceModule"":""bad-module""}]",
            @"[{""fileId"":1,""fileScope"":""Application"",""sourceModule"":""file"",""ownerUserId"":10}]",
            @"[{""fileId"":1,""fileScope"":""Application"",""sourceModule"":""file""},{""fileId"":1,""fileScope"":""Platform"",""sourceModule"":""file""}]",
            @"[{""fileId"":1,""fileScope"":""Platform"",""sourceModule"":""file"",""extraField"":1}]",
        };
        foreach (var payload in badPayloads)
            { Assert.Throws<ArgumentException>(() => OwnershipFileScopeMap.Parse(payload)); }
    }

    [Fact]
    public void MigrationCommand_SupportsMigrationFileScopeMapFile_AndRemainsFailClosedByDefault()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"ownership-file-cmd-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        var dbPath = Path.Combine(tempDirectory, "legacy.db");
        var mapPath = Path.Combine(tempDirectory, "file-scope-map.json");
        var previousExitCode = Environment.ExitCode;
        try
        {
            var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = $"Data Source={dbPath}" };
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                SeedLegacyFiles(db, includeOwnershipColumns: false);
            }

            File.WriteAllText(mapPath, @"[
              { ""fileId"": 1001, ""fileScope"": ""Application"", ""sourceModule"": ""file"" },
              { ""fileId"": 1002, ""fileScope"": ""Platform"", ""sourceModule"": ""file"" },
              { ""fileId"": 1003, ""fileScope"": ""Self"", ""sourceModule"": ""signature"", ""ownerUserId"": 7002 }
            ]");

            var blockedReport = Path.Combine(tempDirectory, "simulate-blocked.json");
            Assert.True(OwnershipMigrationCommand.TryRun(BuildCommandConfig(dbPath, "simulate", blockedReport)));
            Assert.Equal(2, Environment.ExitCode);
            using (var document = JsonDocument.Parse(File.ReadAllText(blockedReport)))
            {
                Assert.Contains(document.RootElement.GetProperty("Result").GetProperty("Differences").EnumerateArray(),
                    item => item.GetProperty("Code").GetString() == "UnknownFileScope" && item.GetProperty("Blocking").GetBoolean());
            }

            var simulateReport = Path.Combine(tempDirectory, "simulate-mapped.json");
            Assert.True(OwnershipMigrationCommand.TryRun(BuildCommandConfig(dbPath, "simulate", simulateReport, mapPath)));
            Assert.Equal(0, Environment.ExitCode);
            using (var document = JsonDocument.Parse(File.ReadAllText(simulateReport)))
            {
                var differences = document.RootElement.GetProperty("Result").GetProperty("Differences").EnumerateArray().ToList();
                Assert.DoesNotContain(differences, item => item.GetProperty("Blocking").GetBoolean());
                Assert.Equal(3, differences.Count(item => item.GetProperty("Code").GetString() == "FileScopeClassified"));
            }

            var badMapReport = Path.Combine(tempDirectory, "simulate-bad-map.json");
            Assert.True(OwnershipMigrationCommand.TryRun(BuildCommandConfig(dbPath, "simulate", badMapReport, "relative-bad.json")));
            Assert.Equal(2, Environment.ExitCode);
        }
        finally
        {
            Environment.ExitCode = previousExitCode;
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempDirectory)) { Directory.Delete(tempDirectory, true); }
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Coordinator_AppliesExplicitFileScopeMap_Commits_AndRepeatedApplyIsIdempotent(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            SeedLegacyFiles(db, includeOwnershipColumns: false);
            db.Ado.ExecuteCommand("CREATE TABLE game_user_entity(id bigint PRIMARY KEY);");

            var map = new OwnershipFileScopeMap(new[]
            {
                new OwnershipFileScopeMap.Entry(1001, "Application", "file"),
                new OwnershipFileScopeMap.Entry(1002, "Platform", "file"),
                new OwnershipFileScopeMap.Entry(1003, "Self", "avatar", OwnerUserId: 7001),
            });
            var coordinator = new OwnershipMigrationCoordinator(new FileOnlySchema(), new OwnershipDataMigration(map), new GameFrameX.Application.OwnershipMigration.Grants.OwnershipGrantMigration());
            var before = FileSnapshot(db);

            var simulated = coordinator.Run(db, "simulate", Target.ApplicationId);
            Assert.False(simulated.Result.HasBlockingDifferences);
            Assert.Equal(3, simulated.Result.Differences.Count(d => d.Code == "FileScopeClassified" && !d.Blocking));
            Assert.Equal(before, FileSnapshot(db));

            var applied = coordinator.Run(db, "apply", Target.ApplicationId, writesPaused: true, backupId: "file-scope-backup");
            Assert.True(applied.Committed);
            Assert.True(applied.CanSwitch);
            Assert.False(applied.Result.HasBlockingDifferences);
            var afterApply = FileSnapshot(db);

            var verifiedWithoutMap = new OwnershipMigrationCoordinator(new FileOnlySchema(), new OwnershipDataMigration(), new GameFrameX.Application.OwnershipMigration.Grants.OwnershipGrantMigration())
                .Run(db, "verify", Target.ApplicationId);
            Assert.True(verifiedWithoutMap.CanSwitch);
            Assert.False(verifiedWithoutMap.Committed);
            Assert.False(verifiedWithoutMap.Result.HasBlockingDifferences);

            var repeated = coordinator.Run(db, "apply", Target.ApplicationId, writesPaused: true, backupId: "file-scope-backup");
            Assert.True(repeated.CanSwitch);
            Assert.False(repeated.Committed);
            Assert.False(repeated.Result.HasBlockingDifferences);
            Assert.Equal(afterApply, FileSnapshot(db));
            if (postgres)
            {
                // 两张旧账号表起初没有账号类型列。后补该列后，授权写入仍须推进已安装的代次。
                foreach (var table in new[] { "user_entity", "system_user_entity" })
                {
                    var beforeRevision = db.Ado.GetLong(AuthorizationRevisionSchema.ReadSql);
                    db.Ado.ExecuteCommand($"ALTER TABLE {table} ADD COLUMN account_type integer");
                    db.Ado.ExecuteCommand($"UPDATE {table} SET account_type=1");
                    Assert.True(db.Ado.GetLong(AuthorizationRevisionSchema.ReadSql) > beforeRevision);
                }
            }

        }
    }

    private static IConfiguration BuildCommandConfig(string dbPath, string mode, string reportPath, string? fileScopeMap = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["OwnershipMigration"] = mode,
            ["MigrationApplicationId"] = "915001",
            ["MigrationReport"] = reportPath,
            ["DbConnection:ConfigId"] = "main",
            ["DbConnection:DbType"] = "Sqlite",
            ["DbConnection:ConnectionString"] = $"Data Source={dbPath}",
        };
        if (fileScopeMap is not null) { values["MigrationFileScopeMap"] = fileScopeMap; }
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static void SeedLegacyFiles(ISqlSugarClient db, bool includeOwnershipColumns)
    {
        db.Ado.ExecuteCommand(@"
CREATE TABLE user_entity(id bigint PRIMARY KEY, is_enabled boolean, is_deleted boolean);
CREATE TABLE system_user_entity(id bigint PRIMARY KEY, is_enabled boolean, is_deleted boolean);
INSERT INTO user_entity VALUES(7001, true, false);
INSERT INTO system_user_entity VALUES(7002, true, false);");
        if (includeOwnershipColumns)
        {
            db.Ado.ExecuteCommand(@"
CREATE TABLE file_entity(id bigint PRIMARY KEY, storage_config_id bigint, file_name text, file_md5 text, size_kb text, application_id bigint, file_scope text, source_module text, owner_user_id bigint);
INSERT INTO file_entity VALUES
(1001, 1, 'mail-attachment.png', 'md5-1001', '12', NULL, NULL, NULL, NULL),
(1002, 1, 'platform-manual.pdf', 'md5-1002', '24', NULL, '', NULL, NULL),
(1003, 1, 'user-avatar.png', 'md5-1003', '8', NULL, 'Unknown', NULL, NULL);");
        }
        else
        {
            db.Ado.ExecuteCommand(@"
CREATE TABLE file_entity(id bigint PRIMARY KEY, storage_config_id bigint, file_name text, file_md5 text, size_kb text);
INSERT INTO file_entity VALUES
(1001, 1, 'mail-attachment.png', 'md5-1001', '12'),
(1002, 1, 'platform-manual.pdf', 'md5-1002', '24'),
(1003, 1, 'user-avatar.png', 'md5-1003', '8');");
        }
    }

    private static TestDatabase CreateDatabase(bool postgres)
    {
        PostgresTestDatabase? pg = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out pg, out var reason);
            Skip.IfNot(available, reason);
        }
        var config = postgres
            ? pg!.BuildDbConfig("main", false)
            : new ConnectionConfig { ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = "Data Source=:memory:", IsAutoCloseConnection = false };
        return new TestDatabase(OwnershipMigrationDatabaseGate.Open(config), pg);
    }

    private static long Scalar(ISqlSugarClient db, string sql) => Convert.ToInt64(db.Ado.GetScalar(sql));

    private static string FileSnapshot(ISqlSugarClient db) => JsonSerializer.Serialize(
        db.Ado.GetDataTable("SELECT * FROM file_entity ORDER BY id").Rows.Cast<global::System.Data.DataRow>().Select(row => row.ItemArray));

    private sealed class TestDatabase : IDisposable
    {
        public SqlSugarClient Db { get; }
        private readonly PostgresTestDatabase? _postgres;
        public TestDatabase(SqlSugarClient db, PostgresTestDatabase? postgres) { Db = db; _postgres = postgres; }
        public void Dispose() { Db.Dispose(); _postgres?.Dispose(); }
    }

    private sealed class FileOnlySchema : IOwnershipMigrationSchema
    {
        private readonly OwnershipMigrationSchema inner = new();
        public OwnershipMigrationResult Prepare(ISqlSugarClient db) => inner.Prepare(db);
        public void Complete(ISqlSugarClient db) => inner.Complete(db);
        public OwnershipMigrationResult Verify(ISqlSugarClient db)
        {
            var full = inner.Verify(db);
            var filtered = new OwnershipMigrationResult();
            filtered.Differences.AddRange(full.Differences.Where(d => d.Table == "file_entity"));
            return filtered;
        }
    }
}
