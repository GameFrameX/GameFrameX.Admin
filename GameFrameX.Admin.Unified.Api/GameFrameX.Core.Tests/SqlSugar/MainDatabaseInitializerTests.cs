using GameFrameX.Core.SqlSugar;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class MainDatabaseInitializerTests
{
    [SkippableFact]
    public void RepeatedInitializationCreatesOnlyEntitySchema()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var instance, out var reason), reason);
        using (var database = instance!)
        {
            var configuration = new ConnectionConfig { ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = database.ConnectionString };
            MainDatabaseInitializer.EnsureReady(configuration);
            MainDatabaseInitializer.EnsureReady(configuration);
            using (var connection = MainDatabaseInitializer.OpenMaintenanceConnection(configuration))
            {
                Assert.True(connection.DbMaintenance.IsAnyTable("application_entity", false));
                Assert.True(connection.DbMaintenance.IsAnyIndex("ux_application_code"));
                Assert.False(connection.DbMaintenance.IsAnyTable("system_authorization_revision_entity", false));
                Assert.Equal(0, connection.Ado.GetInt(@"
                    SELECT count(*) FROM pg_constraint
                    WHERE connamespace = current_schema()::regnamespace AND contype IN ('f', 'c')
                    "));
                Assert.Equal(0, connection.Ado.GetInt(@"
                    SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname = 'advance_authorization_revision'
                    "));
                Assert.Equal(0, connection.Ado.GetInt(@"
                    SELECT count(*) FROM pg_indexes WHERE schemaname = current_schema()
                    AND indexname IN ('ux_application_active_name', 'ux_game_app_package_active_default')
                    "));
            }
        }
    }
}
