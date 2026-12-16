using System.Text.Json;
using GameFrameX.Core.Tests.Authorization.Evidence;
using Npgsql;
using static GameFrameX.Core.Tests.Authorization.Evidence.AuthorizationEvidenceEnvironment;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 决策与副作用样本的只读导出：用冻结用例表对正式宿主逐一发起真实请求，记录每条请求的 HTTP 状态、业务码、
/// 返回形状、审计归属与业务表计数变化。合成身份、角色、应用与业务样本行只在首次缺少时经正式接口或直接 SQL 建立，
/// 之后每轮复用；期望结果由旧版运行产生，候选逐行对齐。
/// </summary>
public sealed class AuthorizationEvidenceDecisionTests
{
    [SkippableFact]
    public async Task Export_Decisions_ReplaysFrozenCasesAgainstRealHost()
    {
        var directory = ResolveDirectory();
        Skip.If(directory == null, "未配置 " + DirectoryVariable + "，跳过证据导出。");

        var phase = Phase;
        if (string.IsNullOrEmpty(phase))
        {
            throw new InvalidOperationException("缺少阶段标签 " + PhaseVariable + "。");
        }

        var output = Path.Combine(directory, phase);
        Directory.CreateDirectory(output);
        AuthorizationEvidenceCases.WriteCases(Path.Combine(directory, "cases.tsv"));
        var store = EvidenceIdentityStore.Load();
        using var database = EvidenceDatabase.Open();
        using var host = EvidenceHostClient.Create();
        var tokens = await EnsureIdentitiesAsync(host, database, store);
        var header = database.Header();
        await using var audit = await AuditTrail.OpenAsync(Require(DatabaseVariable));
        await audit.MarkAsync();

        var decisions = new List<IEnumerable<object?>>
        {
            new object[] { "phase", "source_version", "case_id", "matrix", "identity", "http_method", "route", "application", "checkpoint", "status", "code", "message", "data_digest", "audit_log_rows", "audit_attribution", "system_log_rows", "evidence_status" },
        };
        var effects = new List<IEnumerable<object?>>
        {
            new object[] { "phase", "source_version", "case_id", "effect_type", "target", "before", "after", "delta" },
        };
        foreach (var item in AuthorizationEvidenceCases.All)
        {
            var token = tokens[item.Identity];
            var application = item.Application == null ? null : RequireApplicationId(store, item.Application);
            var applicationKey = application == null ? (long?)null : long.Parse(application);
            var body = BuildBody(item.BodyKind, store);
            var route = item.Method == "GET" && body != null ? item.Route + "?" + string.Join("&", JsonSerializer.SerializeToElement(body).EnumerateObject().Select(p => p.Name + "=" + Uri.EscapeDataString(p.Value.ToString()))) : item.Route;
            var before = await database.CountsAsync(applicationKey);
            await audit.MarkAsync();
            var started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var response = await host.SendAsync(token, item.Method, route, item.Method == "GET" ? null : body, application);
            var account = item.Identity == EvidenceIdentity.Anonymous ? string.Empty : store.AccountOf(item.Identity);
            var actionExecuted = response.Status is not (401 or 403);
            var auditRows = await audit.WaitForAsync(account, item.Route, started, actionExecuted);
            var after = await database.CountsAsync(applicationKey);
            decisions.Add(new object[]
            {
                phase, header, item.CaseId, item.Matrix, item.Identity, item.Method, item.Route, item.Application ?? string.Empty, "jwt", response.Status, response.Code, response.Message, response.DataDigest,
                auditRows.Count(r => r.Table == "log_operation"), string.Join("|", auditRows.Select(r => r.Table + ":" + r.Scope + ":" + r.Application + ":" + r.Module).Distinct()),
                auditRows.Count(r => r.Table == "system_log_operation"), "observed",
            });
            foreach (var table in before.Keys)
            {
                effects.Add(new object[] { phase, header, item.CaseId, "row-count", table, before[table], after[table], after[table] - before[table] });
            }

            effects.Add(new object[] { phase, header, item.CaseId, "audit", "operation_log", auditRows.Count, auditRows.Count, auditRows.Count });
        }

        WriteTsv(Path.Combine(output, "decisions.tsv"), decisions);
        WriteTsv(Path.Combine(output, "effects.tsv"), effects);
        database.ExportIdentities(output);
    }

    private static string RequireApplicationId(EvidenceIdentityStore store, string code)
    {
        return store.ApplicationId(code) ?? throw new InvalidOperationException("应用 " + code + " 尚未建立。");
    }

