using System.Reflection;
using GameFrameX.Core.Authorization;
using Npgsql;
using static GameFrameX.Core.Tests.Authorization.Evidence.AuthorizationEvidenceEnvironment;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 授权结构证据的只读导出夹具。端点、声明、继承链与目录全部取自真实 MVC 动作描述符与反射，绑定、菜单、角色全部取自
/// 已由正式宿主完成目录同步的数据库。夹具不调用任何授权推导器，也不写库；每轮运行都输出同构文件，供新旧版本逐键对照。
/// </summary>
public sealed class AuthorizationEvidenceExportTests
{
    /// <summary>
    /// 导出端点表（声明与目录）、目录对账、绑定表、菜单表、角色表与继承分母表。
    /// </summary>
    [SkippableFact]
    public void Export_Structure_ReadsRealDescriptorsAndCatalogWithoutDerivation()
    {
        var directory = ResolveDirectory();
        Skip.If(directory == null, "未配置 " + DirectoryVariable + "，跳过证据导出。");

        Directory.CreateDirectory(directory);
        using var database = EvidenceDatabase.Open();
        var keys = AdminActionDescriptorCatalog.All;
        var catalog = database.Endpoints();
        var bindings = database.Bindings();

        ExportEndpoints(directory, keys, catalog);
        ExportReconciliation(directory, keys, catalog);
        ExportBindings(directory, bindings, catalog);
        database.ExportMenus(directory);
        database.ExportRoles(directory);
        ExportInherited(directory, keys, bindings);
        File.WriteAllText(Path.Combine(directory, "structure.sha256.tsv"), HashDirectory(directory)
            .Select(pair => pair.Key + "\t" + pair.Value + "\n").Aggregate(string.Concat));
    }

