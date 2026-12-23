using GameFrameX.Core.Tests.Application;
using Mapster;
using System.Threading;
using GameFrameX.Application.Audit.Logging;
using GameFrameX.Application.Audit.Logging.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.Logging;

/// <summary>
/// 日志分页 searchKey 模糊过滤守护：BaseLogService.QueryPagedAsync 按各日志服务声明的
/// <c>SearchableTextColumns</c> 多列 OR Contains 模糊匹配；空 searchKey 不变；与时间范围条件 AND 叠加。
/// </summary>
public sealed class LogPageSearchKeyFilterTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gfx_log_searchkey_{Guid.NewGuid():N}.db");
    private readonly SqlSugarScope _db;
    private readonly AuditLogTestAuthorization _authorization;
    private bool _platform;
    private long _visitId;
    private long _operationId;
    private long _exceptionId;
    private long _diffId;

    public LogPageSearchKeyFilterTests()
    {
        var config = new ConnectionConfig
        {
            ConfigId = "main", DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={_dbPath}",
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _db = new SqlSugarScope(new List<ConnectionConfig> { config });
        SqlSugarUnifiedConfig.ConfigureBaseFilters(_db);
        _authorization = new AuditLogTestAuthorization(_db);
        _db.CodeFirst.InitTables(
            typeof(GameFrameX.Entity.System.SystemUserEntity),
            typeof(SystemLogVisitEntity),
            typeof(LogVisitEntity),
            typeof(SystemLogOperationEntity),
            typeof(LogOperationEntity),
            typeof(SystemLogExceptionEntity),
            typeof(LogExceptionEntity),
            typeof(SystemLogDiffEntity),
            typeof(LogDiffEntity));
    }

    public void Dispose()
    {
        _authorization.Dispose();
        _db.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }

    [Fact]
    public async Task VisitLog_EmptySearchKey_BehavesLikeBaseline()
    {
        await SeedVisitAsync("登录页", "alice", "10.0.0.1", "上海");
        await SeedVisitAsync("控制台", "bob", "10.0.0.2", "北京");

        var service = BuildVisitService();
        var page = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, });

        Assert.Equal(2, page.Total);
    }

    [Fact]
    public async Task VisitLog_SearchKey_MatchesMultipleColumns_OrRelation()
    {
        await SeedVisitAsync("登录页", "alice", "10.0.0.1", "上海");
        await SeedVisitAsync("控制台", "bob", "10.0.0.2", "北京");
        await SeedVisitAsync("仪表盘", "carol", "192.168.1.5", "深圳");

        var service = BuildVisitService();

        // 命中 ActionName="控制台"
        var byAction = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "控制台", });
        Assert.Single(byAction.Items);
        Assert.Equal("bob", byAction.Items.First().Account);

        // 命中 RemoteIp="192.168.1.5"
        var byIp = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "192.168", });
        Assert.Single(byIp.Items);
        Assert.Equal("carol", byIp.Items.First().Account);

        // 命中 Account="alice"
        var byAccount = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "alice", });
        Assert.Single(byAccount.Items);
        Assert.Equal("alice", byAccount.Items.First().Account);

        // 不命中任何列
        var none = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "不存在的关键字", });
        Assert.Empty(none.Items);
    }

    [Fact]
    public async Task VisitLog_SearchKey_TrimsWhitespace()
    {
        await SeedVisitAsync("登录页", "alice", "10.0.0.1", "上海");

        var service = BuildVisitService();
        var page = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "   alice   ", });

        Assert.Single(page.Items);
        Assert.Equal("alice", page.Items.First().Account);
    }

    [Fact]
    public async Task OperationLog_SearchKey_MatchesRequestUrlAndMessage()
    {
        await SeedOperationAsync("GET", "/api/user/page", "user list", "ok");
        await SeedOperationAsync("POST", "/api/user/add", "user create", "ok");
        await SeedOperationAsync("GET", "/api/globalDictionary/page", "dict list", "ok");

        var service = BuildOperationService();

        // 命中 RequestUrl
        var byUrl = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "user", });
        Assert.Equal(2, byUrl.Total);

        // 命中 Message
        var byMessage = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "dict list", });
        Assert.Single(byMessage.Items);
    }

    [Fact]
    public async Task ExceptionLog_SearchKey_MatchesSameColumns()
    {
        await SeedExceptionAsync("GET", "/api/gameOrder/submit", "biz error: order amount invalid");
        await SeedExceptionAsync("POST", "/api/gamePayment/recharge", "stack overflow at GamePaymentService");

        var service = BuildExceptionService();

        var byMessage = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "stack overflow", });
        Assert.Single(byMessage.Items);

        var byUrl = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "submit", });
        Assert.Single(byUrl.Items);
    }

    [Fact]
    public async Task DiffLog_SearchKey_MatchesDiffTypeAndSql_ExcludesBigString()
    {
        await SeedDiffAsync(diffType: "Insert", sql: "INSERT INTO foo VALUES (1)", beforeData: "{\"old\":1}");
        await SeedDiffAsync(diffType: "Update", sql: "UPDATE foo SET a=1", beforeData: "contains-keyword-in-beforedata");

        var service = BuildDiffService();

        // 命中 DiffType
        var byDiffType = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "Insert", });
        Assert.Single(byDiffType.Items);

        // 命中 Sql
        var bySql = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "UPDATE", });
        Assert.Single(bySql.Items);

        // 不命中 BigString（BeforeData 即使包含关键字也不应返回，排除验证）
        var notMatched = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20, SearchKey = "beforedata", });
        Assert.Empty(notMatched.Items);
    }

    [Fact]
    public async Task SearchKey_CombinesWithTimeRange_AsAndCondition()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await InsertAuditAsync<LogVisitEntity, SystemLogVisitEntity>(new LogVisitEntity
        {
            Id = Interlocked.Increment(ref _visitId),
            DisplayTitle = "old hit", Account = "alice", ActionName = "X", CreatedTime = now - 10_000,
        });
        await InsertAuditAsync<LogVisitEntity, SystemLogVisitEntity>(new LogVisitEntity
        {
            Id = Interlocked.Increment(ref _visitId),
            DisplayTitle = "new hit", Account = "alice", ActionName = "Y", CreatedTime = now + 10_000,
        });
        await InsertAuditAsync<LogVisitEntity, SystemLogVisitEntity>(new LogVisitEntity
        {
            Id = Interlocked.Increment(ref _visitId),
            DisplayTitle = "old miss", Account = "bob", ActionName = "Z", CreatedTime = now - 10_000,
        });

        var service = BuildVisitService();
        // searchKey="hit" + 时间范围(只保留最近) => 仅 new hit
        var page = await _authorization.For(service, "page").PageAsync(new PageLogRequest
        {
            Page = 1,
            PageSize = 20,
            SearchKey = "hit",
            StartTime = now,
            EndTime = now + 86_400,
        });

        Assert.Single(page.Items);
        Assert.Equal("alice", page.Items.First().Account);
        Assert.Equal("Y", page.Items.First().ActionName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EveryAccount_SeesCurrentAndHistoricalLogs_AndClearsBoth(bool superAdmin)
    {
        _platform = superAdmin;
        await SeedVisitAsync("current", "operator", "127.0.0.1", "local");
        await SeedOperationAsync("POST", "/current", "current operation", "200");
        await SeedExceptionAsync("POST", "/current", "current exception");
        await SeedDiffAsync("Insert", "current SQL", "before");
        await InsertAuditAsync<LogVisitEntity, SystemLogVisitEntity>(new LogVisitEntity
        { Id = 100, Account = "historical", CreatedTime = 1 });
        await InsertAuditAsync<LogOperationEntity, SystemLogOperationEntity>(new LogOperationEntity
        { Id = 100, Message = "historical", CreatedTime = 1 });
        await InsertAuditAsync<LogExceptionEntity, SystemLogExceptionEntity>(new LogExceptionEntity
        { Id = 100, Message = "historical", CreatedTime = 1 });
        await InsertAuditAsync<LogDiffEntity, SystemLogDiffEntity>(new LogDiffEntity
        { Id = 100, DiffType = "historical", CreatedTime = 1 });
        var visits = BuildVisitService();
        var operations = BuildOperationService();
        var exceptions = BuildExceptionService();
        var differences = BuildDiffService();
        var input = new PageLogRequest { Page = 1, PageSize = 20, OrderBy = "createdTime", IsDescending = true };
        Assert.Equal(2, (await _authorization.For(visits, "page").PageAsync(input)).Total);
        var operationPage = await _authorization.For(operations, "page").PageAsync(input);
        Assert.Equal(2, operationPage.Total);
        Assert.Equal("current operation", operationPage.Items.First().Message);
        Assert.Equal(2, (await _authorization.For(exceptions, "page").PageAsync(input)).Total);
        Assert.Equal(2, (await _authorization.For(differences, "page").PageAsync(input)).Total);
        var historical = await _authorization.For(visits, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 1, SearchKey = "historical" });
        Assert.Equal("historical", Assert.Single(historical.Items).Account);
        var operationExport = (Microsoft.AspNetCore.Mvc.FileStreamResult)await _authorization.For(operations, "export").ExportLogOpAsync(new LogRequest());
        using (operationExport.FileStream)
        {
            Assert.True(operationExport.FileStream.Length > 0);
        }
        Assert.True(await _authorization.For(visits, "clear").ClearAsync());
        Assert.True(await _authorization.For(operations, "clear").ClearAsync());
        Assert.True(await _authorization.For(exceptions, "clear").ClearAsync());
        Assert.True(await _authorization.For(differences, "clear").ClearAsync());
        Assert.Equal(0, (await _authorization.For(visits, "page").PageAsync(input)).Total);
        Assert.Equal(0, (await _authorization.For(operations, "page").PageAsync(input)).Total);
        Assert.Equal(0, (await _authorization.For(exceptions, "page").PageAsync(input)).Total);
        Assert.Equal(0, (await _authorization.For(differences, "page").PageAsync(input)).Total);
    }

    private Task InsertAuditAsync<TApp, TPlatform>(TApp row)
        where TApp : class, new() where TPlatform : class, new()
    {
        if (_platform)
        {
            var platform = row.Adapt<TPlatform>();
            typeof(TPlatform).GetProperty(nameof(GameFrameX.Entity.Log.LogAuditFields.EventScope))!.SetValue(platform, "Global");
            return _db.Insertable(platform).ExecuteCommandAsync();
        }
        typeof(TApp).GetProperty(nameof(GameFrameX.Entity.Log.LogAuditFields.EventScope))!.SetValue(row, "Application");
        typeof(TApp).GetProperty(GameFrameX.Core.SqlSugar.OwnershipMigration.OwnershipMigrationSchema.ApplicationIdentifierMember)!.SetValue(row, ReadServiceTestAuthorization.ApplicationId);
        typeof(TApp).GetProperty(nameof(GameFrameX.Entity.Log.LogAuditFields.SourceModule))!.SetValue(row, "gameMail");
        return _db.Insertable(row).ExecuteCommandAsync();
    }


    private async Task SeedVisitAsync(string displayTitle, string account, string remoteIp, string location)
    {
        var id = Interlocked.Increment(ref _visitId);
        await InsertAuditAsync<LogVisitEntity, SystemLogVisitEntity>(new LogVisitEntity
        {
            Id = id,
            DisplayTitle = displayTitle,
            Account = account,
            RealName = account,
            ActionName = displayTitle,
            RemoteIp = remoteIp,
            Location = location,
            Browser = "Chrome",
            Os = "Linux",
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });
    }

    private async Task SeedOperationAsync(string httpMethod, string requestUrl, string message, string status)
    {
        var id = Interlocked.Increment(ref _operationId);
        await InsertAuditAsync<LogOperationEntity, SystemLogOperationEntity>(new LogOperationEntity
        {
            Id = id,
            HttpMethod = httpMethod,
            RequestUrl = requestUrl,
            Message = message,
            Status = status,
            Account = "tester",
            ActionName = "test",
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });
    }

    private async Task SeedExceptionAsync(string httpMethod, string requestUrl, string message)
    {
        var id = Interlocked.Increment(ref _exceptionId);
        await InsertAuditAsync<LogExceptionEntity, SystemLogExceptionEntity>(new LogExceptionEntity
        {
            Id = id,
            HttpMethod = httpMethod,
            RequestUrl = requestUrl,
            Message = message,
            Exception = message,
            Account = "tester",
            ActionName = "test",
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });
    }

    private async Task SeedDiffAsync(string diffType, string sql, string beforeData)
    {
        var id = Interlocked.Increment(ref _diffId);
        await InsertAuditAsync<LogDiffEntity, SystemLogDiffEntity>(new LogDiffEntity
        {
            Id = id,
            DiffType = diffType,
            Sql = sql,
            BeforeData = beforeData,
            AfterData = "after",
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });
    }

    [Fact]
    public async Task OperatorPageAndDetailPayloadAndExport_ExcludeSuperAdminIncludingLogin_AndRedactLegacyCredentials()
    {
        const string plain = "historical-credential-23456";
        var root = new GameFrameX.Entity.System.SystemUserEntity { Id = 999, Account = "renamed-root", AccountType = AccountTypeEnum.SuperAdmin, IsDeleted = true };
        foreach (var property in root.GetType().GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite && property.GetValue(root) == null))
        {
            property.SetValue(root, string.Empty);
        }

        await _db.Insertable(root).ExecuteCommandAsync();
        await _db.Insertable(new[]
        {
            new SystemLogOperationEntity { EventScope = "Global", Id = 501, Account = "renamed-root", CreatedId = 999, Message = "root-record" },
            new SystemLogOperationEntity { EventScope = "Global", Id = 502, Account = "superadmin", CreatedId = 0, Message = "root-login-record" },
            new SystemLogOperationEntity { EventScope = "Global", Id = 503, Account = "operator", CreatedId = 2001, Message = "{\"Password\":\"" + plain + "\",\"AccessToken\":\"" + plain + "\"}" },
            new SystemLogOperationEntity { EventScope = "Global", Id = 504, Account = "renamed-account", CreatedId = 999, Message = "root-id-record" },
        }).ExecuteCommandAsync();
        await _db.Insertable(new SystemLogOperationEntity { EventScope = "Global", Id = 601, Account = "renamed-root", CreatedId = 0, Message = "historical-root-login-record" }).ExecuteCommandAsync();
        foreach (var platformRow in await _db.Queryable<SystemLogOperationEntity>().ToListAsync())
        {
            await InsertAuditAsync<LogOperationEntity, SystemLogOperationEntity>(platformRow.Adapt<LogOperationEntity>());
        }
        var service = BuildOperationService();
        var page = await _authorization.For(service, "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20 });
        var own = Assert.Single(page.Items);
        Assert.Equal(503, own.Id);
        // 页面详情直接展示分页行 Message，没有独立 detail HTTP 入口。
        Assert.DoesNotContain(plain, own.Message);
        var file = (Microsoft.AspNetCore.Mvc.FileStreamResult)await _authorization.For(service, "export").ExportLogOpAsync(new LogRequest());
        using (file.FileStream)
        { using (var archive = new global::System.IO.Compression.ZipArchive(file.FileStream))
        {
            var content = string.Join("", archive.Entries.Where(entry => entry.FullName.EndsWith(".xml")).Select(entry =>
            {
                using (var reader = new StreamReader(entry.Open()))
                {
                    return reader.ReadToEnd();
                }
            }));
            Assert.DoesNotContain("root-record", content);
            Assert.DoesNotContain("root-login-record", content);
            Assert.DoesNotContain("root-id-record", content);
            Assert.DoesNotContain(plain, content);
            Assert.Contains("******", content);
        } }

        Assert.True(await _authorization.For(service, "clear").ClearAsync());
        Assert.Equal(4, await _db.Queryable<LogOperationEntity>().CountAsync());
        _platform = true;
        Assert.Equal(5, (await _authorization.For(BuildOperationService(), "page").PageAsync(new PageLogRequest { Page = 1, PageSize = 20 })).Total);
    }

    private LogVisitService BuildVisitService()
    {
        var systemRepo = new SqlSugarRepository<SystemLogVisitEntity> { Context = _db };
        var repo = new SqlSugarRepository<LogVisitEntity> { Context = _db };
        var user = new CurrentUserContext(new HttpContextAccessor());
        return _platform ? new GlobalLogVisitService(systemRepo, repo, user) : new LogVisitService(systemRepo, repo, user);
    }

    private LogOperationService BuildOperationService()
    {
        var systemRepo = new SqlSugarRepository<SystemLogOperationEntity> { Context = _db };
        var repo = new SqlSugarRepository<LogOperationEntity> { Context = _db };
        var user = new CurrentUserContext(new HttpContextAccessor());
        return _platform ? new GlobalLogOperationService(systemRepo, repo, user) : new LogOperationService(systemRepo, repo, user);
    }

    private LogExceptionService BuildExceptionService()
    {
        var systemRepo = new SqlSugarRepository<SystemLogExceptionEntity> { Context = _db };
        var repo = new SqlSugarRepository<LogExceptionEntity> { Context = _db };
        var user = new CurrentUserContext(new HttpContextAccessor());
        return _platform ? new GlobalLogExceptionService(systemRepo, repo, user) : new LogExceptionService(systemRepo, repo, user);
    }

    private LogDiffService BuildDiffService()
    {
        var systemRepo = new SqlSugarRepository<SystemLogDiffEntity> { Context = _db };
        var repo = new SqlSugarRepository<LogDiffEntity> { Context = _db };
        var user = new CurrentUserContext(new HttpContextAccessor());
        return _platform ? new GlobalLogDiffService(systemRepo, repo, user) : new LogDiffService(systemRepo, repo, user);
    }

}
