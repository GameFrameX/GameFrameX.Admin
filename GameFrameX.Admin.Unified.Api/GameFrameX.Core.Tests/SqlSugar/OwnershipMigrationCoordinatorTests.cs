using GameFrameX.Application.OwnershipMigration;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>维护事务的可见行为：无应用表模拟、失败回滚、重试幂等与旧库启动拒绝。</summary>
public sealed class OwnershipMigrationCoordinatorTests : IDisposable
{
    private string? _sqlitePath;

    private string SqlitePath => _sqlitePath ??= Path.Combine(Path.GetTempPath(), $"ownership-lead-{Guid.NewGuid():N}.db");
    private ConnectionConfig Config => new() { ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = $"Data Source={SqlitePath}" };
    private SqlSugarClient Open() => OwnershipMigrationDatabaseGate.Open(Config);

    [Fact]
    public void SimulateWithoutApplicationTable_DoesNotCreateTablesOrChangeRows()
    {
        using (var db = Open())
        {
            db.Ado.ExecuteCommand("CREATE TABLE legacy (id bigint PRIMARY KEY, value integer NOT NULL); INSERT INTO legacy VALUES (11,0)");
            var report = Coordinator().Run(db, "simulate", 71);
            Assert.False(report.Result.HasBlockingDifferences);
            Assert.Equal("legacy", report.Classification);
            Assert.Contains(report.Result.Differences, item => item.Code == "TARGET_WILL_BE_CREATED");
            Assert.Equal(new[] { "legacy" }, OwnershipMigrationDatabaseGate.Tables(db));
            Assert.Equal(0, db.Ado.GetInt("SELECT value FROM legacy"));
        }
    }

    [Fact]
    public void FailedBackfill_RollsBackSchemaAndRows_ThenRetryAndSecondApplyAreSafe()
    {
        using (var db = Open())
        {
            db.Ado.ExecuteCommand("CREATE TABLE legacy (id bigint PRIMARY KEY, value integer NOT NULL); INSERT INTO legacy VALUES (11,0)");
            Assert.Throws<InvalidOperationException>(() => Coordinator(fail: true).Run(db, "apply", 71, true, "backup"));
            Assert.Equal(new[] { "legacy" }, OwnershipMigrationDatabaseGate.Tables(db));
            Assert.Equal(0, db.Ado.GetInt("SELECT value FROM legacy"));
            var report = Coordinator().Run(db, "apply", 71, true, "backup");
            Assert.True(report.Committed);
            Assert.Equal(71, OwnershipMigrationDatabaseGate.CompletedApplication(db));
            Assert.Equal(1, db.Ado.GetInt("SELECT COUNT(*) FROM application_entity WHERE id=71"));
            var again = Coordinator().Run(db, "apply", 71, true, "backup");
            Assert.True(again.CanSwitch);
            Assert.False(again.Committed);
            Assert.Equal(1, db.Ado.GetInt("SELECT value FROM legacy"));
            Assert.Equal(1, db.Ado.GetInt("SELECT COUNT(*) FROM application_entity"));
        }
    }

    [Fact]
    public void OrdinaryStartup_RefusesLegacyBeforeInitializer()
    {
        using (var db = Open())
        {
            db.Ado.ExecuteCommand("CREATE TABLE legacy (id bigint PRIMARY KEY)");
            Assert.Throws<InvalidOperationException>(() => OwnershipMigrationDatabaseGate.InitializeFreshOrCheck(Config,
                connection => connection.Ado.ExecuteCommand("DROP TABLE legacy")));
            Assert.Equal(new[] { "legacy" }, OwnershipMigrationDatabaseGate.Tables(db));
        }
    }

    [Fact]
    public void MissingPauseOrBackup_RejectsBeforeAnyWrite()
    {
        using (var db = Open())
        {
            Assert.Throws<ArgumentException>(() => Coordinator().Run(db, "apply", 71));
            Assert.Throws<ArgumentException>(() => Coordinator().Run(db, "apply", 71, true));
            Assert.Empty(OwnershipMigrationDatabaseGate.Tables(db));
        }
    }

    [Fact]
    public void UnknownTargetOrIncompleteCheckpoint_CannotSwitch()
    {
        using (var db = Open())
        {
            db.Ado.ExecuteCommand("CREATE TABLE legacy (id bigint PRIMARY KEY, value integer NOT NULL); INSERT INTO legacy VALUES (11,0)");
            Assert.False(Coordinator().Run(db, "verify", 71).CanSwitch);
            Coordinator().Run(db, "apply", 71, true, "backup");
            var report = Coordinator().Run(db, "verify", 72);
            Assert.False(report.CanSwitch);
            Assert.Contains(report.Result.Differences, item => item.Code == "TARGET_MISMATCH");
        }
    }

