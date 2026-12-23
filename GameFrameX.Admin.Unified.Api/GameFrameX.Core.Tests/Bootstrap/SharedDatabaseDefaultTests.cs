using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Options;
using Microsoft.Extensions.Configuration;
using Npgsql;
using SqlSugar;

namespace GameFrameX.Core.Tests.Bootstrap;

public sealed class SharedDatabaseDefaultTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoDatabaseOverride_UsesSharedPostgreSqlDefault(bool loadConfigurationSection)
    {
        var builder = new ConfigurationBuilder();
        if (loadConfigurationSection)
        {
            builder.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Configuration", "Database.json"));
        }

        var configuration = builder.AddMainDatabaseFromLauncherOptions(new LauncherOptions()).Build();
        var main = HostMainDbConnectionResolver.Resolve(configuration);
        var connection = new NpgsqlConnectionStringBuilder(main.ConnectionString);

        Assert.Equal("main", main.ConfigId);
        Assert.Equal(DbType.PostgreSQL, main.DbType);
        Assert.Equal("127.0.0.1", connection.Host);
        Assert.Equal(5432, connection.Port);
        Assert.Equal("gameframex_admin", connection.Database);
        Assert.False(connection.ShouldSerialize("Username"));
        Assert.False(connection.ShouldSerialize("Password"));
    }

    [Fact]
    public void ExplicitSqlite_OverridesSharedPostgreSqlDefault_AndExecutesQuery()
    {
        var options = OptionsBuilder.Create<LauncherOptions>(new[]
        {
            "--DbType", "Sqlite", "--ConnectionString", "DataSource=:memory:;",
        });
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Configuration", "Database.json"))
            .AddMainDatabaseFromLauncherOptions(options)
            .Build();
        var main = HostMainDbConnectionResolver.Resolve(configuration);

        Assert.Equal(DbType.Sqlite, main.DbType);
        using (var database = new SqlSugarScope(main))
        {
            Assert.Equal(42, database.Ado.GetInt("SELECT 42"));
        }
    }
}