    private static void ExportEndpoints(string directory, IReadOnlyList<AdminActionKey> keys, Dictionary<string, EvidenceDatabase.EndpointRow> catalog)
    {
        var duplicates = keys.GroupBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "host", "http_method", "route_path", "concrete_type", "action_method", "declaring_type", "base_definition_type", "template_raw", "mvc_action_name",
                           "is_public", "is_authenticated_only", "is_platform_scoped", "is_mixed_scoped", "is_read_action",
                           "class_markers", "method_chain_markers", "marker_origin", "interface_sources", "duplicate_key_count", "conflict",
                           "db_endpoint_id", "db_http_method", "db_route_path", "db_is_public", "db_is_authenticated_only", "db_is_platform_scoped", "db_is_enabled", "db_is_deleted", "db_is_orphan", "db_last_seen" },
        };
        foreach (var key in keys)
        {
            var flags = AdminActionDescriptorCatalog.Flags(key);
            var type = key.ConcreteType;
            var chain = AdminActionDescriptorCatalog.DeclarationChain(key);
            var classMarkers = string.Join("|", type.GetCustomAttributes(inherit: true).Select(a => a.GetType().Name).Where(n => IsMarker(n)).OrderBy(n => n, StringComparer.Ordinal));
            var chainMarkers = string.Join(" > ", chain.Select(method => method.DeclaringType!.Name + "::" + method.Name + "[" + string.Join(",", AdminActionDescriptorCatalog.Markers(method)) + "]"));
            var origin = DescribeOrigin(flags, chain);
            var baseDefinition = key.Method.GetBaseDefinition();
            catalog.TryGetValue(key.Key, out var row);
            var conflict = DescribeConflict(flags);
            rows.Add(new object[]
            {
                AdminActionKey.Host, key.HttpMethod, key.RoutePath, type.FullName, key.Method.Name, key.Method.DeclaringType!.FullName,
                baseDefinition.DeclaringType!.FullName, key.Template, key.Descriptor.ActionName,
                flags["is_public"], flags["is_authenticated_only"], flags["is_platform_scoped"], flags["is_mixed_scoped"], flags["is_read_action"],
                classMarkers, chainMarkers, origin, string.Join("|", AdminActionDescriptorCatalog.InterfaceSources(key)), duplicates.GetValueOrDefault(key.Key, 1), conflict,
                row?.Id, row?.HttpMethod, row?.RoutePath, row?.IsPublic, row?.IsAuthenticatedOnly, row?.IsPlatformScoped, row?.IsEnabled, row?.IsDeleted, row?.IsOrphan, row?.LastSeenTime,
            });
        }

        WriteTsv(Path.Combine(directory, "endpoints.tsv"), rows);
    }

    private static void ExportReconciliation(string directory, IReadOnlyList<AdminActionKey> keys, Dictionary<string, EvidenceDatabase.EndpointRow> catalog)
    {
        var descriptorKeys = keys.Select(k => k.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "http_method", "route_path", "in_descriptors", "in_catalog", "catalog_enabled", "catalog_deleted", "catalog_orphan", "catalog_platform", "verdict" },
        };
        foreach (var key in descriptorKeys.Union(catalog.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.Ordinal))
        {
            var inDescriptors = descriptorKeys.Contains(key);
            catalog.TryGetValue(key, out var row);
            var inCatalog = row != null;
            var verdict = inDescriptors && inCatalog && row!.IsEnabled && !row.IsDeleted && !row.IsOrphan ? "match"
                : inDescriptors && inCatalog ? "catalog-state-differs"
                : inDescriptors ? "live-missing-from-catalog"
                : row!.IsOrphan && !row.IsEnabled ? "catalog-orphan-disabled"
                : "catalog-row-without-live-endpoint";
            var parts = key.Split(' ', 2);
            rows.Add(new object[] { parts[0], parts[1], inDescriptors, inCatalog, row?.IsEnabled, row?.IsDeleted, row?.IsOrphan, row?.IsPlatformScoped, verdict });
        }

        WriteTsv(Path.Combine(directory, "catalog-reconciliation.tsv"), rows);
    }

    private static void ExportBindings(string directory, List<EvidenceDatabase.BindingRow> bindings, Dictionary<string, EvidenceDatabase.EndpointRow> catalog)
    {
        var byEndpoint = bindings.ToLookup(b => b.EndpointId);
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "host", "http_method", "route_path", "endpoint_id", "endpoint_enabled", "endpoint_deleted", "endpoint_orphan", "binding_id", "menu_id", "menu_key", "menu_type", "menu_pid", "menu_permission",
                           "is_auto", "binding_deleted", "menu_deleted", "menu_enabled", "effective", "platform_roles", "application_templates" },
        };
        foreach (var endpoint in catalog.Values.OrderBy(e => e.HttpMethod, StringComparer.Ordinal).ThenBy(e => e.RoutePath, StringComparer.Ordinal))
        {
            var endpointBindings = byEndpoint[endpoint.Id].ToList();
            if (endpointBindings.Count == 0)
            {
                rows.Add(new object[] { AdminActionKey.Host, endpoint.HttpMethod, endpoint.RoutePath, endpoint.Id, endpoint.IsEnabled, endpoint.IsDeleted, endpoint.IsOrphan,
                    "", "", "", "", "", "", "", "", "", "no-binding", "", "" });
                continue;
            }

            foreach (var binding in endpointBindings.OrderBy(b => b.Id))
            {
                rows.Add(new object[] { AdminActionKey.Host, endpoint.HttpMethod, endpoint.RoutePath, endpoint.Id, endpoint.IsEnabled, endpoint.IsDeleted, endpoint.IsOrphan,
                    binding.Id, binding.MenuId, binding.MenuKey, binding.MenuType, binding.MenuPid, binding.MenuPermission, binding.IsAuto, binding.BindingDeleted, binding.MenuDeleted, binding.MenuEnabled,
                    binding.Effective ? "effective" : "dead", binding.PlatformRoles, binding.ApplicationTemplates });
            }
        }

        WriteTsv(Path.Combine(directory, "bindings.tsv"), rows);
    }

    private static void ExportInherited(string directory, IReadOnlyList<AdminActionKey> keys, List<EvidenceDatabase.BindingRow> bindings)
    {
        var byRoute = bindings.Where(b => b.Effective).ToLookup(b => b.RouteKey, StringComparer.OrdinalIgnoreCase);
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "host", "http_method", "route_path", "concrete_type", "generic_arguments", "action_method", "declaring_type", "chain", "interface_sources", "kind",
                           "domain", "identity", "read_action_declared_at", "binding_mode", "effective_menu_ids", "reason" },
        };
        foreach (var key in keys.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            var chain = AdminActionDescriptorCatalog.DeclarationChain(key);
            var interfaces = AdminActionDescriptorCatalog.InterfaceSources(key);
            var inherited = key.Method.DeclaringType != key.ConcreteType || chain.Count > 1 || interfaces.Count > 0;
            if (!inherited)
            {
                continue;
            }

            var flags = AdminActionDescriptorCatalog.Flags(key);
            var type = key.ConcreteType;
            var kind = chain.Count > 1 && key.Method.DeclaringType == type ? "override"
                : chain.Count > 1 ? "override-inherited"
                : key.Method.DeclaringType != type ? "direct-inherit"
                : "interface-implement";
            var domain = flags["is_platform_scoped"] ? "platform" : flags["is_mixed_scoped"] ? "mixed" : flags["is_public"] ? "public" : flags["is_authenticated_only"] ? "authenticated-only" : "application";
            var identity = flags["is_public"] ? "anonymous" : flags["is_authenticated_only"] ? "authenticated-only" : "authenticated";
            var readAt = string.Join("|", chain.Where(m => AdminActionDescriptorCatalog.Markers(m).Contains("ApplicationReadAction")).Select(m => m.DeclaringType!.Name + "::" + m.Name));
            var effective = byRoute[key.Key].ToList();
            var bindingMode = effective.Count == 0 ? "none" : effective.All(b => b.IsAuto) ? "auto" : effective.All(b => !b.IsAuto) ? "explicit" : "explicit+auto";
            var arguments = type.IsGenericType ? string.Join(",", type.GetGenericArguments().Select(a => a.Name)) : "";
            rows.Add(new object[]
            {
                AdminActionKey.Host, key.HttpMethod, key.RoutePath, type.FullName, arguments, key.Method.Name, key.Method.DeclaringType!.FullName,
                string.Join(" > ", chain.Select(m => m.DeclaringType!.FullName + "::" + m.Name)), string.Join("|", interfaces), kind,
                domain, identity, readAt, bindingMode, string.Join("|", effective.Select(b => b.MenuId.ToString()).OrderBy(v => v, StringComparer.Ordinal)),
                kind + (interfaces.Count > 0 ? "+interface" : "") + (chain.Count > 1 ? "+virtual-chain" : ""),
            });
        }

        WriteTsv(Path.Combine(directory, "inherited-" + (Environment.GetEnvironmentVariable("GFX_C418_EVIDENCE_TABLE") ?? "baseline") + ".tsv"), rows);
    }

    private static string DescribeOrigin(IReadOnlyDictionary<string, bool> flags, IReadOnlyList<MethodInfo> chain)
    {
        var parts = new List<string>();
        foreach (var flag in flags)
        {
            if (!flag.Value)
            {
                continue;
            }

            var declared = chain.FirstOrDefault(method => AdminActionDescriptorCatalog.Markers(method).Any(m => MarkerName(m) == flag.Key));
            parts.Add(flag.Key + "=" + (declared == null ? "class" : declared.DeclaringType!.Name + "::" + declared.Name));
        }

        return string.Join("|", parts);
    }

    private static string DescribeConflict(IReadOnlyDictionary<string, bool> flags)
    {
        var conflicts = new List<string>();
        if (flags["is_public"] && (flags["is_authenticated_only"] || flags["is_platform_scoped"] || flags["is_mixed_scoped"])) conflicts.Add("public+protected");
        if (flags["is_authenticated_only"] && (flags["is_platform_scoped"] || flags["is_mixed_scoped"])) conflicts.Add("authenticated-only+protected");
        if (flags["is_platform_scoped"] && flags["is_mixed_scoped"]) conflicts.Add("platform+mixed");
        return string.Join("|", conflicts);
    }

    private static bool IsMarker(string attributeName)
    {
        return attributeName is "AllowAnonymousAttribute" or "AuthenticatedOnlyAttribute" or "PlatformScopedAttribute" or "MixedScopedAttribute" or "ApplicationReadActionAttribute";
    }

    private static string MarkerName(string marker)
    {
        return marker switch
        {
            "AllowAnonymous" => "is_public",
            "AuthenticatedOnly" => "is_authenticated_only",
            "PlatformScoped" => "is_platform_scoped",
            "MixedScoped" => "is_mixed_scoped",
            _ => "is_read_action",
        };
    }
}