    public static IEnumerable<object[]> DamagedCheckpoints()
    {
        foreach (var postgres in new[] { true, false })
        { foreach (var damage in new[] { "empty", "duplicate", "null-application", "negative", "zero-backup", "zero-null-backup",
                     "null-version", "wrong-version", "real-application", "text-application", "fraction", "overflow", "real-version", "text-version" })
            { yield return new object[] { postgres, damage }; } }
    }

    [SkippableTheory]
    [MemberData(nameof(DamagedCheckpoints))]
    public void DamagedCheckpoint_RejectsRepeatedMaintenanceAndStartup_WithoutRepair(bool postgres, string damage)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out database, out var reason);
            Skip.IfNot(available, reason);
        }
        using (var ownedDatabase = database)
        {
            var config = postgres
                ? new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = database!.ConnectionString }
                : Config;
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                Assert.Null(OwnershipMigrationDatabaseGate.CompletedApplication(db));
                var versionType = damage == "real-version" ? "real" : damage == "text-version" ? "varchar(32)" : "integer";
                var applicationType = damage == "real-application" ? "real" : damage == "text-application" ? "varchar(32)"
                    : damage is "fraction" or "overflow" ? "numeric" : "bigint";
                db.Ado.ExecuteCommand($"CREATE TABLE system_ownership_migration_entity (version {versionType}, application_id {applicationType}, backup_id varchar(256))");
                var version = damage switch { "null-version" => "NULL", "wrong-version" => "2", "real-version" => "1.0", "text-version" => "'1'", _ => "1" };
                var application = damage switch
                {
                    "null-application" => "NULL", "negative" => "-1", "zero-backup" or "zero-null-backup" => "0",
                    "real-application" => "71.0", "text-application" => "'71'", "fraction" => "71.5", "overflow" => "9223372036854775808", _ => "71"
                };
                var backup = damage == "zero-null-backup" ? "NULL" : damage == "null-application" ? "'fresh-install'" : "'backup'";
                if (damage != "empty")
                    { db.Ado.ExecuteCommand($"INSERT INTO system_ownership_migration_entity VALUES ({version},{application},{backup})"); }
                if (damage == "duplicate")
                    { db.Ado.ExecuteCommand("INSERT INTO system_ownership_migration_entity VALUES (1,71,'backup')"); }
                var before = db.Ado.GetDataTable("SELECT * FROM system_ownership_migration_entity");
                if (damage == "real-application")
                    { Assert.Equal(postgres ? typeof(float) : typeof(double), before.Rows[0]["application_id"].GetType()); }
                if (damage == "text-application") { Assert.IsType<string>(before.Rows[0]["application_id"]); }
                if (damage == "null-application") { Assert.Equal(DBNull.Value, before.Rows[0]["application_id"]); }
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    Assert.Throws<InvalidOperationException>(() => OwnershipMigrationDatabaseGate.CompletedApplication(db));
                    foreach (var mode in new[] { "simulate", "apply", "verify" })
                        { Assert.Throws<InvalidOperationException>(() => Coordinator().Run(db, mode, 71, true, "backup")); }
                    var initialized = false;
                    Assert.Throws<InvalidOperationException>(() => OwnershipMigrationDatabaseGate.InitializeFreshOrCheck(config, _ => initialized = true));
                    Assert.False(initialized);
                    Assert.Equal(new[] { OwnershipMigrationDatabaseGate.CheckpointTable }, OwnershipMigrationDatabaseGate.Tables(db));
                    var after = db.Ado.GetDataTable("SELECT * FROM system_ownership_migration_entity");
                    Assert.Equal(before.Rows.Count, after.Rows.Count);
                    for (var row = 0; row < before.Rows.Count; row++) { Assert.Equal(before.Rows[row].ItemArray, after.Rows[row].ItemArray); }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void ValidCheckpoint_PreservesFreshAndMigratedTargets_ForOldAndCurrentProviderTables(bool postgres, bool oldTable)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out database, out var reason);
            Skip.IfNot(available, reason);
        }
        using (var ownedDatabase = database)
        {
            var config = postgres
                ? new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = database!.ConnectionString }
                : Config;
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                Assert.Null(OwnershipMigrationDatabaseGate.CompletedApplication(db));
                if (oldTable)
                    { db.Ado.ExecuteCommand("CREATE TABLE system_ownership_migration_entity (version numeric, application_id numeric, backup_id varchar(256)); INSERT INTO system_ownership_migration_entity VALUES (1,0,'fresh-install')"); }
                else
                    { OwnershipMigrationDatabaseGate.MarkCompleted(db, 0, "fresh-install"); }
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    Assert.Equal(0, OwnershipMigrationDatabaseGate.CompletedApplication(db));
                    var fresh = Coordinator().Run(db, "apply", 71, true, "backup");
                    Assert.True(fresh.CanSwitch);
                    Assert.False(fresh.Committed);
                    Assert.Equal("fresh-completed", fresh.Classification);
                }
                const long target = 9007199254740993;
                db.Ado.ExecuteCommand($"UPDATE system_ownership_migration_entity SET application_id={target}, backup_id='backup'");
                if (postgres && oldTable)
                    { Assert.IsType<decimal>(db.Ado.GetDataTable("SELECT application_id FROM system_ownership_migration_entity").Rows[0][0]); }
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    Assert.Equal(target, OwnershipMigrationDatabaseGate.CompletedApplication(db));
                    var migrated = Coordinator().Run(db, "apply", target, true, "backup");
                    Assert.True(migrated.CanSwitch);
                    Assert.False(migrated.Committed);
                    Assert.Equal("completed", migrated.Classification);
                    var mismatch = Coordinator().Run(db, "verify", 71);
                    Assert.False(mismatch.CanSwitch);
                    Assert.Contains(mismatch.Result.Differences, item => item.Code == "TARGET_MISMATCH");
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrdinaryStartup_AcceptsValidFreshAndMigratedMarkers_WithoutReinitializing(bool postgres)
    {
        PostgresTestDatabase? database = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out database, out var reason);
            Skip.IfNot(available, reason);
        }
        using (var ownedDatabase = database)
        {
            var config = postgres
                ? new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = database!.ConnectionString }
                : Config;
            OwnershipMigrationDatabaseGate.EnsureReady(config);
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                foreach (var application in new long[] { 0, 71 })
                {
                    if (application > 0)
                        { db.Ado.ExecuteCommand("UPDATE system_ownership_migration_entity SET application_id=71, backup_id='backup'"); }
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        var initialized = false;
                        OwnershipMigrationDatabaseGate.InitializeFreshOrCheck(config, _ => initialized = true);
                        Assert.False(initialized);
                        Assert.Equal(application, OwnershipMigrationDatabaseGate.CompletedApplication(db));
                    }
                }
            }
        }
    }

    [SkippableFact]
    public void PostgreSql_IndependentSessionsExcludeEachOther_AndFailedTransactionCanRetry()
    {
        var available = PostgresTestDatabase.TryCreate(out var database, out var reason);
        Skip.IfNot(available, reason);
        using (var ownedDatabase = database!)
        {
            var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = ownedDatabase.ConnectionString };
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                using (var other = OwnershipMigrationDatabaseGate.Open(config))
                {
                    using (OwnershipMigrationDatabaseGate.Acquire(db))
                        { Assert.Throws<InvalidOperationException>(() => OwnershipMigrationDatabaseGate.Acquire(other)); }
                    db.Ado.ExecuteCommand("CREATE TABLE legacy (id bigint PRIMARY KEY, value integer NOT NULL); INSERT INTO legacy VALUES (11,0)");
                    var simulated = Coordinator().Run(db, "simulate", 71);
                    Assert.False(simulated.Result.HasBlockingDifferences);
                    Assert.Equal(new[] { "legacy" }, OwnershipMigrationDatabaseGate.Tables(db));
                    Assert.Throws<InvalidOperationException>(() => Coordinator(fail: true).Run(db, "apply", 71, true, "backup"));
                    Assert.Equal(0, db.Ado.GetInt("SELECT value FROM legacy"));
                    Assert.Null(OwnershipMigrationDatabaseGate.CompletedApplication(db));
                    Assert.True(Coordinator().Run(db, "apply", 71, true, "backup").Committed);
                    Assert.True(Coordinator().Run(db, "verify", 71).CanSwitch);
                    Assert.True(Coordinator().Run(db, "apply", 71, true, "backup").CanSwitch);
                    Assert.Equal(1, db.Ado.GetInt("SELECT value FROM legacy"));
                }
            }
        }
    }

    private static OwnershipMigrationCoordinator Coordinator(bool fail = false) => new(new Schema(), new Data(fail), new Grants());
    private sealed class Schema : IOwnershipMigrationSchema
    {
        public OwnershipMigrationResult Prepare(ISqlSugarClient db)
        {
            db.Ado.ExecuteCommand("CREATE TABLE prepared (id bigint)");
            return new OwnershipMigrationResult();
        }
        public void Complete(ISqlSugarClient db) { }
        public OwnershipMigrationResult Verify(ISqlSugarClient db) => new();
    }
    private sealed class Data : IOwnershipDataMigration
    {
        private readonly bool fail;
        public Data(bool fail) { this.fail = fail; }
        public OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context) => new();
        public void Apply(ISqlSugarClient db, OwnershipMigrationContext context)
        {
            db.Ado.ExecuteCommand("UPDATE legacy SET value=value+1");
            if (fail) { throw new InvalidOperationException("模拟回填中断"); }
        }
        public OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context) => new();
    }
    private sealed class Grants : IOwnershipGrantMigration
    {
        public OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context) => new();
        public void Apply(ISqlSugarClient db, OwnershipMigrationContext context) { }
        public OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context) => new();
    }

    public void Dispose()
    {
        if (_sqlitePath is null) { return; }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" }) { File.Delete(_sqlitePath + suffix); }
    }
}