    private static object? BuildBody(string kind, EvidenceIdentityStore store) => kind switch
    {
        "OrderDetail" => new { id = store.BusinessId("orderA") },
        "MissingOrderDetail" => new { id = "1" },
        "MailDetail" => new { id = store.BusinessId("mailA") },
        "MailCampaignDetail" => new { id = store.BusinessId("campaignA") },
        "FulfillmentDetail" => new { id = store.BusinessId("fulfillmentA") },
        "Page" => new { page = 1, pageSize = 10 },
        "Select" => new { searchKey = string.Empty, pageSize = 10 },
        "OrderAdd" => new { },
        _ => null,
    };

    /// <summary>
    /// 建立并登录全部合成身份。每一步都先查库再决定是否执行，中断后重跑不会重复创建；应用由首个业务管理员创建，使超管不自动成为应用管理员。
    /// </summary>
    private static async Task<Dictionary<EvidenceIdentity, string?>> EnsureIdentitiesAsync(EvidenceHostClient host, EvidenceDatabase database, EvidenceIdentityStore store)
    {
        var superToken = await host.LoginAsync("superadmin", Require(SuperAdministratorPasswordVariable));
        var adminToken = await host.LoginAsync(store.AccountOf(EvidenceIdentity.FirstInstallAdministrator), Require(PasswordVariable));
        await CreateApplicationAsync(host, adminToken, store, database, AuthorizationEvidenceCases.ApplicationA);
        await CreateApplicationAsync(host, adminToken, store, database, AuthorizationEvidenceCases.ApplicationB);
        var applicationA = long.Parse(RequireApplicationId(store, AuthorizationEvidenceCases.ApplicationA));
        var applicationB = long.Parse(RequireApplicationId(store, AuthorizationEvidenceCases.ApplicationB));

        var menus = database.MenuIds("gameOrderEntity:page", "gameOrderEntity:detail", "gameMailEntity:page", "gameMailEntity:detail", "mailCampaign:detail", "gameMailEntity:add", "gameMailEntity:update", "systemRole:page", "gameMailTemplateCategoryEntity:page", "gameMailTemplateCategoryEntity:Select");
        var platformRole = await CreateRoleAsync(host, adminToken, database, AuthorizationEvidenceCases.PlatformRole, 0, menus["systemRole:page"]);
        var readerRole = await CreateRoleAsync(host, adminToken, database, AuthorizationEvidenceCases.ReaderRole, 1, menus["gameOrderEntity:page"], menus["gameMailEntity:page"], menus["gameMailTemplateCategoryEntity:page"]);
        var detailRole = await CreateRoleAsync(host, adminToken, database, AuthorizationEvidenceCases.DetailRole, 1, menus["gameOrderEntity:page"], menus["gameOrderEntity:detail"], menus["gameMailEntity:page"], menus["gameMailEntity:detail"], menus["gameMailTemplateCategoryEntity:page"], menus["gameMailTemplateCategoryEntity:Select"]);
        var publisherRole = await CreateRoleAsync(host, adminToken, database, AuthorizationEvidenceCases.PublisherRole, 1, menus["gameMailEntity:page"], menus["gameMailEntity:add"], menus["gameMailEntity:update"]);

        var platformUser = await EnsureUserAsync(host, adminToken, store, database, EvidenceIdentity.PlatformOperator);
        var readerUser = await EnsureUserAsync(host, adminToken, store, database, EvidenceIdentity.ApplicationReaderA);
        var detailUser = await EnsureUserAsync(host, adminToken, store, database, EvidenceIdentity.ApplicationDetailA);
        var publisherUser = await EnsureUserAsync(host, adminToken, store, database, EvidenceIdentity.ApplicationPublisherB);
        await EnsureUserAsync(host, adminToken, store, database, EvidenceIdentity.ZeroGrant);
        if (!database.HasPlatformRole(platformUser, platformRole))
        {
            await SuccessAsync(host, adminToken, "api/user/grantrole", new { userId = platformUser, roleIdList = new[] { platformRole } }, null);
        }

        var superId = database.SuperAdministratorId();
        await EnsureMembershipAsync(host, adminToken, database, applicationA, readerUser, readerRole);
        await EnsureMembershipAsync(host, adminToken, database, applicationA, detailUser, detailRole);
        await EnsureMembershipAsync(host, adminToken, database, applicationB, publisherUser, publisherRole);
        await EnsureMembershipAsync(host, adminToken, database, applicationA, superId, readerRole);
        store.SaveNamed("business:orderA", EvidenceDatabase.SampleIds.SampleOrderA);
        store.SaveNamed("business:mailA", EvidenceDatabase.SampleIds.SampleMailA);
        store.SaveNamed("business:campaignA", EvidenceDatabase.SampleIds.SampleCampaignA);
        store.SaveNamed("business:fulfillmentA", EvidenceDatabase.SampleIds.SampleFulfillmentA);
        database.InsertBusinessSamples(applicationA, applicationB);

        var tokens = new Dictionary<EvidenceIdentity, string?>
        {
            [EvidenceIdentity.Anonymous] = null,
            [EvidenceIdentity.SuperAdministrator] = superToken,
            [EvidenceIdentity.FirstInstallAdministrator] = adminToken,
        };
        foreach (var identity in new[] { EvidenceIdentity.PlatformOperator, EvidenceIdentity.ApplicationReaderA, EvidenceIdentity.ApplicationDetailA, EvidenceIdentity.ApplicationPublisherB, EvidenceIdentity.ZeroGrant })
        {
            tokens[identity] = await host.LoginAsync(store.AccountOf(identity), store.PasswordOf(identity)!);
        }

        return tokens;
    }

