using GameFrameX.Foundation.Json;
using System.Data;
using System.Text.Json;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.OwnershipMigration.Grants;

/// <summary>
/// 将旧角色的可证明动作拆成平台定义和应用模板。账号始终共享，模板不含管理员捷径；
/// 迁移凭据随调用者事务提交，后续重跑仅核对而不恢复已撤销授权。
/// </summary>
public sealed class OwnershipGrantMigration : IOwnershipGrantMigration
{
    private const string Ledger = "system_ownership_grant_migration_entity";
    private static readonly string[] IdentityTables = { "user_entity", "system_user_entity", "game_user_entity" };

    /// <summary>只读模拟，兼容尚无角色用途、应用表和成员表的旧库。</summary>
    public OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context)
    {
        Validate(context);
        var saved = Load(db, context.ApplicationId);
        if (saved != null) { return Check(db, context, saved); }
        var result = new OwnershipMigrationResult();
        _ = Plan(db, context, result);
        return result;
    }

    /// <summary>在协调者持有的同一连接和事务中落库；发现未知权限时拒绝任何写入。</summary>
    public void Apply(ISqlSugarClient db, OwnershipMigrationContext context)
    {
        Validate(context);
        var saved = Load(db, context.ApplicationId);
        if (saved != null)
        {
            RequireSafe(Check(db, context, saved));
            return;
        }
        var result = new OwnershipMigrationResult();
        var plan = Plan(db, context, result);
        RequireSafe(result);
        foreach (var role in plan.Roles)
        {
            // 先保留旧角色的合法平台动作，不改变原角色或账号的标识。
            foreach (var menuId in role.RemovedMenuIds)
                { db.Ado.ExecuteCommand("DELETE FROM role_menu_entity WHERE role_id=@role AND menu_id=@menu",
                    new SugarParameter("@role", role.SourceId), new SugarParameter("@menu", menuId)); }
            foreach (var menuId in role.PlatformMenuIds)
                { if (db.Ado.GetInt("SELECT count(*) FROM role_menu_entity WHERE role_id=@role AND menu_id=@menu",
                        new SugarParameter("@role", role.SourceId), new SugarParameter("@menu", menuId)) == 0)
                    { Insert(db, new RoleMenuEntity { Id = NextId(), RoleId = role.SourceId, MenuId = menuId }); } }
            if (role.ApplicationMenuIds.Count == 0) { continue; }
            var template = new RoleEntity
            {
                Id = role.TemplateId,
                Name = "Migrated role " + role.SourceId,
                Code = "ownership-migrated-" + role.SourceId,
                Usage = RoleUsageEnum.ApplicationTemplate,
                IsApplicationAdministrator = false,
                IsEnabled = true,
                IsDeleted = false,
            };
            Insert(db, template);
            foreach (var menu in role.ApplicationMenuIds)
                { Insert(db, new RoleMenuEntity { Id = NextId(), RoleId = role.TemplateId, MenuId = menu }); }
            foreach (var user in role.UserIds)
                { Insert(db, new ApplicationMemberEntity
                {
                    Id = NextId(), ApplicationId = context.ApplicationId, UserId = user, RoleId = role.TemplateId,
                    IsEnabled = true, IsDeleted = false,
                }); }
        }
        db.Ado.ExecuteCommand($"CREATE TABLE IF NOT EXISTS {Ledger} (application_id bigint PRIMARY KEY, plan_json text NOT NULL)");
        db.Ado.ExecuteCommand($"INSERT INTO {Ledger} (application_id,plan_json) VALUES (@application,@plan)",
            new SugarParameter("@application", context.ApplicationId), new SugarParameter("@plan", JsonHelper.Serialize(plan, JsonSerializerOptions.Default)));
    }

    /// <summary>逐模板精确核对应用动作、平台角色动作不收缩、账号 ID 和其他应用原授权；已撤权成员与平台角色新增动作只报告，不重授。</summary>
    public OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context)
    {
        Validate(context);
        var saved = Load(db, context.ApplicationId);
        if (saved != null) { return Check(db, context, saved); }
        var result = Inspect(db, context);
        Difference(result, Ledger, context.ApplicationId, "GRANTS_NOT_APPLIED", "权限迁移凭据尚未提交。");
        return result;
    }

    private static GrantPlan Plan(ISqlSugarClient db, OwnershipMigrationContext context, OwnershipMigrationResult result)
    {
        var plan = new GrantPlan();
        foreach (var table in IdentityTables)
        {
            plan.IdentityIds[table] = Rows(db, table, "id").Select(row => Id(row, "id")).Order().ToList();
            result.Counts.Add(new(table, plan.IdentityIds[table].Count, plan.IdentityIds[table].Count));
        }
        var users = Rows(db, "user_entity", "id,is_enabled,is_deleted");
        var superusers = Rows(db, "system_user_entity", "id,is_enabled,is_deleted");
        var validUsers = users.Where(Active).Select(row => Id(row, "id")).ToHashSet();
        var superIds = superusers.Select(row => Id(row, "id")).ToHashSet();
        foreach (var duplicate in validUsers.Where(superIds.Contains))
            { Difference(result, "user_entity", duplicate, "AMBIGUOUS_ACCOUNT_ID", "两个后台身份表存在相同 ID，不能判定授权接收者。"); }
        var roles = Rows(db, "role_entity", "id,is_enabled,is_deleted" + Optional(db, "role_entity", "usage,is_application_administrator"));
        var roleById = roles.ToDictionary(row => Id(row, "id"));
        var menus = Rows(db, "global_menu_entity", "id,pid,type,key,is_enabled,is_deleted,super_admin_only");
        var menuById = menus.ToDictionary(row => Id(row, "id"));
        var endpoints = Rows(db, "global_api_endpoint_entity", "id,http_method,route_path,is_enabled,is_orphan,is_public,is_authenticated_only");
        var endpointById = endpoints.ToDictionary(row => Id(row, "id"));
        var bindings = Rows(db, "global_menu_endpoint_entity", "menu_id,endpoint_id");
        var byMenu = bindings.GroupBy(row => Id(row, "menu_id")).ToDictionary(group => group.Key, group => group.ToList());
        var roleMenus = Rows(db, "role_menu_entity", "role_id,menu_id");
        var userRoles = Rows(db, "user_role_entity", "user_id,role_id");
        var members = Rows(db, "application_member_entity", "application_id,user_id,role_id");
        plan.ExistingMemberships = members.Select(MemberKey).Order().ToList();
        foreach (var binding in userRoles)
        {
            var userId = Id(binding, "user_id");
            var roleId = Id(binding, "role_id");
            if (!roleById.ContainsKey(roleId) || (!validUsers.Contains(userId) && !superIds.Contains(userId)
                && !users.Any(row => Id(row, "id") == userId)))
                { Difference(result, "user_role_entity", roleId, "DANGLING_ROLE_ACCOUNT", "账号或角色引用不存在。"); }
        }
        foreach (var binding in roleMenus.Where(row => !roleById.ContainsKey(Id(row, "role_id"))))
            { Difference(result, "role_menu_entity", Id(binding, "role_id"), "DANGLING_ROLE", "菜单绑定的角色不存在。"); }
        foreach (var role in roles)
        {
            var roleId = Id(role, "id");
            if (Number(role, "usage") == (long)RoleUsageEnum.ApplicationTemplate)
            {
                if (userRoles.Any(row => Id(row, "role_id") == roleId))
                    { Difference(result, "user_role_entity", roleId, "TEMPLATE_GLOBAL_BINDING", "应用模板不能绑定为全局角色。"); }
                continue;
            }
            var own = roleMenus.Where(row => Id(row, "role_id") == roleId).Select(row => Id(row, "menu_id")).ToHashSet();
            var application = new HashSet<long>();
            var platform = new HashSet<long>();
            var selected = new HashSet<long>(own);
            // 旧页面自动继承的写动作不能转化成显式写权。只保留无歧义、非敏感的 GET 继承。
            foreach (var menu in menus.Where(row => Active(row) && Text(row, "key").StartsWith("permission:auto:", StringComparison.Ordinal)
                         && Id(row, "pid") > 0 && own.Contains(Id(row, "pid"))))
                { selected.Add(Id(menu, "id")); }
            foreach (var menuId in selected)
            {
                if (!menuById.TryGetValue(menuId, out var menu))
                {
                    Difference(result, "role_menu_entity", menuId, "MISSING_MENU", "原角色引用的菜单不存在。");
                    continue;
                }
                if (!Active(menu) || Number(menu, "type") != 3) { continue; }
                var key = Text(menu, "key");
                if (key == "systemUser:detail" || IsLegacyOrphan(key))
                {
                    Difference(result, "global_menu_entity", menuId, "LEGACY_UNSAFE_BINDING_REMOVED", "已知孤儿或跨服务误绑不会授予新权限。", false);
                    continue;
                }
                if (!byMenu.TryGetValue(menuId, out var links) || links.Count == 0)
                {
                    Difference(result, "global_menu_entity", menuId, "UNMAPPED_ACTION", "按钮没有可信端点绑定。");
                    continue;
                }
                var scopes = new HashSet<char>();
                var rejected = false;
                foreach (var link in links)
                {
                    if (!endpointById.TryGetValue(Id(link, "endpoint_id"), out var endpoint))
                    {
                        Difference(result, "global_menu_endpoint_entity", menuId, "MISSING_ENDPOINT", "按钮端点引用不存在。");
                        rejected = true;
                        continue;
                    }
                    var route = Text(endpoint, "http_method").ToUpperInvariant() + " " + Text(endpoint, "route_path").Trim('/').ToLowerInvariant();
                    if (!OwnershipGrantCatalog.Routes.TryGetValue(route, out var scope))
                    {
                        Difference(result, "global_menu_endpoint_entity", menuId, "UNKNOWN_ACTION", "端点不在已确认的逐动作契约中。");
                        rejected = true;
                        continue;
                    }
                    if (!Active(endpoint) || Flag(endpoint, "is_orphan") || Flag(endpoint, "is_public") || Flag(endpoint, "is_authenticated_only"))
                    {
                        rejected = true;
                        continue;
                    }
                    if (key.StartsWith("permission:auto:", StringComparison.Ordinal)
                        && (Id(menu, "pid") == 0 || scope == 'R' || !route.StartsWith("GET ", StringComparison.Ordinal)
                            || route.Contains("export", StringComparison.Ordinal) || route.Contains("secret", StringComparison.Ordinal)))
                    {
                        Difference(result, "global_menu_entity", menuId, "IMPLICIT_ACTION_NOT_GRANTED", "影子写入、敏感、根节点或混合动作不转为显式授权。", false);
                        rejected = true;
                    }
                    scopes.Add(scope);
                }
                if (rejected) { continue; }
                if (scopes.Count != 1)
                {
                    Difference(result, "global_menu_endpoint_entity", menuId, "MIXED_ACTION_BINDING", "同一按钮混含不同授权范围，不能安全映射。");
                    continue;
                }
                if (scopes.Contains('R'))
                {
                    Difference(result, "global_menu_entity", menuId, "UNSPLIT_ACTION_NOT_GRANTED", "混合或非 RBAC 入口不产生平台或应用授权。", false);
                    continue;
                }
                if (Flag(menu, "super_admin_only"))
                {
                    Difference(result, "global_menu_entity", menuId, "RESERVED_ACTION_NOT_GRANTED", "普通旧角色不能继承超管专属动作。", false);
                    continue;
                }
                (scopes.Contains('P') ? platform : application).Add(menuId);
            }
            AddNavigation(platform, menuById);
            AddNavigation(application, menuById);
            var mapped = new RolePlan
            {
                SourceId = roleId,
                PlatformMenuIds = platform.Order().ToList(),
                RemovedMenuIds = own.Except(platform).Order().ToList(),
                ApplicationMenuIds = Active(role) ? application.Order().ToList() : new List<long>(),
                TemplateId = NextId(),
                UserIds = Active(role) ? userRoles.Where(row => Id(row, "role_id") == roleId && validUsers.Contains(Id(row, "user_id")))
                    .Select(row => Id(row, "user_id")).Distinct().Order().ToList() : new List<long>(),
            };
            // 超管只能复用已存在的显式成员关系，不从身份或全局角色推断应用成员。
            foreach (var binding in userRoles.Where(row => Id(row, "role_id") == roleId && superIds.Contains(Id(row, "user_id"))))
                { Difference(result, "user_role_entity", Id(binding, "user_id"), "SUPERADMIN_REQUIRES_EXPLICIT_MEMBERSHIP", "超管全局角色不自动生成应用成员。", false); }
            if (members.Any(row => Id(row, "role_id") == roleId))
                { Difference(result, "application_member_entity", roleId, "PLATFORM_ROLE_MEMBER", "已有成员引用平台角色，需先提供可信模板映射。"); }
            plan.Roles.Add(mapped);
        }
        result.Counts.Add(new("application_member_entity", members.Count,
            members.Count + plan.Roles.Sum(role => role.ApplicationMenuIds.Count > 0 ? role.UserIds.Count : 0)));
        result.Counts.Add(new("role_entity", roles.Count, roles.Count + plan.Roles.Count(role => role.ApplicationMenuIds.Count > 0)));
        return plan;
    }

    private static OwnershipMigrationResult Check(ISqlSugarClient db, OwnershipMigrationContext context, GrantPlan plan)
    {
        var result = new OwnershipMigrationResult();
        foreach (var table in IdentityTables)
        {
            var ids = Rows(db, table, "id").Select(row => Id(row, "id")).Order().ToList();
            result.Counts.Add(new(table, plan.IdentityIds[table].Count, ids.Count));
            if (!ids.SequenceEqual(plan.IdentityIds[table]))
                { Difference(result, table, 0, "IDENTITY_IDS_CHANGED", "共享账号 ID 集合与迁移前不一致。"); }
        }
        var roleMenus = Rows(db, "role_menu_entity", "role_id,menu_id");
        var roles = Rows(db, "role_entity", "id,usage,is_application_administrator");
        var members = Rows(db, "application_member_entity", "application_id,user_id,role_id");
        var actualMembers = members.Select(MemberKey).ToHashSet();
        foreach (var key in plan.ExistingMemberships)
            { if (!actualMembers.Contains(key))
                { Difference(result, "application_member_entity", key, "PREEXISTING_MEMBERSHIP_CHANGED", "迁移前已有授权缺失。"); } }
        foreach (var role in plan.Roles)
        {
            CheckPlatformRole(role);
            if (role.ApplicationMenuIds.Count == 0) { continue; }
            var template = roles.SingleOrDefault(row => Id(row, "id") == role.TemplateId);
            if (template == null || Number(template, "usage") != (long)RoleUsageEnum.ApplicationTemplate || Flag(template, "is_application_administrator"))
                { Difference(result, "role_entity", role.TemplateId, "TEMPLATE_SCOPE_CHANGED", "迁移模板丢失、用途改变或升为管理员。"); }
            CheckMenus(role.TemplateId, role.ApplicationMenuIds);
            foreach (var user in role.UserIds)
            {
                var key = $"{context.ApplicationId}/{user}/{role.TemplateId}";
                if (!actualMembers.Contains(key))
                    { Difference(result, "application_member_entity", key, "MEMBERSHIP_REVOKED", "迁移后成员已撤销，重跑不会恢复。", false); }
            }
            foreach (var member in members.Where(row => Id(row, "role_id") == role.TemplateId && Id(row, "application_id") == context.ApplicationId
                         && !role.UserIds.Contains(Id(row, "user_id")) && !plan.ExistingMemberships.Contains(MemberKey(row))))
                { Difference(result, "application_member_entity", MemberKey(member), "UNEXPECTED_MIGRATED_MEMBER", "迁移模板增加了原映射以外的成员。"); }
        }
        return result;

        void CheckMenus(long roleId, List<long> expected)
        {
            var actual = roleMenus.Where(row => Id(row, "role_id") == roleId).Select(row => Id(row, "menu_id")).Order().ToList();
            if (!actual.SequenceEqual(expected))
                { Difference(result, "role_menu_entity", roleId, "ACTION_SET_CHANGED", "角色动作集合与迁移时确认的精确集合不一致。"); }
        }

        /// <summary>
        /// 平台旧角色的动作集合按“不得收缩”核对：迁移授予的平台动作必须仍在。
        /// <para>
        /// 宿主启动的内置管理员种子会按种子目录补授平台角色菜单（手工删除的授权会在重启后恢复），
        /// 因此平台角色多出的菜单属正常种子回填，不构成越权；只记录不阻断。
        /// 应用侧精确集合仍由迁移模板单独阻断核对，不受此处影响。
        /// </para>
        /// </summary>
        void CheckPlatformRole(RolePlan role)
        {
            var actual = roleMenus.Where(row => Id(row, "role_id") == role.SourceId).Select(row => Id(row, "menu_id")).ToHashSet();
            var missing = role.PlatformMenuIds.Where(menuId => !actual.Contains(menuId)).Order().ToList();
            if (missing.Count > 0)
                { Difference(result, "role_menu_entity", role.SourceId, "PLATFORM_ACTION_SET_SHRUNK", "迁移授予的平台动作在迁移后被移除。"); }
            var extra = actual.Except(role.PlatformMenuIds).Order().ToList();
            if (extra.Count > 0)
                { Difference(result, "role_menu_entity", role.SourceId, "PLATFORM_ACTION_SET_EXPANDED", "平台角色新增动作（内置管理员种子回填或人工调整），不影响应用内授权边界。", false); }
        }
    }

    private static void AddNavigation(HashSet<long> actions, Dictionary<long, DataRow> menus)
    {
        foreach (var id in actions.ToArray())
        {
            var current = menus[id];
            var seen = new HashSet<long> { id };
            while (Id(current, "pid") > 0 && menus.TryGetValue(Id(current, "pid"), out var parent) && seen.Add(Id(parent, "id")))
            {
                if (Number(parent, "type") == 3 || !Active(parent)) { break; }
                actions.Add(Id(parent, "id"));
                current = parent;
            }
        }
    }

    private static bool IsLegacyOrphan(string key) => key is "appSignatureKey:update" or "gameLoginTicketKey:update"
        or "sessionKey:update" or "gameAppAssetPackageVersion:history" or "gameAppAssetPackageVersion:restore" or "gamePaymentConfigEntity:copyNotifyUrl";
    private static void Validate(OwnershipMigrationContext context)
    {
        if (context.ApplicationId <= 0) { throw new ArgumentOutOfRangeException(nameof(context)); }
    }
    private static void RequireSafe(OwnershipMigrationResult result)
    {
        if (result.HasBlockingDifferences) { throw new InvalidOperationException("权限迁移存在阻断差异，禁止写入或切换。"); }
    }
    private static void Insert<T>(ISqlSugarClient db, T entity) where T : class, new()
    {
        // 仅复用列映射生成参数化 SQL；维护入口尚未装配运行期缓存，不执行 ORM 写后缓存钩子。
        var command = db.Insertable(entity).ToSql();
        db.Ado.ExecuteCommand(command.Key, command.Value.ToArray());
    }
    private static long NextId() => GameFrameX.Foundation.Utility.DistributedSystem.Snowflake.SnowFlakeIdHelper.Instance.NextId();
    private static bool Exists(ISqlSugarClient db, string table) => db.DbMaintenance.IsAnyTable(table, false);
    private static List<DataRow> Rows(ISqlSugarClient db, string table, string columns) => Exists(db, table)
        ? db.Ado.GetDataTable($"SELECT {columns} FROM {table}").Rows.Cast<DataRow>().ToList() : new List<DataRow>();
    private static string Optional(ISqlSugarClient db, string table, string columns)
    {
        if (!Exists(db, table)) { return string.Empty; }
        var names = db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => column.DbColumnName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Concat(columns.Split(',').Where(names.Contains).Select(name => "," + name));
    }
    private static string Text(DataRow row, string column) => row.Table.Columns.Contains(column) && row[column] != DBNull.Value ? Convert.ToString(row[column]) ?? string.Empty : string.Empty;
    private static long Id(DataRow row, string column) => Number(row, column);
    private static long Number(DataRow row, string column) => row.Table.Columns.Contains(column) && row[column] != DBNull.Value ? Convert.ToInt64(row[column]) : 0;
    /// <summary>读取提供者布尔值；SQLite 混合空值列可返回字符串 0/1，其他非法表示仍抛错阻断迁移。</summary>
    private static bool Flag(DataRow row, string column)
    {
        if (!row.Table.Columns.Contains(column) || row[column] == DBNull.Value) { return false; }
        return row[column] switch { "0" => false, "1" => true, var value => Convert.ToBoolean(value) };
    }
    private static bool Active(DataRow row) => !Flag(row, "is_deleted") && (!row.Table.Columns.Contains("is_enabled") || row["is_enabled"] == DBNull.Value || Flag(row, "is_enabled"));
    private static string MemberKey(DataRow row) => $"{Id(row, "application_id")}/{Id(row, "user_id")}/{Id(row, "role_id")}";
    private static void Difference(OwnershipMigrationResult result, string table, object key, string code, string detail, bool blocking = true)
        => result.Differences.Add(new(table, Convert.ToString(key) ?? string.Empty, code, detail, blocking));
    private static GrantPlan? Load(ISqlSugarClient db, long applicationId)
    {
        if (!Exists(db, Ledger)) { return null; }
        var json = db.Ado.GetString($"SELECT plan_json FROM {Ledger} WHERE application_id=@application", new SugarParameter("@application", applicationId));
        return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<GrantPlan>(json) ?? throw new InvalidOperationException("权限迁移凭据无效。");
    }

    /// <summary>只保存身份标识与授权集合，不记录凭据或业务载荷。</summary>
    public sealed class GrantPlan
    {
        public Dictionary<string, List<long>> IdentityIds { get; set; } = new();
        public List<RolePlan> Roles { get; set; } = new();
        public List<string> ExistingMemberships { get; set; } = new();
    }

    /// <summary>一个旧平台角色及其精确应用动作模板的冻结映射。</summary>
    public sealed class RolePlan
    {
        public long SourceId { get; set; }
        public long TemplateId { get; set; }
        public List<long> PlatformMenuIds { get; set; } = new();
        public List<long> RemovedMenuIds { get; set; } = new();
        public List<long> ApplicationMenuIds { get; set; } = new();
        public List<long> UserIds { get; set; } = new();
    }
}