/// <summary>
/// 证据库的只读访问：只做 SELECT，列名与主库 snake_case 映射一致，不经过任何 ORM 过滤器。
/// </summary>
internal sealed class EvidenceDatabase : IDisposable
{
    /// <summary>合成业务样本的固定主键，落在正常雪花标识不会命中的区间。</summary>
    internal static class SampleIds
    {
        public const long SampleOrderA = 9_418_000_000_001;
        public const long SampleMailA = 9_418_000_000_002;
        public const long SampleCampaignA = 9_418_000_000_003;
        public const long SampleFulfillmentA = 9_418_000_000_004;
        public const long SampleMailB = 9_418_000_000_005;
        public const long SampleCampaignB = 9_418_000_000_006;
        public const long SampleAreaA = 9_418_000_000_010;
    }

    private readonly NpgsqlConnection _connection;

    private EvidenceDatabase(NpgsqlConnection connection)
    {
        _connection = connection;
    }

    public static EvidenceDatabase Open()
    {
        var connection = new NpgsqlConnection(Require(DatabaseVariable));
        connection.Open();
        return new EvidenceDatabase(connection);
    }

    /// <summary>一行查询结果，按列名取值。</summary>
    internal sealed class Row
    {
        private readonly Dictionary<string, object?> _values;