    private static async Task EnsureMembershipAsync(EvidenceHostClient host, string token, EvidenceDatabase database, long applicationId, long userId, long roleId)
    {
        if (database.HasMembership(applicationId, userId, roleId))
        {
            return;
        }

        await SuccessAsync(host, token, "api/applicationMember/grant", new { applicationId, userId, roleIds = new[] { roleId } }, applicationId);
    }

    private static async Task<long> EnsureUserAsync(EvidenceHostClient host, string token, EvidenceIdentityStore store, EvidenceDatabase database, EvidenceIdentity identity)
    {
        var account = store.AccountOf(identity);
        var existing = database.UserIdOf(account);
        if (existing != null && store.Has(identity))
        {
            return existing.Value;
        }

        if (existing == null)
        {
            var created = await host.SendAsync(token, "POST", "api/user/add", new { account, realName = account, accountType = 888, roleIdList = Array.Empty<long>() }, null);
            existing = await DataAsync(created, "user/add " + account);
        }

        var reset = await host.SendAsync(token, "POST", "api/user/resetpwd", new { id = existing.Value }, null);
        var password = await DataAsync<string>(reset, "user/resetpwd " + account, "newPassword");
        store.Save(account, existing.Value, password);
        return existing.Value;
    }

    private static async Task CreateApplicationAsync(EvidenceHostClient host, string token, EvidenceIdentityStore store, EvidenceDatabase database, string code)
    {
        var existing = database.ApplicationIdByCode(code);
        if (existing != null)
        {
            store.SaveNamed("application:" + code, existing.Value);
            return;
        }

        var response = await host.SendAsync(token, "POST", "api/application/add", new { name = code, code }, null);
        store.SaveNamed("application:" + code, await DataAsync(response, "application/add " + code));
    }

    /// <summary>角色新增接口无返回体，标识按编码从库中回读；已存在的编码直接复用。</summary>
    private static async Task<long> CreateRoleAsync(EvidenceHostClient host, string token, EvidenceDatabase database, string code, int usage, params long[] menus)
    {
        var existing = database.RoleIdByCode(code);
        if (existing != null)
        {
            return existing.Value;
        }

        await SuccessAsync(host, token, "api/role/add", new { name = code, code, usage, isEnabled = true, menuIdList = menus }, null);
        return database.RoleIdByCode(code) ?? throw new InvalidOperationException("角色 " + code + " 创建后未读到。");
    }

    /// <summary>读取成功响应里的标识：业务码须为 0，标识按属性名不区分大小写查找，数字或字符串形态都接受。</summary>
    private static async Task<long> DataAsync(EvidenceHostClient.EvidenceResponse response, string step)
    {
        using var document = JsonDocument.Parse(response.Body);
        var root = document.RootElement;
        if (response.Status != 200 || !root.TryGetProperty("code", out var code) || code.GetInt32() != 0)
        {
            throw new InvalidOperationException(step + " 失败：HTTP " + response.Status + " " + response.Body);
        }

        var data = root.GetProperty("data");
        var value = data.ValueKind == JsonValueKind.Object
            ? data.EnumerateObject().First(p => p.Name.Equals("id", StringComparison.OrdinalIgnoreCase)).Value
            : data;
        return value.ValueKind == JsonValueKind.String ? long.Parse(value.GetString()!) : value.GetInt64();
    }

