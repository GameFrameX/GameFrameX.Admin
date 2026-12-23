using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Tests.System;
using GameFrameX.Application.SeedData.Game;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Application.SeedData.System.Global;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>直接调用产品结构服务，验证可过渡 DDL、历史隔离、跨应用唯一性及 SQLite 原地保留数据。</summary>
[Collection("MenuSeedCatalog")]
public sealed class OwnershipMigrationSchemaTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrepareAndComplete_PreserveLegacyRowsAndReplaceGlobalBusinessUniqueness(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            db.Ado.ExecuteCommand("CREATE TABLE game_user_archive_entity (id bigint PRIMARY KEY, user_id bigint NOT NULL, payload varchar(100), CONSTRAINT ux_game_user_archive_user UNIQUE(user_id))");
            db.Ado.ExecuteCommand("INSERT INTO game_user_archive_entity(id,user_id,payload) VALUES(11,7,'preserved')");
            db.Ado.ExecuteCommand("CREATE TABLE game_user_entity (id bigint PRIMARY KEY)");
            db.Ado.ExecuteCommand("INSERT INTO game_user_entity(id) VALUES(7)");
            db.Ado.ExecuteCommand("CREATE TABLE log_operation_entity (id bigint PRIMARY KEY, payload varchar(100))");
            db.Ado.ExecuteCommand("INSERT INTO log_operation_entity(id,payload) VALUES(21,'historical')");
            db.Ado.ExecuteCommand("CREATE TABLE game_area_entity (id bigint PRIMARY KEY, payload varchar(100))");
            db.Ado.ExecuteCommand("INSERT INTO game_area_entity(id,payload) VALUES(123,'original area')");
            db.Ado.ExecuteCommand("CREATE TABLE role_entity (id bigint PRIMARY KEY, name varchar(100))");
            db.Ado.ExecuteCommand("INSERT INTO role_entity(id,name) VALUES(41,'legacy role')");
            db.Ado.ExecuteCommand("CREATE TABLE global_api_endpoint_entity (id bigint PRIMARY KEY, route_path varchar(100))");
            db.Ado.ExecuteCommand("INSERT INTO global_api_endpoint_entity(id,route_path) VALUES(51,'api/legacy/action')");
            var schema = new OwnershipMigrationSchema();
            schema.Prepare(db);
            var ownership = db.Ado.GetScalar("SELECT application_id FROM game_user_archive_entity WHERE id=11");
            Assert.True(ownership is null or DBNull);
            Assert.True(db.DbMaintenance.GetColumnInfosByTableName("game_user_archive_entity", false).Single(column => column.DbColumnName == "application_id").IsNullable);
            Assert.DoesNotContain(db.DbMaintenance.GetColumnInfosByTableName("game_user_entity", false), column => column.DbColumnName == "application_id");
            Assert.Throws<InvalidOperationException>(() => schema.Complete(db));
            db.Ado.ExecuteCommand("UPDATE game_user_archive_entity SET application_id=101");
            db.Ado.ExecuteCommand("UPDATE game_area_entity SET application_id=101");
            foreach (var entry in new[] { new { Table = "role_entity", Column = "usage" }, new { Table = "role_entity", Column = "is_application_administrator" }, new { Table = "global_api_endpoint_entity", Column = "is_platform_scoped" } })
            {
                var table = entry.Table;
                var column = entry.Column;
                Assert.True(db.DbMaintenance.GetColumnInfosByTableName(table, false).Single(item => item.DbColumnName == column).IsNullable);
                Assert.Equal(1, db.Ado.GetInt($"SELECT count(*) FROM {table} WHERE {column} IS NULL"));
            }
            schema.Complete(db);
            schema.Complete(db);
            Assert.Equal("preserved", db.Ado.GetString("SELECT payload FROM game_user_archive_entity WHERE id=11"));
            Assert.False(db.DbMaintenance.GetColumnInfosByTableName("game_user_archive_entity", false).Single(column => column.DbColumnName == "application_id").IsNullable);
            Assert.Equal("legacy role", db.Ado.GetString("SELECT name FROM role_entity WHERE id=41"));
            Assert.Equal("api/legacy/action", db.Ado.GetString("SELECT route_path FROM global_api_endpoint_entity WHERE id=51"));
            Assert.Equal(1, db.Ado.GetInt("SELECT count(*) FROM role_entity WHERE usage=0 AND is_application_administrator=false"));
            Assert.Equal(1, db.Ado.GetInt("SELECT count(*) FROM global_api_endpoint_entity WHERE is_platform_scoped=false"));
            Assert.False(db.DbMaintenance.GetColumnInfosByTableName("role_entity", false).Single(column => column.DbColumnName == "usage").IsNullable);
            Assert.False(db.DbMaintenance.GetColumnInfosByTableName("role_entity", false).Single(column => column.DbColumnName == "is_application_administrator").IsNullable);
            Assert.False(db.DbMaintenance.GetColumnInfosByTableName("global_api_endpoint_entity", false).Single(column => column.DbColumnName == "is_platform_scoped").IsNullable);
            Assert.Equal("original area", db.Ado.GetString("SELECT payload FROM game_area_entity WHERE id=123"));
            Assert.False(db.DbMaintenance.GetColumnInfosByTableName("game_area_entity", false).Single(column => column.DbColumnName == "application_id").IsNullable);
            db.Ado.ExecuteCommand("INSERT INTO game_user_archive_entity(id,user_id,application_id,payload) VALUES(12,7,102,'second app')");
            Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand("INSERT INTO game_user_archive_entity(id,user_id,application_id) VALUES(13,7,101)"));
            Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand("INSERT INTO game_user_archive_entity(id,user_id,application_id) VALUES(14,8,0)"));
            Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand("INSERT INTO game_user_archive_entity(id,user_id) VALUES(15,9)"));
            Assert.Equal("historical", db.Ado.GetString("SELECT payload FROM log_operation_entity WHERE id=21"));
            Assert.Equal("Unknown", db.Ado.GetString("SELECT event_scope FROM log_operation_entity WHERE id=21"));
            Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand("INSERT INTO log_operation_entity(id,event_scope) VALUES(22,'Application')"));
            Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand("INSERT INTO log_operation_entity(id,event_scope) VALUES(23,'Global')"));
            db.Ado.ExecuteCommand("INSERT INTO log_operation_entity(id,event_scope,application_id,source_module) VALUES(24,'Application',101,'commerce')");
            Assert.Equal(2, db.Ado.GetInt("SELECT count(*) FROM log_operation_entity"));
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void FreshProductMetadata_AllDirectTablesAndProfileHaveFinalConstraints(bool postgres)
    {
        var configId = "ownership_schema_" + Guid.NewGuid().ToString("N");
        using (var database = CreateDatabase(postgres, configId))
        {
            // 与产品命名服务不同的连接先填充同一个 ORM 缓存键，复现 solution 中的调用顺序。
            using (var unconfigured = new SqlSugarClient(new ConnectionConfig {
                       ConfigId = configId,
                       DbType = database.Db.CurrentConnectionConfig.DbType,
                       ConnectionString = database.Db.CurrentConnectionConfig.ConnectionString,
                       InitKeyType = InitKeyType.Attribute,
                   }))
            {
                var metadata = unconfigured.EntityMaintenance.GetEntityInfo<GameFrameX.Entity.Business.ClientApiConfig.EmailConfigEntity>();
                Assert.True(string.IsNullOrEmpty(metadata.DbTableName) || metadata.DbTableName == "EmailConfigEntity");
            }
            var db = database.Db;
            // 56 张存量直接归属表，另加远程操作记录表与支付配置版本表。
            Assert.Equal(58, OwnershipMigrationSchema.DirectEntityTypes.Count);
            Assert.Contains(typeof(GameFrameX.Entity.Business.Game.GamePaymentConfigVersionEntity), OwnershipMigrationSchema.DirectEntityTypes);
            Assert.Contains(typeof(OperationsParentMutationEntity), OwnershipMigrationSchema.DependencyEntityTypes);
            var all = OwnershipMigrationSchema.DirectEntityTypes.Concat(OwnershipMigrationSchema.AuditEntityTypes)
                .Concat(OwnershipMigrationSchema.DependencyEntityTypes).Concat(new[] { typeof(FileEntity), typeof(SystemJobDetailEntity) }).Distinct().ToArray();
            db.CodeFirst.InitTables(all);
            var schema = new OwnershipMigrationSchema();
            schema.Complete(db);
            var verified = schema.Verify(db);
            Assert.Empty(verified.Differences);
            Assert.True(db.DbMaintenance.IsAnyTable("email_config_entity", false));
            foreach (var type in OwnershipMigrationSchema.DirectEntityTypes.Except(OwnershipMigrationSchema.AuditEntityTypes)
                         .Concat(new[] { typeof(GameFrameX.Entity.Business.ApplicationMemberEntity), typeof(GameAppPlayerProfileEntity) }))
                { AssertRequiredIdentifier(db, type, "application_id"); }
            AssertRequiredIdentifier(db, typeof(GameAppPlayerProfileEntity), "user_id");
            db.Insertable(new GameAppPlayerProfileEntity { Id = 31, ApplicationId = 101, UserId = 7, Status = 1 }).ExecuteCommand();
            db.Insertable(new GameAppPlayerProfileEntity { Id = 32, ApplicationId = 102, UserId = 7, Status = 0 }).ExecuteCommand();
            Assert.ThrowsAny<Exception>(() => db.Insertable(new GameAppPlayerProfileEntity { Id = 33, ApplicationId = 101, UserId = 7 }).ExecuteCommand());
            Assert.Equal(1, db.Queryable<GameAppPlayerProfileEntity>().Single(profile => profile.ApplicationId == 101).Status);
            Assert.Equal(0, db.Queryable<GameAppPlayerProfileEntity>().Single(profile => profile.ApplicationId == 102).Status);
            db.Ado.ExecuteCommand("DROP INDEX ux_game_user_archive_user");
            Assert.Contains(schema.Verify(db).Differences, difference => difference.Table == "game_user_archive_entity" && difference.Code == "schema_index_mismatch");
        }
    }

    [SkippableFact]
    public void PostgresMetadata_WarmingIndependentConfigIdPreservesProductNaming()
    {
        var configId = "ownership_schema_" + Guid.NewGuid().ToString("N");
        using (var database = CreateDatabase(true, configId))
        {
            using (var raw = new SqlSugarClient(new ConnectionConfig {
                ConfigId = configId + "_unconfigured",
                DbType = DbType.PostgreSQL,
                ConnectionString = database.Db.CurrentConnectionConfig.ConnectionString,
                InitKeyType = InitKeyType.Attribute,
            }))
            {
                var rawName = raw.EntityMaintenance.GetEntityInfo<GameFrameX.Entity.Business.ClientApiConfig.EmailConfigEntity>().DbTableName;
                Assert.True(string.IsNullOrEmpty(rawName) || rawName == "EmailConfigEntity");
                database.Db.CodeFirst.InitTables<GameFrameX.Entity.Business.ClientApiConfig.EmailConfigEntity>();
                Assert.True(database.Db.DbMaintenance.IsAnyTable("email_config_entity", false));
                new OwnershipMigrationSchema().Complete(database.Db);
                AssertRequiredIdentifier(database.Db, typeof(GameFrameX.Entity.Business.ClientApiConfig.EmailConfigEntity), "application_id");
            }
        }
    }

    [SkippableFact]
    public void CompletedPostgres_OperationalUpgradeRejectsDuplicatesAndPreservesRows()
    {
        using (var database = CreateDatabase(true))
        {
            var db = database.Db;
            var types = OwnershipMigrationSchema.DirectEntityTypes.Concat(OwnershipMigrationSchema.AuditEntityTypes)
                .Concat(OwnershipMigrationSchema.DependencyEntityTypes).Concat(new[] { typeof(FileEntity), typeof(SystemJobDetailEntity) }).Distinct().ToArray();
            db.CodeFirst.InitTables(types);
            var schema = new OwnershipMigrationSchema();
            schema.Complete(db);
            db.Ado.ExecuteCommand("DROP INDEX ux_application_active_name");
            db.Ado.ExecuteCommand("DROP INDEX ux_game_app_package_active_default");
            db.Ado.ExecuteCommand("ALTER TABLE file_entity DROP COLUMN audit_sources");
            db.Ado.ExecuteCommand("ALTER TABLE game_order_entity DROP COLUMN report_key");
            foreach (var id in new[] { 1701, 1702, 1703 })
            {
                GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(db, new GameTimeJobEntity {
                    Id = id, ApplicationId = 71, MailId = id + 10, Source = "System", Name = "GameMailDeliveryJob",
                    Description = "合成旧任务", Cron = "* * * * * *", CreatedId = 0,
                    UpdatedId = id == 1703 ? 99 : 0, UpdateCount = id == 1701 ? 0 : 1,
                });
            }
            db.Ado.ExecuteCommand("ALTER TABLE game_time_job_entity DROP COLUMN submitted_by, DROP COLUMN instruction_version");
            GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(db, new ApplicationEntity { Id = 71, Code = "old-1", Name = "旧应用" });
            GameFrameX.Core.Tests.Application.ReadServiceTestAuthorization.Insert(db, new ApplicationEntity { Id = 72, Code = "old-2", Name = "旧应用" });
            void Upgrade()
            {
                db.Ado.BeginTran();
                try { Assert.True(schema.UpgradeOperationalSchema(db)); db.Ado.CommitTran(); }
                catch { db.Ado.RollbackTran(); throw; }
            }
            var conflict = Assert.Throws<InvalidOperationException>(Upgrade);
            Assert.Contains("ux_application_active_name", conflict.Message);
            Assert.Equal(2, db.Queryable<ApplicationEntity>().Count(row => row.Name == "旧应用"));
            db.Updateable<ApplicationEntity>().SetColumns(row => row.Name == "修正重名").Where(row => row.Id == 72).ExecuteCommand();
            Upgrade();
            var jobs = db.Queryable<GameTimeJobEntity>().OrderBy(row => row.Id).ToList();
            Assert.Collection(jobs,
                system => { Assert.Null(system.SubmittedBy); Assert.Equal(1, system.InstructionVersion); },
                unknown => { Assert.Null(unknown.SubmittedBy); Assert.Equal(0, unknown.InstructionVersion); Assert.Equal(1712, unknown.MailId); },
                edited => { Assert.Equal(99, edited.SubmittedBy); Assert.Equal(2, edited.InstructionVersion); });
            Assert.False(schema.UpgradeOperationalSchema(db));
            Assert.Empty(schema.Verify(db).Differences);
            Assert.Equal(GameFrameX.Entity.EntityStringLength.Length256, db.Ado.GetInt(
                "SELECT character_maximum_length FROM information_schema.columns WHERE table_schema=current_schema() AND table_name='game_order_fulfillment_entity' AND column_name='dispatch_protocol'"));
            Assert.False(schema.UpgradeOperationalSchema(db));
            Assert.Equal(2, db.Queryable<ApplicationEntity>().Count());
            db.Ado.ExecuteCommand("DROP INDEX ux_application_active_name");
            db.Ado.ExecuteCommand("CREATE UNIQUE INDEX ux_application_active_name ON application_entity (code, name) WHERE is_deleted=false");
            Assert.Contains(schema.Verify(db).Differences, diff => diff.Key == "ux_application_active_name" && diff.Blocking);
        }
    }

    [SkippableFact]
    public void FreshStartup_SeedsPlatformOnly_WithoutInventedApplicationOrBusinessOwnership()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (var database = postgres!)
        {
            SqlSugarCache.Configure(new FakeCache());
            var config = database.BuildDbConfig("main", enableSeed: true);
            using (var db = new SqlSugarScope(config))
            {
                SqlSugarSetup.InitDatabase(db, config, new[] { typeof(GameAreaSeedData), typeof(GameAppPackageSeedData), typeof(BusinessChannelSeedData), typeof(GlobalPlatformSeedData), typeof(GlobalMenuSeedData) });
                var connection = db.GetConnectionScope("main");
                Assert.Equal(0, connection.Ado.GetInt("SELECT count(*) FROM application_entity"));
                Assert.Equal(0, connection.Ado.GetInt("SELECT count(*) FROM application_member_entity"));
                Assert.Equal(0, connection.Ado.GetInt("SELECT count(*) FROM game_area_entity"));
                Assert.Equal(0, connection.Ado.GetInt("SELECT count(*) FROM game_app_package_entity"));
                Assert.Equal(0, connection.Ado.GetInt("SELECT count(*) FROM channel_definition_entity"));
                Assert.Equal(1, connection.Ado.GetInt("SELECT count(*) FROM system_ownership_migration_entity WHERE application_id=0"));
                Assert.NotEmpty(connection.Queryable<GameFrameX.Entity.Global.GlobalPlatformEntity>().ToList());
            }
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prepare_InCallerTransaction_RollsBackAllDdlAndPreservesIdentity(bool postgres)
    {
        using (var database = CreateDatabase(postgres))
        {
            var db = database.Db;
            db.Ado.ExecuteCommand("CREATE TABLE game_area_entity (id bigint PRIMARY KEY)");
            db.Ado.ExecuteCommand("INSERT INTO game_area_entity(id) VALUES(123)");
            db.Ado.BeginTran();
            new OwnershipMigrationSchema().Prepare(db);
            db.Ado.RollbackTran();
            Assert.DoesNotContain(db.DbMaintenance.GetColumnInfosByTableName("game_area_entity", false), column => column.DbColumnName == "application_id");
            Assert.Equal(123, db.Ado.GetInt("SELECT id FROM game_area_entity"));
            Assert.DoesNotContain(db.DbMaintenance.GetTableInfoList(false), table => table.Name == "game_app_player_profile_entity");
        }
    }

    private static void AssertRequiredIdentifier(ISqlSugarClient db, Type type, string identifier)
    {
        var metadata = db.EntityMaintenance.GetEntityInfoNoCache(type);
        var table = metadata.DbTableName;
        var actual = db.DbMaintenance.GetColumnInfosByTableName(table, false).Single(column => column.DbColumnName == identifier);
        Assert.False(actual.IsNullable);
        Assert.True(string.IsNullOrEmpty(actual.DefaultValue), table + "." + identifier);
        var columns = metadata.Columns.Where(column => !column.IsIgnore && !column.IsNullable && column.DbColumnName != identifier).ToArray();
        var names = string.Join(",", columns.Select(column => OwnershipMigrationDatabaseGate.Quote(db, column.DbColumnName)));
        var values = string.Join(",", columns.Select(column => column.UnderType == typeof(string) ? "'{}'"
            : column.UnderType == typeof(DateTime) ? "'2026-12-12 00:00:00'"
            : column.UnderType == typeof(bool) ? "false" : "1"));
        var target = OwnershipMigrationDatabaseGate.Quote(db, table);
        var key = OwnershipMigrationDatabaseGate.Quote(db, identifier);
        // 先证明其余列能够成功落库，避免把无关字段错误误认成归属约束。
        Assert.Equal(1, db.Ado.ExecuteCommand($"INSERT INTO {target} ({names},{key}) VALUES ({values},101)"));
        db.Ado.ExecuteCommand($"DELETE FROM {target}");
        foreach (var value in new[] { (string?)null, "NULL", "0", "-1" })
        {
            var sql = value is null ? $"INSERT INTO {target} ({names}) VALUES ({values})"
                : $"INSERT INTO {target} ({names},{key}) VALUES ({values},{value})";
            var failure = Assert.ThrowsAny<Exception>(() => db.Ado.ExecuteCommand(sql));
            var notNull = value is null or "NULL";
            if (db.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
            {
                var error = Assert.IsType<Npgsql.PostgresException>(failure);
                Assert.Equal(notNull ? "23502" : "23514", error.SqlState);
                Assert.Equal(table, error.TableName);
                if (notNull) { Assert.Equal(identifier, error.ColumnName); }
                else { Assert.Equal("ck_own_" + table + (identifier == "application_id" ? "_app" : "_user"), error.ConstraintName); }
            }
            else
            {
                var error = Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(failure);
                Assert.Equal(notNull ? 1299 : 275, error.SqliteExtendedErrorCode);
                Assert.Contains(notNull ? identifier : "ck_own_" + table, error.Message, StringComparison.Ordinal);
            }
        }
        Assert.Equal(0, db.Ado.GetInt($"SELECT count(*) FROM {target}"));
    }

    private static TestDatabase CreateDatabase(bool postgres, string? configId = null)
    {
        PostgresTestDatabase? pg = null;
        if (postgres)
        {
            var available = PostgresTestDatabase.TryCreate(out pg, out var reason);
            Skip.IfNot(available, reason);
        }
        var config = new ConnectionConfig
        {
            ConfigId = configId,
            DbType = postgres ? DbType.PostgreSQL : DbType.Sqlite,
            ConnectionString = postgres ? pg!.ConnectionString : "DataSource=:memory:",
            IsAutoCloseConnection = false,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = new ConfigureExternalServices(),
        };
        SqlSugarEntityConfig.ConfigureEntityServices(config.ConfigureExternalServices);
        return new TestDatabase(new SqlSugarClient(config), pg);
    }

    private sealed class TestDatabase : IDisposable
    {
        public SqlSugarClient Db { get; }
        private readonly PostgresTestDatabase? _postgres;
        public TestDatabase(SqlSugarClient db, PostgresTestDatabase? postgres) { Db = db; _postgres = postgres; }
        public void Dispose() { Db.Dispose(); _postgres?.Dispose(); }
    }
}