        public Row(NpgsqlDataReader reader)
        {
            _values = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                _values[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
        }

        public object? Raw(string column) => _values[column];

        public long Long(string column) => Convert.ToInt64(_values[column], global::System.Globalization.CultureInfo.InvariantCulture);

        public int Int(string column) => Convert.ToInt32(_values[column], global::System.Globalization.CultureInfo.InvariantCulture);

        public bool Bool(string column) => _values[column] is bool b ? b : Convert.ToInt64(_values[column], global::System.Globalization.CultureInfo.InvariantCulture) != 0;

        public string Str(string column) => _values[column] == null ? string.Empty : (string)_values[column];
    }

    internal sealed record EndpointRow(long Id, string HttpMethod, string RoutePath, bool IsPublic, bool IsAuthenticatedOnly, bool IsPlatformScoped, bool IsOrphan, bool IsEnabled, bool IsDeleted, long LastSeenTime)
    {
        public string Key => ApiEndpointIdentity.NormalizeHttpMethod(HttpMethod) + " " + ApiEndpointIdentity.NormalizeRoutePath(RoutePath);
    }

    internal sealed record BindingRow(long Id, long EndpointId, long MenuId, string? MenuKey, int MenuType, long MenuPid, string? MenuPermission, bool IsAuto, bool BindingDeleted, bool MenuDeleted, bool MenuEnabled,
        string HttpMethod, string RoutePath, string PlatformRoles, string ApplicationTemplates)
    {
        public bool Effective => !BindingDeleted && !MenuDeleted && MenuEnabled;

        public string RouteKey => ApiEndpointIdentity.NormalizeHttpMethod(HttpMethod) + " " + ApiEndpointIdentity.NormalizeRoutePath(RoutePath);
    }