    private static async Task<T> DataAsync<T>(EvidenceHostClient.EvidenceResponse response, string step, string property)
    {
        using var document = JsonDocument.Parse(response.Body);
        if (response.Status != 200 || document.RootElement.GetProperty("code").GetInt32() != 0)
        {
            throw new InvalidOperationException(step + " 失败：HTTP " + response.Status + " " + response.Body);
        }

        var data = document.RootElement.GetProperty("data");
        return data.EnumerateObject().First(p => p.Name.Equals(property, StringComparison.OrdinalIgnoreCase)).Value.Deserialize<T>()!;
    }

    private static async Task SuccessAsync(EvidenceHostClient host, string token, string route, object body, long? application)
    {
        var response = await host.SendAsync(token, "POST", route, body, application?.ToString());
        using var document = JsonDocument.Parse(response.Body);
        if (response.Status != 200 || document.RootElement.GetProperty("code").GetInt32() != 0)
        {
            throw new InvalidOperationException(route + " 失败：HTTP " + response.Status + " " + response.Body);
        }
    }
}

/// <summary>
/// 审计归属追踪：按两张操作日志表各自的主键水位读取本轮新增行，只导出范围、应用与来源模块，不导出日志正文。
/// </summary>
internal sealed class AuditTrail : IAsyncDisposable
{
    private readonly NpgsqlConnection _connection;

    private long _applicationWatermark;

    private long _platformWatermark;

    private AuditTrail(NpgsqlConnection connection)
    {
        _connection = connection;
    }

    internal sealed record AuditRow(string Table, string Scope, string Application, string Module, string Account, string Path, long Time);

    public static async Task<AuditTrail> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return new AuditTrail(connection);
    }

    /// <summary>记录当前水位；之后的请求日志按水位读取。</summary>
    public async Task MarkAsync()
    {
        _applicationWatermark = await ScalarAsync("SELECT coalesce(max(id), 0) FROM log_operation_entity");
        _platformWatermark = await ScalarAsync("SELECT coalesce(max(id), 0) FROM system_log_operation_entity");
    }

    /// <summary>
    /// 操作日志在响应之后异步写入，按账号、路径与时间轮询到本次请求的日志行为止；未执行动作的拒绝没有日志行，等待后返回空。
    /// </summary>
    public async Task<List<AuditRow>> WaitForAsync(string account, string routePath, long sinceUnixSeconds, bool actionExecuted)
    {
        var deadline = DateTime.UtcNow.Add(actionExecuted ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(600));
        while (true)
        {
            var rows = await RowsAsync(account, routePath, sinceUnixSeconds - 1);
            if (rows.Count > 0 || DateTime.UtcNow >= deadline)
            {
                return rows;
            }

            await Task.Delay(100);
        }
    }

    private async Task<List<AuditRow>> RowsAsync(string account, string routePath, long since)
    {
        var rows = new List<AuditRow>();
        const string application = "SELECT 'log_operation', coalesce(event_scope, ''), coalesce(application_id::text, ''), coalesce(source_module, ''), coalesce(account, ''), coalesce(request_url, ''), log_date_time FROM log_operation_entity WHERE id > @w AND log_date_time >= @since AND request_url LIKE @p AND account = @a";
        const string platform = "SELECT 'system_log_operation', coalesce(event_scope, ''), coalesce(application_id::text, ''), coalesce(source_module, ''), coalesce(account, ''), coalesce(request_url, ''), log_date_time FROM system_log_operation_entity WHERE id > @w AND log_date_time >= @since AND request_url LIKE @p AND account = @a";
        foreach (var sql in new[] { application, platform })
        {
            await using var command = new NpgsqlCommand(sql, _connection);
            command.Parameters.AddWithValue("w", sql.StartsWith("SELECT 'log_operation'") ? _applicationWatermark : _platformWatermark);
            command.Parameters.AddWithValue("since", since);
            command.Parameters.AddWithValue("p", "%/" + routePath + "%");
            command.Parameters.AddWithValue("a", account);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                rows.Add(new AuditRow(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetInt64(6)));
            }
        }

        return rows;
    }

    private async Task<long> ScalarAsync(string sql)
    {
        await using var command = new NpgsqlCommand(sql, _connection);
        var value = await command.ExecuteScalarAsync();
        return value == null || value is DBNull ? 0 : Convert.ToInt64(value);
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}
