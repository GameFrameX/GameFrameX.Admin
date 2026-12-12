using System.Reflection;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Extension;
using Microsoft.AspNetCore.Http;
using GameFrameX.Core.Option;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.Logging;

public sealed class DiffLogCredentialRedactionTests
{
    [Fact]
    public async Task CredentialChanges_RedactAllAuditSnapshotsAndBoundParameters()
    {
        const string plain = "diff-credential-34567";
        SqlSugarCache.Configure(new FakeCache());
        var databasePath = Path.Combine(Path.GetTempPath(), $"gfx-log-redaction-{Guid.NewGuid():N}.db");
        var configuration = new DbConnectionConfig
        {
            ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = $"DataSource={databasePath}", IsAutoCloseConnection = false,
            DbSettings = new DbSettings { EnableDiffLog = true },
        };
        SqlSugarSetup.SetDbConfig(configuration);
        try
        {
            using (var scope = new SqlSugarScope(configuration))
            {
                var database = scope.GetConnectionScope("main");
                database.Aop.DataExecuting = SqlSugarAopHelper.HandleBaseAudit;
                database.CodeFirst.InitTables<SessionKeyEntity, SystemLogDiffEntity, LogDiffEntity>();
                typeof(SqlSugarSetup).GetMethod("SetDbDiffLog", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, new object[] { database, configuration });
                var contextAccessor = new HttpContextAccessor();
                var previous = contextAccessor.HttpContext;
                try
                {
                    var http = new DefaultHttpContext();
                    contextAccessor.HttpContext = http;
                    http.Request.Headers["X-Application-Id"] = "73";
                    await database.InsertWithDiffLogAsync(new SessionKeyEntity { Id = 89, Kid = "unknown", Secret = plain });
                    http.Items["AuthorizedPlatformAction"] = true;
                    await database.InsertWithDiffLogAsync(new SessionKeyEntity { Id = 90, Kid = "platform", Secret = plain });
                    http.Items.Remove("AuthorizedPlatformAction");
                    http.Items["AuthorizedApplicationId"] = 72L;
                    http.Items["AuthorizedSourceModule"] = "sessionKey";
                    await database.InsertWithDiffLogAsync(new SessionKeyEntity { Id = 91, Kid = "audit-key", Secret = plain, Remark = "audit" });
                    var global = await database.Queryable<SystemLogDiffEntity>().ToListAsync();
                    Assert.Equal(new[] { "Global", "Unknown" }, global.Select(entry => entry.EventScope).OrderBy(scope => scope));
                    Assert.All(global, entry => Assert.Null(entry.ApplicationId));
                    var row = Assert.Single(await database.Queryable<LogDiffEntity>().ToListAsync());
                    Assert.Equal(72L, row.ApplicationId);
                    Assert.Equal("sessionKey", row.SourceModule);
                    Assert.Equal("Application", row.EventScope);
                    var snapshots = string.Join("|", row.BeforeData, row.AfterData, row.Snapshot, row.BusinessData, row.Sql, row.Parameters);
                    Assert.DoesNotContain(plain, snapshots);
                    Assert.Contains("******", snapshots);
                }
                finally
                {
                    contextAccessor.HttpContext = previous;
                }
            }
        }
        finally
        {
            File.Delete(databasePath);
        }
    }
}