    public Dictionary<string, EndpointRow> Endpoints()
    {
        const string sql = "SELECT id, http_method, route_path, is_public, is_authenticated_only, is_platform_scoped, is_orphan, is_enabled, is_deleted, last_seen_time FROM global_api_endpoint_entity";
        return Query(sql).Select(r => new EndpointRow(r.Long("id"), r.Str("http_method"), r.Str("route_path"), r.Bool("is_public"), r.Bool("is_authenticated_only"), r.Bool("is_platform_scoped"), r.Bool("is_orphan"), r.Bool("is_enabled"), r.Bool("is_deleted"), r.Long("last_seen_time")))
            .ToDictionary(e => e.Key, StringComparer.OrdinalIgnoreCase);
    }

    public List<BindingRow> Bindings()
    {
        const string sql = @"SELECT b.id, b.endpoint_id, b.menu_id, m.key AS menu_key, m.type AS menu_type, m.pid AS menu_pid, m.permission AS menu_permission,
                   b.is_auto, b.is_deleted AS binding_deleted, m.is_deleted AS menu_deleted, m.is_enabled AS menu_enabled, e.http_method, e.route_path,
                   (SELECT string_agg(DISTINCT r.code, '|') FROM role_menu_entity rm JOIN role_entity r ON r.id = rm.role_id WHERE rm.menu_id = b.menu_id AND r.usage = 0) AS platform_roles,
                   (SELECT string_agg(DISTINCT r.code, '|') FROM role_menu_entity rm JOIN role_entity r ON r.id = rm.role_id WHERE rm.menu_id = b.menu_id AND r.usage = 1) AS application_templates
            FROM global_menu_endpoint_entity b
            JOIN global_api_endpoint_entity e ON e.id = b.endpoint_id
            LEFT JOIN global_menu_entity m ON m.id = b.menu_id";
        return Query(sql).Select(r => new BindingRow(r.Long("id"), r.Long("endpoint_id"), r.Long("menu_id"), r.Raw("menu_key") as string, r.Int("menu_type"), r.Long("menu_pid"), r.Raw("menu_permission") as string, r.Bool("is_auto"), r.Bool("binding_deleted"), r.Bool("menu_deleted"),
            r.Raw("menu_enabled") == null || r.Bool("menu_enabled"), r.Str("http_method"), r.Str("route_path"), r.Str("platform_roles"), r.Str("application_templates"))).ToList();
    }

    public void ExportMenus(string directory)
    {
        const string sql = "SELECT id, pid, type, key, name, path, component, redirect, permission, title, is_hide, is_enabled, is_deleted, super_admin_only, allow_admin_when_super_admin_only, order_no FROM global_menu_entity";
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "menu_id", "pid", "type", "key", "name", "path", "component", "redirect", "permission", "title", "is_hide", "is_enabled", "is_deleted", "super_admin_only", "allow_admin_when_super_admin_only", "order_no", "platform_roles", "application_templates" },
        };
        var grants = Query("SELECT rm.menu_id, r.usage, r.code FROM role_menu_entity rm JOIN role_entity r ON r.id = rm.role_id");
        foreach (var r in Query(sql).OrderBy(r => r.Str("key"), StringComparer.Ordinal).ThenBy(r => r.Long("id")))
        {
            var menuId = r.Long("id");
            var menuGrants = grants.Where(g => g.Long("menu_id") == menuId).ToList();
            rows.Add(new object[]
            {
                menuId, r.Long("pid"), r.Int("type"), r.Str("key"), r.Str("name"), r.Str("path"), r.Str("component"), r.Str("redirect"), r.Str("permission"), r.Str("title"), r.Bool("is_hide"), r.Raw("is_enabled") == null ? null : r.Bool("is_enabled"), r.Bool("is_deleted"), r.Bool("super_admin_only"), r.Bool("allow_admin_when_super_admin_only"), r.Int("order_no"),
                string.Join("|", menuGrants.Where(g => g.Int("usage") == 0).Select(g => g.Str("code")).Distinct().OrderBy(v => v, StringComparer.Ordinal)),
                string.Join("|", menuGrants.Where(g => g.Int("usage") == 1).Select(g => g.Str("code")).Distinct().OrderBy(v => v, StringComparer.Ordinal)),
            });
        }

