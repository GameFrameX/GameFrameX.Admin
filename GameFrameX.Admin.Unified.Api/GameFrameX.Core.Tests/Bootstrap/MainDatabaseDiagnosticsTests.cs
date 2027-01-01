using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using Microsoft.Extensions.Configuration;
using SqlSugar;

namespace GameFrameX.Core.Tests.Bootstrap;

public sealed class MainDatabaseDiagnosticsTests
{
    [Theory]
    [InlineData("  \"Host=postgres;Port=25432; Password = 1234567890123456 ;\"  ", "  \"Host=postgres;Port=25432; Password = ****(len=16) ;\"  ")]
    [InlineData(" pWd = 'a;''b' ;PASSWORD=\"a\"\";b\";pwd= ;", " pWd = '****(len=4)' ;PASSWORD=\"****(len=4)\";pwd= ****(len=0);")]
    [InlineData("Host='pg';Pwd=' a ';Password=x=y;Database=main", "Host='pg';Pwd='****(len=3)';Password=****(len=3);Database=main")]
    [InlineData("User ID=private;SSL Key=private;Token=private;Access Key=private;New Secret=private", "User ID=****;SSL Key=****;Token=****;Access Key=****;New Secret=****")]
    [InlineData("Host=localhost;Port=5432;Database=main;", "Host=localhost;Port=5432;Database=main;")]
    [InlineData("Host=pg;Pwd='broken;Database=private", "****")]
    [InlineData("Host=pg;Password=\"secret\"tail;Port=5432", "****")]
    [InlineData("Host==alias=private;Pwd=secret", "****")]
    [InlineData("Host=pg;Password=secret\\;Database=private", "****")]
    [InlineData("Host=pg;Pwd={secret;Database=private}", "****")]
    [InlineData("Host=pg;Pwd=x\r\nprivate", "****")]
    [InlineData("Host=pg;Password=x;private", "****")]
    [InlineData("Host=postgres://user:private@postgres;Database=main", "Host=****;Database=main")]
    public void Redact_PreservesSafeFormattingOrHidesAmbiguousInput(string original, string expected)
    {
        Assert.Equal(expected, MainDatabaseDiagnostics.Redact(original));
    }

    [Theory]
    [InlineData("--DbType", "--DbType", "CONNECTIONSTRING")]
    [InlineData("--ConnectionString=Host=pg", "DBTYPE", "--ConnectionString")]
    [InlineData(null, "DBTYPE", "CONNECTIONSTRING")]
    public void Format_AttributesLauncherValuesIndependently(string? argument, string typeSource, string connectionSource)
    {
        var options = new LauncherOptions { DbType = "PostgreSQL", ConnectionString = "Host=pg" };
        var configuration = new ConfigurationBuilder()
            .AddMainDatabaseFromLauncherOptions(options, argument == null ? Array.Empty<string>() : new[] { argument })
            .Build();
        var main = HostMainDbConnectionResolver.Resolve(configuration);
        var message = MainDatabaseDiagnostics.Format(configuration, main);
        Assert.Equal($"[MainDatabase] DbType=PostgreSQL ConfigId=main DbTypeSource={typeSource} ConnectionStringSource={connectionSource} ConnectionString=<<<Host=pg>>>", message);
    }

    [Fact]
    public void Format_UsesLastProviderForEachSectionKey()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DbConnection:ConnectionString"] = "Host=earlier" })
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "Configuration", "Database.json"))
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DbConnection:DbType"] = "PostgreSQL", ["Other"] = "private" })
            .Build();
        var main = HostMainDbConnectionResolver.Resolve(configuration);
        var message = MainDatabaseDiagnostics.Format(configuration, main);
        Assert.Contains("DbTypeSource=DbConnection ConnectionStringSource=Database.json", message);
        Assert.DoesNotContain("earlier", message);
        Assert.DoesNotContain("private", message);
    }

    [Fact]
    public void Resolve_ReportsActualFallbackOnceAfterValidation()
    {
        var messages = new List<string>();
        HostMainDbConnectionResolver.Resolve(new ConfigurationBuilder().Build(), AppContext.BaseDirectory,
            (configuration, main) => messages.Add(MainDatabaseDiagnostics.Format(configuration, main)));
        Assert.Contains("DbTypeSource=Database.json ConnectionStringSource=Database.json", Assert.Single(messages));
    }

    [Fact]
    public void Guard_ProviderMismatchNeverIncludesOriginalInput()
    {
        var main = new DbConnectionConfig { DbType = DbType.PostgreSQL, ConnectionString = "DataSource=private" };
        var exception = Assert.Throws<InvalidOperationException>(() => MainDatabaseConnectionGuard.EnsureMainDatabase(main));
        Assert.DoesNotContain("private", exception.ToString());
    }
}