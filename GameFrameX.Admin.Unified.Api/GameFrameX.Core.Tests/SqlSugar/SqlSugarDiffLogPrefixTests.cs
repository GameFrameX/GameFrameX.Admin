using System.Text.RegularExpressions;
using GameFrameX.Core.Extension;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using SqlSugar;
using Xunit.Abstractions;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
/// 验证普通写入、差异日志写入及回查使用同一张物理表。
/// 同时手工建一张旧名镜像表，模拟生产"旧表残留、写错表不报错"的场景：若 INSERT 落错表可精确定位。
/// </summary>
public class SqlSugarDiffLogPrefixTests : IDisposable
{
    private const string ConfigId = "10001";
    private const string PhysicalTable = "game_app_remote_config_entity";
    private const string LegacyUnprefixedTable = "game_app_client_config_entity";

    private static readonly Regex InsertTableNameRegex = new("^INSERT\\s+INTO\\s+[`\"]?([A-Za-z0-9_]+)[`\"]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SelectTableNameRegex = new("FROM\\s+[`\"]?([A-Za-z0-9_]+)[`\"]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UpdateTableNameRegex = new("^UPDATE\\s+[`\"]?([A-Za-z0-9_]+)[`\"]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ITestOutputHelper _output;
    private readonly PostgresTestDatabase _database = PostgresTestDatabase.CreateRequired();

    public SqlSugarDiffLogPrefixTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Insert_PlainAndDiffLog_BothWritePhysicalTable_PostgreSql()
    {
        var config = CreateConfiguration();
        using (var scope = new SqlSugarScope(new List<ConnectionConfig> { config }))
        {
            var db = scope.GetConnectionScope(ConfigId);
            db.CodeFirst.InitTables(typeof(GameAppRemoteConfigEntity));
            // 旧名镜像表（列结构与物理表一致）：写错表时不报错，靠计数精确定位落表位置
            db.Ado.ExecuteCommand($"CREATE TABLE {LegacyUnprefixedTable} AS SELECT * FROM {PhysicalTable} WHERE false");

            var observers = AttachObservers(db);

            // 链路 1：普通插入（SimpleClient.InsertAsync 等价链路，无 DiffLog）
            var plainEntity = NewEntity(990001, "difflog-repro-plain-insert");
            await db.Insertable(plainEntity).ExecuteCommandAsync();

            // 链路 2：BaseService.InnerAddAsync 等价链路（RepositoryExtension.InsertWithDiffLogAsync = Insertable().EnableDiffLogEvent()）
            var diffLogEntity = NewEntity(990002, "difflog-repro-difflog-insert");
            await db.InsertWithDiffLogAsync(diffLogEntity);

            DumpSql(observers.CapturedSqls, observers.DiffLogSqls);

            var insertTableNames = observers.CapturedSqls
                .Where(u => u.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase))
                .Select(u => InsertTableNameRegex.Match(u).Groups[1].Value)
                .ToList();

            Assert.Equal(2, insertTableNames.Count);
            Assert.All(insertTableNames, name => Assert.Equal(PhysicalTable, name));

            // DiffLog after-data 查回 SQL（GetDiffTableBySql 的 Context.Queryable<T>()）也必须走物理表：
            // 捕获窗口内不允许出现任何指向其它表名的 SQL
            Assert.All(observers.CapturedSqls, sql =>
            {
                var tables = SelectTableNameRegex.Matches(sql).Select(m => m.Groups[1].Value).ToList();
                Assert.All(tables, name => Assert.Equal(PhysicalTable, name));
            });

            // DiffLog 事件中的 SQL 同样指向物理表
            Assert.NotEmpty(observers.DiffLogSqls);
            Assert.All(observers.DiffLogSqls, sql => _output.WriteLine("[DiffLogEvent] " + sql));

            // 落表位置：物理表 2 行，旧名镜像表 0 行
            var rows = db.Ado.SqlQuery<long>($"SELECT COUNT(*) FROM {PhysicalTable} WHERE id IN (990001, 990002)");
            var legacyRows = db.Ado.SqlQuery<long>($"SELECT COUNT(*) FROM {LegacyUnprefixedTable}");
            Assert.Equal(2, rows.Single());
            Assert.Equal(0, legacyRows.Single());
        }
    }

    [Fact]
    public async Task Update_EnableDiffLogEvent_UsesPhysicalTable_PostgreSql()
    {
        var config = CreateConfiguration();
        using (var scope = new SqlSugarScope(new List<ConnectionConfig> { config }))
        {
            var db = scope.GetConnectionScope(ConfigId);
            db.CodeFirst.InitTables(typeof(GameAppRemoteConfigEntity));
            db.Ado.ExecuteCommand($"CREATE TABLE {LegacyUnprefixedTable} AS SELECT * FROM {PhysicalTable} WHERE false");

            var observers = AttachObservers(db);

            var entity = NewEntity(990003, "difflog-repro-update");
            await db.Insertable(entity).ExecuteCommandAsync();
            observers.CapturedSqls.Clear();

            entity.Description = "difflog-repro-updated";
            await db.UpdateWithDiffLogAsync(entity);

            DumpSql(observers.CapturedSqls, observers.DiffLogSqls);

            var updateTableName = observers.CapturedSqls
                .Where(u => u.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
                .Select(u => UpdateTableNameRegex.Match(u).Groups[1].Value)
                .Single();
            Assert.Equal(PhysicalTable, updateTableName);

            // DiffLog before/after 查询（UpdateableProvider.GetDiffTable 的 Context.Queryable<T>()）必须使用映射后的表名
            var diffLogSelectTables = observers.CapturedSqls
                .Where(u => u.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                .SelectMany(u => SelectTableNameRegex.Matches(u).Select(m => m.Groups[1].Value))
                .ToList();
            Assert.NotEmpty(diffLogSelectTables);
            Assert.All(diffLogSelectTables, name => Assert.Equal(PhysicalTable, name));

            // 更新结果落在物理表
            var updated = db.Queryable<GameAppRemoteConfigEntity>().Single(u => u.Id == 990003);
            Assert.Equal("difflog-repro-updated", updated.Description);
            var legacyRows = db.Ado.SqlQuery<long>($"SELECT COUNT(*) FROM {LegacyUnprefixedTable}");
            Assert.Equal(0, legacyRows.Single());
        }
    }

    private DbConnectionConfig CreateConfiguration()
    {
        var config = _database.BuildDbConfig(ConfigId, false);
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        config.DbSettings.EnableDiffLog = true;
        return config;
    }

    private static GameAppRemoteConfigEntity NewEntity(long id, string channel)
    {
        return new GameAppRemoteConfigEntity
        {
            Id = id,
            Channel = channel,
            Platform = "test",
            AppVersion = "1.0.0",
            Package = "com.difflog.repro",
            Language = "zh",
            CheckResourceUrl = "https://repro.test/resource",
            CheckAppVersionUrl = "https://repro.test/app",
            Content = "{}",
            AotCodeList = "[]",
            Description = channel,
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };
    }

    private static SqlObservers AttachObservers(SqlSugarScopeProvider db)
    {
        var observers = new SqlObservers();
        db.Aop.OnLogExecuting = (sql, pars) => { observers.CapturedSqls.Add(sql); };
        db.Aop.OnDiffLogEvent = u => { observers.DiffLogSqls.Add(u.Sql); };
        return observers;
    }

    private sealed class SqlObservers
    {
        public List<string> CapturedSqls { get; } = new();

        public List<string> DiffLogSqls { get; } = new();
    }

    private void DumpSql(List<string> capturedSqls, List<string> diffLogSqls)
    {
        foreach (var sql in capturedSqls)
        {
            _output.WriteLine("[SQL] " + sql);
        }

        foreach (var sql in diffLogSqls)
        {
            _output.WriteLine("[DiffLogEvent.Sql] " + sql);
        }
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