        WriteTsv(Path.Combine(directory, "menus.tsv"), rows);
    }

    public void ExportRoles(string directory)
    {
        const string sql = @"SELECT r.id, r.usage, r.is_application_administrator, r.name, r.code, r.is_enabled, r.is_deleted,
                   (SELECT count(*) FROM role_menu_entity rm WHERE rm.role_id = r.id) AS grant_count,
                   (SELECT string_agg(u.account, '|' ORDER BY u.account) FROM user_role_entity ur JOIN user_entity u ON u.id = ur.user_id WHERE ur.role_id = r.id) AS platform_holders,
                   (SELECT count(*) FROM application_member_entity am WHERE am.role_id = r.id) AS member_count
            FROM role_entity r";
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "role_id", "usage", "is_application_administrator", "name", "code", "is_enabled", "is_deleted", "grant_count", "platform_holders", "member_count" },
        };
        foreach (var r in Query(sql).OrderBy(r => r.Str("code"), StringComparer.Ordinal).ThenBy(r => r.Long("id")))
        {
            rows.Add(new object[] { r.Long("id"), r.Int("usage"), r.Bool("is_application_administrator"), r.Str("name"), r.Str("code"), r.Raw("is_enabled") == null ? null : r.Bool("is_enabled"), r.Bool("is_deleted"), r.Int("grant_count"), r.Str("platform_holders"), r.Int("member_count") });
        }

        WriteTsv(Path.Combine(directory, "roles.tsv"), rows);
    }

    /// <summary>账号及其平台角色、应用成员关系的合成身份视图；只导出账号名与标识，不含任何凭据字段。</summary>
    public void ExportIdentities(string directory)
    {
        const string sql = @"SELECT u.id, u.account, u.account_type, u.is_enabled, u.is_deleted,
                   (SELECT string_agg(r.code, '|' ORDER BY r.code) FROM user_role_entity ur JOIN role_entity r ON r.id = ur.role_id WHERE ur.user_id = u.id AND r.usage = 0) AS platform_roles,
                   (SELECT string_agg(a.code || ':' || r.code, '|' ORDER BY a.code, r.code) FROM application_member_entity am JOIN application_entity a ON a.id = am.application_id JOIN role_entity r ON r.id = am.role_id WHERE am.user_id = u.id) AS memberships
            FROM user_entity u";
        var rows = new List<IEnumerable<object?>>
        {
            new object[] { "user_id", "account", "account_type", "is_enabled", "is_deleted", "platform_roles", "memberships" },
        };
        foreach (var r in Query(sql).OrderBy(r => r.Str("account"), StringComparer.Ordinal))
        {
            rows.Add(new object[] { r.Long("id"), r.Str("account"), r.Int("account_type"), r.Raw("is_enabled") == null ? null : r.Bool("is_enabled"), r.Bool("is_deleted"), r.Str("platform_roles"), r.Str("memberships") });
        }

        WriteTsv(Path.Combine(directory, "identities.tsv"), rows);
    }


    /// <summary>本轮被测构建的版本标识，由调用方通过环境变量提供（提交号或“dirty”），用于逐行对齐。</summary>
    public string Header()
    {
        var version = Environment.GetEnvironmentVariable("GFX_C418_EVIDENCE_VERSION");
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException("缺少环境变量 GFX_C418_EVIDENCE_VERSION。");
        }

        return version;
    }

    /// <summary>合成业务样本在应用 A、B 的行数；无目标应用时统计全部样本行。</summary>
    public async Task<Dictionary<string, long>> CountsAsync(long? applicationId)
    {
        var tables = new[] { "game_order_entity", "game_mail_entity", "game_mail_campaign_entity", "game_order_fulfillment_entity" };
        var counts = new Dictionary<string, long>();
        await using var command = _connection.CreateCommand();
        var scope = applicationId.HasValue ? " AND application_id = " + applicationId.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        command.CommandText = string.Join(" UNION ALL ", tables.Select(t => $"SELECT '{t}' AS table_name, count(*) AS n FROM {t} WHERE id >= 9418000000000 AND id < 9419000000000{scope}"));
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            counts[reader.GetString(0)] = reader.GetInt64(1);
        }

        return counts;
    }

    public Dictionary<string, long> MenuIds(params string[] keys)
    {
        var rows = Query("SELECT id, key FROM global_menu_entity WHERE is_deleted = false AND key IN (" + string.Join(",", keys.Select(k => "'" + k + "'")) + ")");
        var map = rows.ToDictionary(r => r.Str("key"), r => r.Long("id"));
        foreach (var key in keys)
        {
            if (!map.ContainsKey(key))
            {
                throw new InvalidOperationException("菜单键不存在：" + key);
            }
        }

        return map;
    }

    public long? ApplicationIdByCode(string code) => Query("SELECT id FROM application_entity WHERE code = '" + code + "' AND is_deleted = false").Select(r => (long?)r.Long("id")).SingleOrDefault();

    public long? RoleIdByCode(string code) => Query("SELECT id FROM role_entity WHERE code = '" + code + "' AND is_deleted = false").Select(r => (long?)r.Long("id")).SingleOrDefault();

    public long? UserIdOf(string account) => Query("SELECT id FROM user_entity WHERE account = '" + account + "' AND is_deleted = false").Select(r => (long?)r.Long("id")).SingleOrDefault();

    public long SuperAdministratorId() => Query("SELECT id FROM system_user_entity WHERE account = 'superadmin' AND is_deleted = false").Single().Long("id");

    public bool HasPlatformRole(long userId, long roleId) => Query("SELECT 1 AS n FROM user_role_entity WHERE user_id = " + userId + " AND role_id = " + roleId).Count > 0;

    public bool HasMembership(long applicationId, long userId, long roleId) => Query("SELECT 1 AS n FROM application_member_entity WHERE application_id = " + applicationId + " AND user_id = " + userId + " AND role_id = " + roleId + " AND is_deleted = false").Count > 0;

    /// <summary>
    /// 写入合成业务样本行（固定主键、应用 A/B 归属）。订单新增接口是固定拒绝动作，不能经接口建立，只能直接写入测试库。
    /// </summary>
    public void InsertBusinessSamples(long applicationA, long applicationB)
    {
        var affected = 0;
        const string area = "INSERT INTO game_area_entity (id, application_id, name, http_manage_url, tcp_socket_url, web_socket_url, server_version, server_type, localization_key, server_container_id, server_params, app_version, allowed_player_profile, server_events, access_controls, created_time, created_id, created_name, update_time, updated_id, updated_name, is_deleted, is_enabled, row_version) VALUES (@id, @app, 'c418-area', '', '', '', '', '', '', '', '', '', '', '', '', 1, 0, '', 1, 0, '', false, true, 0) ON CONFLICT (id) DO NOTHING";
        affected += Execute(area, new EvidenceParameter("id", SampleIds.SampleAreaA), new EvidenceParameter("app", applicationA));
        const string sql = "INSERT INTO game_order_entity (id, application_id, area_id, role_id, content, pay_channel, channel, platform, adventure_suffix, account_id, status, created_time, created_id, created_name, update_time, updated_id, updated_name, is_deleted, is_enabled, row_version) VALUES (@id, @app, @area, 'r', 'c418', 'p', 'c', 'pf', '', 'a', 0, 1, 0, '', 1, 0, '', false, true, 0) ON CONFLICT (id) DO NOTHING";
        affected += Execute(sql, new EvidenceParameter("id", SampleIds.SampleOrderA), new EvidenceParameter("app", applicationA), new EvidenceParameter("area", SampleIds.SampleAreaA));
        const string mail = "INSERT INTO game_mail_entity (id, application_id, area_id, player_id_list_json, is_all_post, title, sub_title, body, attachments_json, status, expiration_time, mail_type, is_translate, created_time, created_id, created_name, update_time, updated_id, updated_name, is_deleted, is_enabled, row_version) VALUES (@id, @app, 0, '[]', true, 'c418', '', 'c418', '[]', 0, 0, 0, false, 1, 0, '', 1, 0, '', false, true, 0) ON CONFLICT (id) DO NOTHING";
        affected += Execute(mail, new EvidenceParameter("id", SampleIds.SampleMailA), new EvidenceParameter("app", applicationA));
        affected += Execute(mail, new EvidenceParameter("id", SampleIds.SampleMailB), new EvidenceParameter("app", applicationB));
        const string campaign = "INSERT INTO game_mail_campaign_entity (id, application_id, name, mail_type, titles_json, contents_json, sender_names_json, attachments_json, server_ids_json, channel_ids_json, min_level, max_level, expire_attachment_policy, publish_status, created_time, created_id, created_name, update_time, updated_id, updated_name, is_deleted, is_enabled, row_version) VALUES (@id, @app, 'c418', 0, '[]', '[]', '[]', '[]', '[]', '[]', 0, 0, 0, 0, 1, 0, '', 1, 0, '', false, true, 0) ON CONFLICT (id) DO NOTHING";
        affected += Execute(campaign, new EvidenceParameter("id", SampleIds.SampleCampaignA), new EvidenceParameter("app", applicationA));
        affected += Execute(campaign, new EvidenceParameter("id", SampleIds.SampleCampaignB), new EvidenceParameter("app", applicationB));
        const string fulfillment = "INSERT INTO game_order_fulfillment_entity (id, application_id, pay_channel, role_id, account_id, items_json, idempotency_key, created_time, created_id, created_name, update_time, updated_id, updated_name, is_deleted, is_enabled, row_version) VALUES (@id, @app, 'p', 'r', 'a', '[]', @id::text, 1, 0, '', 1, 0, '', false, true, 0) ON CONFLICT (id) DO NOTHING";
        affected += Execute(fulfillment, new EvidenceParameter("id", SampleIds.SampleFulfillmentA), new EvidenceParameter("app", applicationA));
        var present = Query("SELECT count(*) AS n FROM game_area_entity WHERE id = " + SampleIds.SampleAreaA + " UNION ALL SELECT count(*) FROM game_order_entity WHERE id = " + SampleIds.SampleOrderA + " UNION ALL SELECT count(*) FROM game_mail_entity WHERE id IN (" + SampleIds.SampleMailA + "," + SampleIds.SampleMailB + ") UNION ALL SELECT count(*) FROM game_mail_campaign_entity WHERE id = " + SampleIds.SampleCampaignA + " UNION ALL SELECT count(*) FROM game_order_fulfillment_entity WHERE id = " + SampleIds.SampleFulfillmentA);
        if (present.Any(r => r.Long("n") == 0))
        {
            throw new InvalidOperationException("业务样本行缺失，固定主键可能已被其他数据占用。");
        }
    }

    private int Execute(string sql, params EvidenceParameter[] parameters)
    {
        using var command = new NpgsqlCommand(sql, _connection);
        foreach (var parameter in parameters)
        {
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        }

        return command.ExecuteNonQuery();
    }

    private List<Row> Query(string sql)
    {
        using var command = new NpgsqlCommand(sql, _connection);
        using var reader = command.ExecuteReader();
        var rows = new List<Row>();
        while (reader.Read())
        {
            rows.Add(new Row(reader));
        }

        return rows;
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
}

/// <summary>证据库参数化的命名参数，避免使用元组语法。</summary>
internal sealed record EvidenceParameter(string Name, object Value);
