using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using Npgsql;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class ApplicationReferencesTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;
    public ApplicationReferencesTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;
    [SkippableFact]
    public void FreshPostgres_RejectsOrphansCrossPackageDuplicatesAndParentDeletion()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var instance, out var reason), reason);
        using (var owned = instance!)
        {
            output.WriteLine(owned.DatabaseName);
            var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = owned.ConnectionString };
            OwnershipMigrationDatabaseGate.EnsureReady(config);
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                foreach (var (name, physical, packages) in ApplicationReferences.Inventory(db))
                    { output.WriteLine($"C425|{name}|{(physical ? "物理" : "逻辑")}|{string.Join(",", packages)}"); }
                foreach (var id in new long[] { 101, 102 })
                    { db.Insertable(new ApplicationEntity { Id = id, Name = $"App{id}", Code = $"app{id}" }).ExecuteCommand(); }
                db.Insertable(new GameAppPackageEntity { Id = 201, ApplicationId = 101, Name = "test", PackageName = "test",
                    PlatformCode = "ios", PlatformName = "iOS", ChannelCode = "official", ChannelName = "Official" }).ExecuteCommand();
                db.Insertable(new GamePaymentConfigEntity { Id = 301, ApplicationId = 101, PackageId = 201, PayChannel = "test",
                    ConfigJson = "{}", Remark = "test" }).ExecuteCommand();
                using (var connection = new NpgsqlConnection(owned.ConnectionString))
                {
                    connection.Open();
                    void Reject(string sql, string state)
                    {
                        using (var command = new NpgsqlCommand(sql, connection))
                        {
                            var rejection = Assert.Throws<PostgresException>(() => command.ExecuteNonQuery());
                            output.WriteLine($"拒绝 {rejection.SqlState} {rejection.ConstraintName} {rejection.MessageText}");
                            Assert.Equal(state, rejection.SqlState);
                        }
                    }
                    var binding = db.EntityMaintenance.GetEntityInfo<GamePurchaseWeChatBindingEntity>().DbTableName.ToLowerInvariant();
                    db.Insertable(new GamePurchaseWeChatBindingEntity { Id = 401, ApplicationId = 101, UserId = 501,
                        WeChatApplicationId = "wx", PayerDigest = "payer", VerificationSource = "fixture" }).ExecuteCommand();
                    foreach (var column in new[] { "application_id", "user_id" })
                    {
                        var columns = string.Join(", ", db.DbMaintenance.GetColumnInfosByTableName(binding, false)
                            .Where(item => item.DbColumnName != column && item.DbColumnName != "id")
                            .Select(item => item.DbColumnName));
                        foreach (var value in new[] { "omitted", "DEFAULT", "NULL", "0", "-1" })
                        {
                            var sql = value == "omitted"
                                ? $"INSERT INTO {binding} (id, {columns}) SELECT 402, {columns} FROM {binding} WHERE id = 401"
                                : $"UPDATE {binding} SET {column} = {value} WHERE id = 401";
                            using (var command = new NpgsqlCommand(sql, connection))
                            {
                                var error = Assert.Throws<PostgresException>(() => command.ExecuteNonQuery());
                                output.WriteLine($"{column}={value} {error.SqlState} {error.ColumnName} {error.ConstraintName}");
                                if (value is "omitted" or "DEFAULT" or "NULL")
                                {
                                    Assert.Equal(PostgresErrorCodes.NotNullViolation, error.SqlState);
                                    Assert.Equal(column, error.ColumnName);
                                }
                                else
                                {
                                    Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
                                    Assert.Contains(column + " > 0", db.Ado.GetString($"SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid=to_regclass('{binding}') AND conname=@name",
                                        new SugarParameter("@name", error.ConstraintName)));
                                }
                            }
                        }
                    }
                    var unchanged = db.Queryable<GamePurchaseWeChatBindingEntity>().Single();
                    Assert.Equal(101, unchanged.ApplicationId);
                    Assert.Equal(501, unchanged.UserId);
                    // 重新经过已初始化库的启动门禁，验证不会重建或丢失约束。
                    OwnershipMigrationDatabaseGate.EnsureReady(config);
                    ApplicationReferences.Ensure(db, false);
                    void Unique(string table, string index, string columns)
                    {
                        var definition = db.Ado.GetString("select indexdef from pg_indexes where schemaname=current_schema() and tablename=@table and indexname=@name",
                            new SugarParameter("@table", table), new SugarParameter("@name", index));
                        output.WriteLine(definition);
                        Assert.StartsWith("CREATE UNIQUE INDEX ", definition);
                        Assert.EndsWith($" USING btree ({columns})", definition);
                    }
                    Unique("game_payment_config_entity", "ux_game_payment_config_slot", "application_id, package_id, pay_channel, is_sandbox");
                    Unique("game_payment_config_version_entity", "ux_payment_version_number", "config_id, version_number");
                    Unique("game_order_entity", "ux_game_purchase_order_public_id", "application_id, order_id");
                    Assert.Equal(0, db.Ado.GetInt("select count(*) from information_schema.tables where table_schema=current_schema() and table_name='game_purchase_order_entity'"));
                    Unique("game_order_entity", "ux_game_order_provider_transaction", "application_id, pay_channel, environment, merchant_scope, provider_transaction_id");
                    Unique("game_purchase_order_we_chat_session_entity", "ux_game_purchase_order_wechat_session", "application_id, package_id, app_id, open_id");
                    foreach (var reference in ApplicationReferences.Inventory(db))
                    {
                        var foreignKeys = db.Ado.GetInt("select count(*) from pg_constraint where contype='f' and conrelid=to_regclass(@table) and conname like 'fk_business_%'",
                            new SugarParameter("@table", reference.Table));
                        Assert.Equal(reference.Physical ? 1 + reference.Packages.Length : 0, foreignKeys);
                    }
                    using (var constraints = new NpgsqlCommand(@"
            select conrelid::regclass::text, conname, pg_get_constraintdef(oid)
            from pg_constraint
            where connamespace=current_schema()::regnamespace and contype in ('f','c','u')
            order by 1,2
            ", connection))
                    { using (var reader = constraints.ExecuteReader())
                    {
                        while (reader.Read())
                            { output.WriteLine($"约束 {reader.GetString(0)} {reader.GetString(1)} {reader.GetString(2)}"); }
                    } }
                    Reject("update game_payment_config_entity set package_id=0", "23514");
                    Reject("update game_payment_config_entity set application_id=102", "23503");
                    db.Insertable(new GamePaymentConfigVersionEntity { Id = 401, ApplicationId = 101, PackageId = 201,
                        PayChannel = "test", ConfigId = 301, ConfigJson = "{}", MerchantFingerprint = "fixture", VersionNumber = 1 }).ExecuteCommand();
                    db.Ado.ExecuteCommand("update game_payment_config_entity set current_version_id=401 where id=301");
                    Reject("delete from game_payment_config_entity where id=301", "23503");
                    Reject("delete from game_payment_config_version_entity where id=401", "23503");
                    Reject("update game_payment_config_version_entity set pay_channel='other' where id=401", "23503");
                    Reject("update game_app_package_entity set application_id=999", "23503");
                    Reject("delete from game_app_package_entity where id=201", "23503");
                    Reject("delete from application_entity where id=101", "23503");
                    Reject("insert into game_payment_config_entity select (jsonb_populate_record(null::game_payment_config_entity,to_jsonb(c)||'{\"id\":302}')).* from game_payment_config_entity c", "23505");
                    Assert.Equal(0, db.Ado.GetInt("select count(*) from information_schema.columns where table_name='game_purchase_order_we_chat_session_entity' and column_name='environment'"));
                    Assert.Equal(2, db.Ado.GetInt("select count(*) from information_schema.columns where table_name='game_purchase_order_we_chat_session_entity' and column_name in ('package_id','app_id')"));
                    Assert.Equal(0, db.Ado.GetInt("select count(*) from information_schema.columns where table_schema=current_schema() and table_name='game_payment_config_entity' and column_name='package_id_normalized'"));
                    Reject("update game_payment_config_entity set package_id=null", "23502");
                }
            }
        }
    }

    [SkippableFact]
    public void PaymentVersionUpgrade_AddsNullableSnapshotWithoutGrantingHistoricalAccess()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var instance, out var reason), reason);
        using (var owned = instance!)
        {
            var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = owned.ConnectionString };
            OwnershipMigrationDatabaseGate.EnsureReady(config);
            using (var db = OwnershipMigrationDatabaseGate.Open(config))
            {
                const string column = "authorized_child_package_ids_json";
                const string table = "game_payment_config_version_entity";
                var schema = new OwnershipMigrationSchema();
                db.Ado.ExecuteCommand($"ALTER TABLE {table} DROP COLUMN {column}");
                Assert.Contains(schema.Verify(db).Differences, difference => difference.Key == column);
                db.Ado.BeginTran();
                try
                {
                    Assert.True(schema.UpgradeOperationalSchema(db));
                    db.Ado.CommitTran();
                }
                catch
                {
                    db.Ado.RollbackTran();
                    throw;
                }
                Assert.DoesNotContain(schema.Verify(db).Differences, difference => difference.Key == column);
                Assert.Equal(1, db.Ado.GetInt($"SELECT count(*) FROM information_schema.columns WHERE table_name='{table}' " +
                    $"AND column_name='{column}' AND is_nullable='YES' AND column_default IS NULL"));
            }
        }
    }
}
