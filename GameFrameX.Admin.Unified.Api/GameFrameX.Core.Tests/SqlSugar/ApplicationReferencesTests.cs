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
        using var owned = instance!;
        output.WriteLine(owned.DatabaseName);
        var config = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = owned.ConnectionString };
        OwnershipMigrationDatabaseGate.EnsureReady(config);
        using var db = OwnershipMigrationDatabaseGate.Open(config);
        foreach (var (name, physical, packages) in ApplicationReferences.Inventory(db))
            output.WriteLine($"C425|{name}|{(physical ? "物理" : "逻辑")}|{string.Join(",", packages)}");
        foreach (var id in new long[] { 101, 102 })
            db.Insertable(new ApplicationEntity { Id = id, Name = $"App{id}", Code = $"app{id}" }).ExecuteCommand();
        db.Insertable(new GameAppPackageEntity { Id = 201, ApplicationId = 101, Name = "test", PackageName = "test",
            PlatformCode = "ios", PlatformName = "iOS", ChannelCode = "official", ChannelName = "Official" }).ExecuteCommand();
        db.Insertable(new GamePaymentConfigEntity { Id = 301, ApplicationId = 101, PackageId = 201, PayChannel = "test",
            ConfigJson = "{}", Remark = "test" }).ExecuteCommand();
        using var connection = new NpgsqlConnection(owned.ConnectionString);
        connection.Open();
        void Reject(string sql, string state)
        {
            using var command = new NpgsqlCommand(sql, connection);
            Assert.Equal(state, Assert.Throws<PostgresException>(() => command.ExecuteNonQuery()).SqlState);
        }
        ApplicationReferences.Ensure(db, false);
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
    }
}
