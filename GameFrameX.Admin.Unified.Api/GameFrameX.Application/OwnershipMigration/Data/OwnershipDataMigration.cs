using System.Data;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Job;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Application.OwnershipMigration.Data;

/// <summary>
/// 在维护入口显式声明的单游戏来源内核对并回填归属。共享账号不构成历史事件归属证据；
/// 未知审计只登记待核对，保留原行，不推定为平台事件。事务与互斥由调用方持有。
/// </summary>
public sealed class OwnershipDataMigration : IOwnershipDataMigration
{
    private const string GameRoleTable = "game_role_entity";
    private const string UserTable = "user_entity";
    private const string SystemUserTable = "system_user_entity";
    private const string ReviewTable = "system_ownership_review_entity";
    private const string ProfileTable = "game_app_player_profile_entity";
    private readonly OwnershipFileScopeMap fileScopeMap;

    /// <summary>默认不提供历史文件归类映射；任何未知归属的 <c>file_entity</c> 行均按默认阻断原则拒绝迁移。</summary>
    public OwnershipDataMigration() : this(OwnershipFileScopeMap.Empty) { }

    /// <summary>使用经运维显式确认的文件归类映射；未覆盖的历史文件行仍阻断迁移。</summary>
    public OwnershipDataMigration(OwnershipFileScopeMap? fileScopeMap)
    {
        this.fileScopeMap = fileScopeMap ?? OwnershipFileScopeMap.Empty;
    }
    private static readonly HashSet<string> Direct = Names(@"
        app_signature_key channel_definition client_api_policy email_config game_announcement
        game_anti_cheat_event game_app_asset_package game_app_asset_package_version game_app_device
        game_app_device_group game_app_feature_switch game_app_open_access game_app_package
        game_app_release_version game_app_remote_config game_app_remote_config_key game_app_remote_config_mode
        game_app_server_config game_app_version_definition game_area_classify game_area game_banner_announcement
        game_client_localization game_commodity game_docker_tag game_goods_catalogue game_goods game_home_online_sample
        game_login_ticket_key game_mail_campaign game_mail game_mail_template_category game_mail_template
        game_online_player_segment game_order game_order_fulfillment game_payment_config game_penalty game_rank_entry
        game_redeem_code_channel game_redeem_code game_report game_reward_template game_reward_template_group
        game_time_job game_user_archive game_user_email game_user_logout_record game_user_reward game_web_shop
        log_audit log_diff log_exception log_operation log_visit session_key
        ");
    private static readonly HashSet<string> Via = Names(@"
        game_app_asset_package_version_history game_penalty_appeal advertisement_callback_config
        game_advertisement_reward game_app_device_group_relation game_area_merge_plan game_online_config_rollout
        game_redeem_code_channel_role_usage game_redeem_code_use_record game_role_advertisement game_role game_web_shop_order
        ");
    private static readonly HashSet<string> Platform = Names(@"
        system_log_diff system_log_exception system_log_operation system_log_visit game_user global_api_endpoint
        global_channel_definition global_config global_dictionary_data global_dictionary_type global_language
        global_menu_endpoint global_menu global_platform object_storage_config online_user role role_menu
        system_config system_email_provider system_job_cluster system_open_access system_register_email_code
        system_user system_wechat_pay user user_role system_log_audit system_log_operation_archive
        system_log_visit_archive wechat_user
        ");
    // 本版本首次创建，历史数据没有可用于回填远程操作的证据。
    private const string RemoteOperationTable = "operations_parent_mutation_entity";
    private static readonly HashSet<string> Mixed = Names("file system_job_detail system_job_trigger");
    private static readonly HashSet<string> SharedOnly = Names("game_anti_cheat_event game_rank_entry game_report game_user_archive game_user_email game_user_logout_record game_user_reward");
    private static readonly HashSet<string> Audit = Names("log_audit log_diff log_exception log_operation log_visit system_log_audit system_log_diff system_log_exception system_log_operation system_log_visit system_log_operation_archive system_log_visit_archive");

    private static readonly string[] MetadataColumns = { OwnershipColumnNames.Identifier, OwnershipColumnNames.ApplicationIdentifier, OwnershipColumnNames.AreaIdentifier, OwnershipColumnNames.PackageIdentifier, OwnershipColumnNames.ParentPackageIdentifier, OwnershipColumnNames.ChannelIdentifier, OwnershipColumnNames.ClassifyIdentifier, OwnershipColumnNames.CategoryIdentifier, OwnershipColumnNames.DeviceIdentifier, OwnershipColumnNames.DeviceGroupIdentifier, OwnershipColumnNames.VersionIdentifier, OwnershipColumnNames.PenaltyIdentifier, OwnershipColumnNames.ResultPenaltyIdentifier, OwnershipColumnNames.TemplateIdentifier, OwnershipColumnNames.GroupIdentifier, OwnershipColumnNames.MailIdentifier, OwnershipColumnNames.GameShopIdentifier, OwnershipColumnNames.UserIdentifier, OwnershipColumnNames.AccountIdentifier, OwnershipColumnNames.RoleIdentifier, OwnershipColumnNames.PlayerIdentifier, OwnershipColumnNames.OrderIdentifier, OwnershipColumnNames.ServerIdentifier, OwnershipColumnNames.TargetServerIdentifier, OwnershipColumnNames.LastSyncServerIdentifier, OwnershipColumnNames.SegmentIdentifier, OwnershipColumnNames.TargetType, OwnershipColumnNames.TargetIdentifier, OwnershipColumnNames.SourceServerIdentifiers, OwnershipColumnNames.ServerIdentifiersJson, OwnershipColumnNames.ChannelIdentifiersJson, OwnershipColumnNames.PlayerIdentifierListJson, OwnershipColumnNames.Package, OwnershipColumnNames.PackageName, OwnershipColumnNames.AssetPackageName, OwnershipColumnNames.JobIdentifier, OwnershipColumnNames.JobScope, OwnershipColumnNames.FileScope, OwnershipColumnNames.EventScope, OwnershipColumnNames.SourceModule, OwnershipColumnNames.OwnerUserIdentifier, OwnershipColumnNames.CreateType, OwnershipColumnNames.JobType, OwnershipColumnNames.AssemblyName, OwnershipColumnNames.ScriptCode, OwnershipColumnNames.Properties };
    /// <summary>只读核对原始结构、数量、身份和所有可识别关联；不要求预先增列。</summary>
    public OwnershipMigrationResult Inspect(ISqlSugarClient db, OwnershipMigrationContext context) => Analyze(db, context, false, fileScopeMap).Result;

    /// <summary>仅回填已核对的记录，保留全部外部标识；可在同一事务中重复调用。</summary>
    public void Apply(ISqlSugarClient db, OwnershipMigrationContext context)
    {
        var plan = Analyze(db, context, false, fileScopeMap);
        if (plan.Result.HasBlockingDifferences)
            { throw new InvalidOperationException("Ownership data contains blocking differences; inspect the migration report."); }
        db.Ado.ExecuteCommand($"CREATE TABLE IF NOT EXISTS {Q(ReviewTable)} (table_name varchar(128) NOT NULL, record_key varchar(128) NOT NULL, reason_code varchar(64) NOT NULL, PRIMARY KEY(table_name,record_key))");
        foreach (var entry in plan.Reviews)
        {
            db.Ado.ExecuteCommand($"INSERT INTO {Q(ReviewTable)} (table_name,record_key,reason_code) SELECT @table,@key,@reason WHERE NOT EXISTS (SELECT 1 FROM {Q(ReviewTable)} WHERE table_name=@table AND record_key=@key)", new { table = entry.Table, key = entry.Key, reason = entry.Code });
            var source = plan.Tables[entry.Table];
            if (source.Columns.Contains(OwnershipColumnNames.EventScope))
                { db.Ado.ExecuteCommand($"UPDATE {Q(entry.Table)} SET event_scope='Unknown' WHERE id=@id", new { id = source.Rows.Single(row => row.Key == entry.Key).Id }); }
        }
        foreach (var table in plan.Tables.Values)
        {
            if (Direct.Contains(table.Name) && !Audit.Contains(table.Name))
            {
                if (!table.Columns.Contains(OwnershipColumnNames.ApplicationIdentifier))
                    { throw new InvalidOperationException("Ownership schema must prepare application_id before data apply."); }
                db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET application_id=@application WHERE application_id IS NULL OR application_id=0", new { application = context.ApplicationId });
            }
            if (Mixed.Contains(table.Name)) { ApplyMixed(db, plan, table, context); }
        }
        if (plan.Players.Count > 0 && !plan.Tables.ContainsKey(ProfileTable))
            { throw new InvalidOperationException("Ownership schema must prepare player profiles before data apply."); }
        foreach (var userId in plan.Players)
        {
            if (!plan.Tables[ProfileTable].Rows.Any(row => row.Number(OwnershipColumnNames.ApplicationIdentifier) == context.ApplicationId && row.Number(OwnershipColumnNames.UserIdentifier) == userId))
                { db.Insertable(new GameAppPlayerProfileEntity { Id = userId, ApplicationId = context.ApplicationId, UserId = userId, Status = 0 }).ExecuteCommand(); }
        }
    }

    /// <summary>只读复核已回填归属、可信档案集合及未知审计隔离登记。</summary>
    public OwnershipMigrationResult Verify(ISqlSugarClient db, OwnershipMigrationContext context) => Analyze(db, context, true, fileScopeMap).Result;

    private static Plan Analyze(ISqlSugarClient db, OwnershipMigrationContext context, bool verify, OwnershipFileScopeMap fileScopeMap)
    {
        var plan = new Plan();
        if (context.ApplicationId <= 0)
        {
            Add(plan, "application_entity", "target", "InvalidApplication", "Explicit positive application identity required.");
            return plan;
        }
        foreach (var info in db.DbMaintenance.GetTableInfoList(false))
        {
            var name = info.Name.ToLowerInvariant();
            if (!Direct.Contains(name) && !Via.Contains(name) && !Platform.Contains(name) && !Mixed.Contains(name) && name != ProfileTable && name != RemoteOperationTable)
            {
                if (!name.StartsWith("application_", StringComparison.Ordinal) && name != "system_ownership_migration_entity" && name != "system_ownership_grant_migration_entity" && name != ReviewTable)
                    { Add(plan, name, "schema", "UnclassifiedTable", "Table is absent from the frozen ownership inventory."); }
                continue;
            }
            var columns = db.DbMaintenance.GetColumnInfosByTableName(name, false).Select(column => column.DbColumnName.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
            var extra = name is "game_app_asset_package_entity" or "game_app_version_definition_entity" ? "name" : name is "game_redeem_code_entity" or "game_redeem_code_use_record_entity" ? "code" : "";
            var selected = MetadataColumns.Where(columns.Contains).Concat(columns.Contains(extra) ? new[] { extra } : Array.Empty<string>()).ToArray();
            var count = Convert.ToInt64(db.Ado.GetScalar($"SELECT COUNT(*) FROM {Q(name)}"), CultureInfo.InvariantCulture);
            plan.Result.Counts.Add(new(name, count, count));
            var rows = selected.Length == 0 ? new List<Row>() : db.Ado.GetDataTable($"SELECT {string.Join(',', selected.Select(Q))} FROM {Q(name)}").Rows.Cast<DataRow>().Select(row => new Row(row)).ToList();
            var table = new Table(name, columns, rows);
            plan.Tables.Add(name, table);
            if (columns.Contains(OwnershipColumnNames.Identifier))
            {
                foreach (var group in rows.GroupBy(row => row.Key).Where(group => group.Count() > 1))
                    { Add(plan, name, group.Key, "DuplicateIdentity", "Primary identity occurs more than once."); }
            }
        }
        if (fileScopeMap.Entries.Count > 0)
        {
            var existingFileIds = plan.Tables.GetValueOrDefault("file_entity")?.Rows.Select(row => row.Id).ToHashSet() ?? new HashSet<long>();
            foreach (var entry in fileScopeMap.Entries.Values.OrderBy(item => item.FileId))
            {
                if (!existingFileIds.Contains(entry.FileId))
                    { Add(plan, "file_entity", entry.FileId.ToString(CultureInfo.InvariantCulture), "UnknownMappedFile", "Explicit file scope mapping references a non-existent file_entity record."); }
            }
        }
        var completed = verify && OwnershipMigrationDatabaseGate.CompletedApplication(db) == context.ApplicationId;
        // 按批读取核对登记，避免每条运行期日志触发目录和应用查询。
        var hasRegistry = verify && db.DbMaintenance.IsAnyTable(ReviewTable, false);
        var isolatedAudits = hasRegistry
            ? db.Ado.GetDataTable($"SELECT table_name, record_key FROM {Q(ReviewTable)} WHERE reason_code='UnknownAuditSource'")
                .Rows.Cast<DataRow>().GroupBy(r => (string)r["table_name"])
                .ToDictionary(group => group.Key, group => group.Select(r => (string)r["record_key"]).ToHashSet(StringComparer.Ordinal))
            : null;
        var applicationIds = completed && db.DbMaintenance.IsAnyTable("application_entity", false)
            ? db.Ado.SqlQuery<long>("SELECT id FROM application_entity").ToHashSet()
            : new HashSet<long>();
        foreach (var table in plan.Tables.Values)
        {
            foreach (var row in table.Rows)
            {
                if (table.Name == RemoteOperationTable)
                {
                    if (row.Number(OwnershipColumnNames.ApplicationIdentifier) <= 0)
                        { Add(plan, table.Name, row.Key, "MissingApplication", "Remote operations must retain their original application."); }
                    continue;
                }
                if (Audit.Contains(table.Name))
                {
                    var difference = new OwnershipMigrationDifference(table.Name, row.Key, "UnknownAuditSource", "No trusted event-object evidence; original row retained outside application and global audit.", false);
                    var isolated = isolatedAudits?.GetValueOrDefault(table.Name)?.Contains(row.Key) == true;
                    var scope = row.Text(OwnershipColumnNames.EventScope);
                    if (row.Number(OwnershipColumnNames.ApplicationIdentifier) != 0 || (scope.Length > 0 && scope != "Unknown"))
                    {
                        // 初次迁移时全部视为存量。完成后，登记过的历史行仍禁止重新归类。
                        if (completed && hasRegistry && !isolated && IsRuntimeAudit(table, row, applicationIds))
                            { continue; }
                        Add(plan, table.Name, row.Key, "UnprovenAuditAttribution", "Audit attribution conflicts with the migration boundary or runtime event scope.");
                        continue;
                    }
                    plan.Reviews.Add(difference);
                    plan.Result.Differences.Add(difference);
                    if (verify && !isolated) { Add(plan, table.Name, row.Key, "AuditNotIsolated", "Pending audit review registry entry is missing."); }
                    continue;
                }
                if (Direct.Contains(table.Name) || Mixed.Contains(table.Name) || table.Name == ProfileTable)
                {
                    var application = row.Number(OwnershipColumnNames.ApplicationIdentifier);
                    if (application > 0 && application != context.ApplicationId)
                        { Add(plan, table.Name, row.Key, "ConflictingApplication", "Existing application identity differs from the explicitly declared source; it will not be overwritten."); }
                    if (verify && Direct.Contains(table.Name) && application != context.ApplicationId)
                        { Add(plan, table.Name, row.Key, "MissingApplication", "Target application attribution was not applied."); }
                }
                if ((SharedOnly.Contains(table.Name) || table.Name == "game_penalty_entity") && row.Number(OwnershipColumnNames.ApplicationIdentifier) <= 0 && !TrustedEvent(plan, table, row))
                    { Add(plan, table.Name, row.Key, "SharedIdentityOnly", "Shared account, email or target identity does not prove the application of this historical event."); }
                CheckReferences(plan, table, row, context, verify, fileScopeMap);
                if (verify && table.Name == "system_job_detail_entity")
                {
                    var scope = JobScope(plan, row);
                    if (scope is not null && (row.Text(OwnershipColumnNames.JobScope) != scope || (scope == "Application" ? row.Number(OwnershipColumnNames.ApplicationIdentifier) != context.ApplicationId : row.Text(OwnershipColumnNames.ApplicationIdentifier).Length != 0)))
                        { Add(plan, table.Name, row.Key, "JobScopeNotApplied", "Persisted scope and application do not match the trusted static job declaration."); }
                }
            }
        }
        CollectPlayers(plan);
        if (verify)
        {
            var profiles = plan.Tables.GetValueOrDefault(ProfileTable);
            var actual = profiles?.Rows.Where(row => row.Number(OwnershipColumnNames.ApplicationIdentifier) == context.ApplicationId).Select(row => row.Number(OwnershipColumnNames.UserIdentifier)).ToHashSet() ?? new HashSet<long>();
            foreach (var user in plan.Players.Except(actual)) { Add(plan, ProfileTable, user.ToString(CultureInfo.InvariantCulture), "MissingTrustedProfile", "Trusted role/order account has no application profile."); }
            foreach (var user in actual.Except(plan.Players)) { Add(plan, ProfileTable, user.ToString(CultureInfo.InvariantCulture), "UnprovenPlayerProfile", "Profile has no trusted role/order evidence in the declared source."); }
        }
        return plan;
    }

    private static void CheckReferences(Plan plan, Table table, Row row, OwnershipMigrationContext context, bool verify, OwnershipFileScopeMap fileScopeMap)
    {
        var name = table.Name;
        if (Platform.Contains(name) || name == ProfileTable) { return; }
        Link(plan, table, row, OwnershipColumnNames.AreaIdentifier, "game_area_entity");
        Link(plan, table, row, OwnershipColumnNames.PackageIdentifier, "game_app_package_entity");
        if (name == "game_app_package_entity")
        {
            Link(plan, table, row, OwnershipColumnNames.ParentPackageIdentifier, "game_app_package_entity");
            if (row.Number(OwnershipColumnNames.ParentPackageIdentifier) > 0 && row.Number(OwnershipColumnNames.ParentPackageIdentifier) == row.Number(OwnershipColumnNames.Identifier)) { Add(plan, name, row.Key, "PackageCycle", "Package cannot parent itself."); }
            var visited = new HashSet<long>();
            var current = row;
            while (current.Number(OwnershipColumnNames.ParentPackageIdentifier) > 0)
            {
                if (!visited.Add(current.Number(OwnershipColumnNames.Identifier)))
                {
                    Add(plan, name, row.Key, "PackageCycle", "Package parent chain contains a cycle.");
                    break;
                }
                var parent = table.Rows.FirstOrDefault(candidate => candidate.Number(OwnershipColumnNames.Identifier) == current.Number(OwnershipColumnNames.ParentPackageIdentifier));
                if (parent is null) { break; }
                current = parent;
            }
        }
        var channel = name is "game_redeem_code_entity" or "game_redeem_code_channel_role_usage_entity" ? "game_redeem_code_channel_entity" : "channel_definition_entity";
        Link(plan, table, row, OwnershipColumnNames.ChannelIdentifier, channel, allowGlobal: channel == "channel_definition_entity");
        if (name == "game_area_entity") { Link(plan, table, row, OwnershipColumnNames.ClassifyIdentifier, "game_area_classify_entity"); }
        if (name == "game_goods_entity") { Link(plan, table, row, OwnershipColumnNames.ClassifyIdentifier, "game_goods_catalogue_entity"); }
        if (name == "game_commodity_entity") { Link(plan, table, row, OwnershipColumnNames.CategoryIdentifier, "game_goods_catalogue_entity"); }
        if (name == "game_mail_template_entity") { Link(plan, table, row, OwnershipColumnNames.CategoryIdentifier, "game_mail_template_category_entity"); }
        if (name == "game_mail_campaign_entity") { Link(plan, table, row, OwnershipColumnNames.TemplateIdentifier, "game_mail_template_entity"); }
        if (name == "game_reward_template_entity") { Link(plan, table, row, OwnershipColumnNames.GroupIdentifier, "game_reward_template_group_entity"); }
        Link(plan, table, row, OwnershipColumnNames.DeviceGroupIdentifier, "game_app_device_group_entity");
        if (name == "game_app_device_group_relation_entity") { Link(plan, table, row, OwnershipColumnNames.DeviceIdentifier, "game_app_device_entity"); }
        if (name == "game_app_asset_package_version_history_entity") { Link(plan, table, row, OwnershipColumnNames.VersionIdentifier, "game_app_asset_package_version_entity", required: true); }
        Link(plan, table, row, OwnershipColumnNames.PenaltyIdentifier, "game_penalty_entity");
        Link(plan, table, row, OwnershipColumnNames.ResultPenaltyIdentifier, "game_penalty_entity");
        Link(plan, table, row, OwnershipColumnNames.MailIdentifier, "game_mail_entity");
        Link(plan, table, row, OwnershipColumnNames.GameShopIdentifier, "game_web_shop_entity");
        if (name == "game_order_fulfillment_entity") { Link(plan, table, row, OwnershipColumnNames.OrderIdentifier, "game_order_entity"); }
        if (name == GameRoleTable)
        {
            Link(plan, table, row, OwnershipColumnNames.AreaIdentifier, "game_area_entity", required: true);
            Link(plan, table, row, OwnershipColumnNames.UserIdentifier, "game_user_entity", required: true);
        }
        if (name is "game_order_entity" or "game_order_fulfillment_entity") { CheckOrder(plan, table, row); }
        else { if (table.Columns.Contains(OwnershipColumnNames.RoleIdentifier)) { Link(plan, table, row, OwnershipColumnNames.RoleIdentifier, GameRoleTable); } }
        if (name is "game_online_config_rollout_entity" or "game_area_merge_plan_entity" or "game_online_player_segment_entity")
        {
            var field = name == "game_area_merge_plan_entity" ? OwnershipColumnNames.TargetServerIdentifier : name == "game_online_player_segment_entity" ? OwnershipColumnNames.LastSyncServerIdentifier : OwnershipColumnNames.ServerIdentifier;
            Link(plan, table, row, field, "game_area_entity", OwnershipColumnNames.ServerIdentifier, required: name != "game_online_player_segment_entity");
        }
        CheckArray(plan, table, row, OwnershipColumnNames.ServerIdentifiersJson, "game_area_entity", OwnershipColumnNames.ServerIdentifier);
        if (table.Columns.Contains(OwnershipColumnNames.SourceServerIdentifiers))
        {
            var sources = row.Text(OwnershipColumnNames.SourceServerIdentifiers).Split(',');
            foreach (var source in sources)
            {
                if (!long.TryParse(source, NumberStyles.Integer, CultureInfo.InvariantCulture, out var server) || server <= 0 || server == row.Number(OwnershipColumnNames.TargetServerIdentifier))
                    { Add(plan, name, row.Key, "InvalidMergeSource", "SourceServerIds must contain positive distinct source servers different from the target."); }
                else { LinkValue(plan, table, row, OwnershipColumnNames.SourceServerIdentifiers, source, "game_area_entity", OwnershipColumnNames.ServerIdentifier); }
            }
            if (sources.Distinct(StringComparer.Ordinal).Count() != sources.Length)
                { Add(plan, name, row.Key, "DuplicateMergeSource", "Merge contains a repeated source server."); }
        }
        CheckArray(plan, table, row, OwnershipColumnNames.ChannelIdentifiersJson, "channel_definition_entity", OwnershipColumnNames.Identifier);
        CheckArray(plan, table, row, OwnershipColumnNames.PlayerIdentifierListJson, GameRoleTable, OwnershipColumnNames.Identifier);
        var package = row.Text(OwnershipColumnNames.Package);
        if (package.Length > 0 && package != "default") { LinkValue(plan, table, row, OwnershipColumnNames.Package, package, "game_app_package_entity", OwnershipColumnNames.PackageName); }
        if (name is "game_web_shop_order_entity" or "game_redeem_code_use_record_entity" or "game_role_advertisement_entity" or "game_advertisement_reward_entity")
            { Link(plan, table, row, OwnershipColumnNames.AreaIdentifier, "game_area_entity", required: name is "game_web_shop_order_entity" or "game_redeem_code_use_record_entity"); }
        if (name is "game_role_advertisement_entity" or "game_advertisement_reward_entity" or "advertisement_callback_config_entity")
            { Link(plan, table, row, OwnershipColumnNames.PackageIdentifier, "game_app_package_entity", required: true); }
        Link(plan, table, row, OwnershipColumnNames.SegmentIdentifier, "game_online_player_segment_entity");
        if (row.Text(OwnershipColumnNames.AssetPackageName).Length > 0)
            { LinkValue(plan, table, row, OwnershipColumnNames.AssetPackageName, row.Text(OwnershipColumnNames.AssetPackageName), "game_app_asset_package_entity", "name"); }
        if (row.Number(OwnershipColumnNames.TargetType) == 2)
            { Link(plan, table, row, OwnershipColumnNames.TargetIdentifier, GameRoleTable, required: true); }
        if (name == "game_redeem_code_use_record_entity")
        {
            LinkValue(plan, table, row, "code", row.Text("code"), "game_redeem_code_entity", "code");
            Link(plan, table, row, OwnershipColumnNames.PlayerIdentifier, GameRoleTable, required: true);
        }
        if (Mixed.Contains(name)) { CheckMixed(plan, table, row, context, verify, fileScopeMap); }
    }

    private static bool TrustedEvent(Plan plan, Table table, Row row)
    {
        if (row.Number(OwnershipColumnNames.AreaIdentifier) > 0) { return true; }
        if (row.Number(OwnershipColumnNames.TargetType) == 2)
            { return plan.Tables.GetValueOrDefault(GameRoleTable)?.Rows.Count(role => role.Text(OwnershipColumnNames.Identifier) == row.Text(OwnershipColumnNames.TargetIdentifier)) == 1; }
        if (table.Name == "game_report_entity" && row.Number(OwnershipColumnNames.ResultPenaltyIdentifier) > 0)
        {
            var penalty = plan.Tables.GetValueOrDefault("game_penalty_entity")?.Rows.FirstOrDefault(candidate => candidate.Number(OwnershipColumnNames.Identifier) == row.Number(OwnershipColumnNames.ResultPenaltyIdentifier));
            return penalty is not null && (penalty.Number(OwnershipColumnNames.ApplicationIdentifier) > 0 || penalty.Number(OwnershipColumnNames.AreaIdentifier) > 0 || penalty.Number(OwnershipColumnNames.TargetType) == 2);
        }
        return false;
    }

    private static void CheckOrder(Plan plan, Table table, Row row)
    {
        var area = row.Number(OwnershipColumnNames.AreaIdentifier);
        var roleId = row.Text(OwnershipColumnNames.PlayerIdentifier);
        var roles = plan.Tables.GetValueOrDefault(GameRoleTable)?.Rows.Where(role => role.Text(OwnershipColumnNames.Identifier) == roleId && role.Number(OwnershipColumnNames.AreaIdentifier) == area).ToArray() ?? Array.Empty<Row>();
        if (area <= 0 || roles.Length != 1)
        {
            // 旧支付入口曾把共享 UserId 写入 RoleId，不能把它当成角色证据。
            Add(plan, table.Name, row.Key, "UnprovenOrderSource", "Order requires one trusted role in its declared area; account-only payment rows need independent source evidence.");
            return;
        }
        var account = row.Text(OwnershipColumnNames.AccountIdentifier);
        if (account.Length > 0 && account != roles[0].Text(OwnershipColumnNames.UserIdentifier)) { Add(plan, table.Name, row.Key, "OrderAccountMismatch", "Order account disagrees with the referenced role identity."); }
        if (table.Name == "game_order_fulfillment_entity" && row.Number(OwnershipColumnNames.OrderIdentifier) > 0)
        {
            var order = plan.Tables.GetValueOrDefault("game_order_entity")?.Rows.FirstOrDefault(candidate => candidate.Number(OwnershipColumnNames.Identifier) == row.Number(OwnershipColumnNames.OrderIdentifier));
            if (order is not null && (order.Number(OwnershipColumnNames.AreaIdentifier) != area || order.Text(OwnershipColumnNames.PlayerIdentifier) != roleId || order.Text(OwnershipColumnNames.AccountIdentifier) != account))
                { Add(plan, table.Name, row.Key, "FulfillmentIdentityMismatch", "Fulfillment area, role or account differs from its source order."); }
        }
    }

    private static void CollectPlayers(Plan plan)
    {
        if (!plan.Tables.TryGetValue(GameRoleTable, out var roles)) { return; }
        foreach (var role in roles.Rows)
        {
            var user = role.Number(OwnershipColumnNames.UserIdentifier);
            var validArea = plan.Tables.GetValueOrDefault("game_area_entity")?.Rows.Any(area => area.Number(OwnershipColumnNames.Identifier) == role.Number(OwnershipColumnNames.AreaIdentifier)) == true;
            var validUser = plan.Tables.GetValueOrDefault("game_user_entity")?.Rows.Any(account => account.Number(OwnershipColumnNames.Identifier) == user) == true;
            if (user > 0 && validArea && validUser) { plan.Players.Add(user); }
        }
    }

    private static void Link(Plan plan, Table table, Row row, string column, string parent, string parentColumn = OwnershipColumnNames.Identifier, bool required = false, bool allowGlobal = false)
    {
        if (!table.Columns.Contains(column)) { return; }
        var value = row.Text(column);
        if (value.Length == 0 || value == "0")
        {
            if (required) { Add(plan, table.Name, row.Key, "MissingParent", $"Required {column} -> {parent}.{parentColumn} is absent."); }
            return;
        }
        LinkValue(plan, table, row, column, value, parent, parentColumn, allowGlobal);
    }

    private static void LinkValue(Plan plan, Table table, Row row, string column, string value, string parent, string parentColumn, bool allowGlobal = false)
    {
        var match = FindMatch(plan.Tables.GetValueOrDefault(parent), parentColumn, value, out var count);
        if (count == 0 && allowGlobal)
            { match = FindMatch(plan.Tables.GetValueOrDefault("global_channel_definition_entity"), parentColumn, value, out count); }
        if (count != 1 || match is null)
        {
            Add(plan, table.Name, row.Key, count == 0 ? "DanglingReference" : "AmbiguousReference", $"{column} -> {parent}.{parentColumn} does not resolve exactly once.");
            return;
        }
        var parentApplication = match.Number(OwnershipColumnNames.ApplicationIdentifier);
        var childApplication = row.Number(OwnershipColumnNames.ApplicationIdentifier);
        if (parentApplication > 0 && childApplication > 0 && parentApplication != childApplication)
            { Add(plan, table.Name, row.Key, "CrossApplicationReference", $"{column} -> {parent}.{parentColumn} crosses application identities."); }
        if ((column is OwnershipColumnNames.RoleIdentifier or OwnershipColumnNames.PlayerIdentifier or OwnershipColumnNames.PlayerIdentifierListJson) && row.Number(OwnershipColumnNames.AreaIdentifier) > 0 && match.Number(OwnershipColumnNames.AreaIdentifier) != row.Number(OwnershipColumnNames.AreaIdentifier))
            { Add(plan, table.Name, row.Key, "RoleAreaMismatch", "Referenced role belongs to another area."); }
    }

    private static Row? FindMatch(Table? table, string column, string value, out int count)
    {
        count = 0;
        Row? match = null;
        if (table is null) { return null; }
        foreach (var candidate in table.Rows)
        {
            if (candidate.Text(column) != value) { continue; }
            match = candidate;
            count++;
        }
        return match;
    }

    private static void CheckArray(Plan plan, Table table, Row row, string column, string parent, string parentColumn)
    {
        var text = row.Text(column);
        if (text.Length == 0) { return; }
        try
        {
            using (var document = JsonDocument.Parse(text))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Array) { throw new JsonException(); }
                foreach (var element in document.RootElement.EnumerateArray())
                {
                    var value = element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText();
                    if (!long.TryParse(value, out var identity) || identity <= 0) { throw new JsonException(); }
                    LinkValue(plan, table, row, column, value, parent, parentColumn);
                }
            }
        }
        catch (JsonException) { Add(plan, table.Name, row.Key, "InvalidReferenceArray", $"{column} must contain a numeric identity array; contents omitted."); }
    }

    private static void CheckMixed(Plan plan, Table table, Row row, OwnershipMigrationContext context, bool verify, OwnershipFileScopeMap fileScopeMap)
    {
        if (table.Name == "file_entity")
        {
            CheckFile(plan, table, row, context, verify, fileScopeMap);
            return;
        }
        var job = row.Text(OwnershipColumnNames.JobIdentifier);
        if (table.Name == "system_job_trigger_entity")
        {
            LinkValue(plan, table, row, OwnershipColumnNames.JobIdentifier, job, "system_job_detail_entity", OwnershipColumnNames.JobIdentifier);
            return;
        }
        var scope = JobScope(plan, row);
        if (scope is null)
            { Add(plan, table.Name, row.Key, "UnknownJobScope", "Job creation type, static type or execution configuration does not establish authoritative ownership."); }
        else { if ((row.Text(OwnershipColumnNames.JobScope).Length > 0 && row.Text(OwnershipColumnNames.JobScope) != "Unknown" && row.Text(OwnershipColumnNames.JobScope) != scope) || (scope == "Platform" && row.Number(OwnershipColumnNames.ApplicationIdentifier) > 0))
            { Add(plan, table.Name, row.Key, "ConflictingJobScope", "Existing job attribution conflicts with its trusted static declaration and will not be overwritten."); } }
        if (table.Rows.Count(candidate => candidate.Text(OwnershipColumnNames.JobIdentifier) == job) != 1)
            { Add(plan, table.Name, row.Key, "DuplicateJobIdentity", "JobId must resolve exactly once before triggers inherit ownership."); }
    }

    /// <summary>
    /// 核对历史与现存 <c>file_entity</c> 归属：未标明范围且无显式映射的行一律阻断；
    /// 显式映射经完整性与所有者复核后写入非阻断审计记录，已有归属若与映射冲突则拒绝覆盖。
    /// </summary>
    private static void CheckFile(Plan plan, Table table, Row row, OwnershipMigrationContext context, bool verify, OwnershipFileScopeMap fileScopeMap)
    {
        var currentScope = row.Text(OwnershipColumnNames.FileScope);
        var currentSource = row.Text(OwnershipColumnNames.SourceModule);
        var currentApplicationText = row.Text(OwnershipColumnNames.ApplicationIdentifier);
        var currentApplication = row.Number(OwnershipColumnNames.ApplicationIdentifier);
        var currentOwnerText = row.Text(OwnershipColumnNames.OwnerUserIdentifier);
        var currentOwner = row.Number(OwnershipColumnNames.OwnerUserIdentifier);
        var hasCurrentScope = currentScope.Length > 0 && currentScope != "Unknown";
        var hasMapping = fileScopeMap.TryGet(row.Id, out var mapped);

        if (!hasCurrentScope)
        {
            if (!hasMapping)
            {
                Add(plan, table.Name, row.Key, "UnknownFileScope", "Storage connection or uploader does not establish file ownership.");
                return;
            }
            if (verify)
            {
                Add(plan, table.Name, row.Key, "FileScopeNotApplied", "Explicit file scope assignment was not persisted to file_entity.");
                return;
            }
            if (mapped!.ApplicationId.HasValue && mapped.ApplicationId.Value != context.ApplicationId)
            {
                Add(plan, table.Name, row.Key, "ConflictingApplication", "Explicit file scope mapping application differs from MigrationApplicationId.");
                return;
            }
            if (mapped.FileScope != "Application" && currentApplication > 0)
            {
                Add(plan, table.Name, row.Key, "ConflictingFileScope", "Existing file application_id conflicts with explicit non-application file scope assignment.");
                return;
            }
            if (mapped.FileScope == "Self" && !HasAdminIdentity(plan, mapped.OwnerUserId!.Value))
            {
                Add(plan, table.Name, row.Key, "DanglingFileOwner", "Explicit Self file owner_user_id does not exist in user_entity or system_user_entity.");
                return;
            }
            plan.FileAssignments[row.Id] = mapped;
            plan.Result.Differences.Add(new(table.Name, row.Key, "FileScopeClassified", FormatFileScopeAudit(mapped, context.ApplicationId), false));
            return;
        }

        var valid = true;
        switch (currentScope)
        {
            case "Application":
                if (currentApplication <= 0)
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Application file must have a positive application_id.");
                    valid = false;
                }
                if (!OwnershipFileScopeMap.IsValidSourceModule(currentSource))
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Application file must have a valid ASCII alphanumeric source_module.");
                    valid = false;
                }
                if (currentOwnerText.Length != 0)
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Application file must not carry owner_user_id.");
                    valid = false;
                }
                break;
            case "Platform":
                if (currentApplicationText.Length != 0)
                {
                    Add(plan, table.Name, row.Key, "ConflictingFileScope", "Platform file must have NULL application_id.");
                    valid = false;
                }
                if (currentSource != "file")
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Platform file must have source_module='file'.");
                    valid = false;
                }
                if (currentOwnerText.Length != 0)
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Platform file must not carry owner_user_id.");
                    valid = false;
                }
                break;
            case "Self":
                if (currentApplicationText.Length != 0)
                {
                    Add(plan, table.Name, row.Key, "ConflictingFileScope", "Self file must have NULL application_id.");
                    valid = false;
                }
                if (currentSource is not ("avatar" or "signature"))
                {
                    Add(plan, table.Name, row.Key, "InvalidFileScope", "Self file must have source_module 'avatar' or 'signature'.");
                    valid = false;
                }
                if (currentOwner <= 0 || !HasAdminIdentity(plan, currentOwner))
                {
                    Add(plan, table.Name, row.Key, "DanglingFileOwner", "Self file owner_user_id is missing or does not exist in user_entity or system_user_entity.");
                    valid = false;
                }
                break;
            default:
                Add(plan, table.Name, row.Key, "InvalidFileScope", "Unsupported file_scope value.");
                valid = false;
                break;
        }

        if (!valid || !hasMapping) { return; }
        if (mapped!.ApplicationId.HasValue && mapped.ApplicationId.Value != context.ApplicationId)
        {
            Add(plan, table.Name, row.Key, "ConflictingApplication", "Explicit file scope mapping application differs from MigrationApplicationId.");
            return;
        }
        var matches = currentScope == mapped.FileScope
            && currentSource == mapped.SourceModule
            && (mapped.FileScope == "Application"
                ? currentApplication == context.ApplicationId && currentOwnerText.Length == 0
                : mapped.FileScope == "Platform"
                    ? currentApplicationText.Length == 0 && currentOwnerText.Length == 0
                    : currentApplicationText.Length == 0 && currentOwner == mapped.OwnerUserId!.Value);
        if (!matches)
        {
            Add(plan, table.Name, row.Key, "ConflictingFileScope", "Existing file attribution conflicts with explicit file scope assignment and will not be overwritten.");
            return;
        }
        plan.Result.Differences.Add(new(table.Name, row.Key, "FileScopeClassified", FormatFileScopeAudit(mapped, context.ApplicationId), false));
    }

    private static bool HasAdminIdentity(Plan plan, long userId)
    {
        if (userId <= 0) { return false; }
        var hasUsers = plan.Tables.TryGetValue(UserTable, out var users);
        var hasSuperUsers = plan.Tables.TryGetValue(SystemUserTable, out var superUsers);
        if (!hasUsers && !hasSuperUsers) { return true; }
        return (users?.Rows.Any(candidate => candidate.Id == userId) == true)
            || (superUsers?.Rows.Any(candidate => candidate.Id == userId) == true);
    }

    private static string FormatFileScopeAudit(OwnershipFileScopeMap.Entry entry, long targetApplicationId) => entry.FileScope switch
    {
        "Application" => $"Explicit file scope assignment: Application (application_id={targetApplicationId}, source_module={entry.SourceModule}).",
        "Platform" => $"Explicit file scope assignment: Platform (source_module={entry.SourceModule}).",
        "Self" => $"Explicit file scope assignment: Self (source_module={entry.SourceModule}, owner_user_id={entry.OwnerUserId!.Value}).",
        _ => "Explicit file scope assignment.",
    };

    private static readonly Dictionary<string, Type> PlatformJobs = new(StringComparer.Ordinal)
    {
        ["job_auditRetention"] = typeof(GameFrameX.Application.Audit.Retention.AuditRetentionJob),
        ["job_log"] = typeof(LogJob),
        ["job_onlineUser"] = typeof(OnlineUserJob),
        ["job_homeOnlineSample"] = typeof(GameHomeOnlineSampleJob),
        ["job_gameTimeJobDispatch"] = typeof(GameTimeJobDispatchJob),
        ["job_http"] = typeof(HttpJob)
    };
    private static readonly Dictionary<string, Type> ApplicationJobs = new(StringComparer.Ordinal)
    {
        [nameof(GameMailDeliveryJob)] = typeof(GameMailDeliveryJob)
    };

    /// <summary>全应用扫描器归平台，邮件执行器归应用；历史空占位须无载荷及触发器，不能据同名配置提权。</summary>
    private static string? JobScope(Plan plan, Row row)
    {
        var job = row.Text(OwnershipColumnNames.JobIdentifier);
        var application = ApplicationJobs.TryGetValue(job, out var type);
        if (!application && !PlatformJobs.TryGetValue(job, out type)) { return null; }
        if (row.Text(OwnershipColumnNames.CreateType) != "0" || row.Text(OwnershipColumnNames.JobType) != type!.FullName || row.Text(OwnershipColumnNames.AssemblyName) != type.Assembly.GetName().Name || row.Text(OwnershipColumnNames.ScriptCode).Length != 0)
            { return null; }
        if (!application && type != typeof(HttpJob) && PlatformJobTypes.Resolve(row.Text(OwnershipColumnNames.JobType), row.Text(OwnershipColumnNames.AssemblyName)) != type)
            { return null; }
        if (type == typeof(HttpJob) || type == typeof(GameMailDeliveryJob))
        {
            if (plan.Tables.GetValueOrDefault("system_job_trigger_entity")?.Rows.Any(trigger => trigger.Text(OwnershipColumnNames.JobIdentifier) == job) == true) { return null; }
            try
            {
                using (var properties = JsonDocument.Parse(row.Text(OwnershipColumnNames.Properties)))
                {
                    if (properties.RootElement.ValueKind != JsonValueKind.Object || properties.RootElement.EnumerateObject().Any()) { return null; }
                }
            }
            catch (JsonException) { return null; }
        }
        return application ? "Application" : "Platform";
    }

    private static void ApplyMixed(ISqlSugarClient db, Plan plan, Table table, OwnershipMigrationContext context)
    {
        if (table.Name == "file_entity")
        {
            if (plan.FileAssignments.Count == 0) { return; }
            foreach (var column in new[] { OwnershipColumnNames.FileScope, OwnershipColumnNames.ApplicationIdentifier, OwnershipColumnNames.SourceModule, OwnershipColumnNames.OwnerUserIdentifier })
            {
                if (!table.Columns.Contains(column))
                    { throw new InvalidOperationException("Ownership schema must prepare file ownership columns before data apply."); }
            }
            foreach (var row in table.Rows)
            {
                if (!plan.FileAssignments.TryGetValue(row.Id, out var assignment)) { continue; }
                // 明确写 SQL NULL，避免数据库驱动将无类型空参数解释为文本或零值。
                if (assignment.FileScope == "Application")
                    { db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET file_scope='Application',application_id=@application,source_module=@source,owner_user_id=NULL WHERE id=@id",
                        new { application = context.ApplicationId, source = assignment.SourceModule, id = row.Id }); }
                else { if (assignment.FileScope == "Platform")
                    { db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET file_scope='Platform',application_id=NULL,source_module=@source,owner_user_id=NULL WHERE id=@id",
                        new { source = assignment.SourceModule, id = row.Id }); }
                else { if (assignment.FileScope == "Self")
                    { db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET file_scope='Self',application_id=NULL,source_module=@source,owner_user_id=@owner WHERE id=@id",
                        new { source = assignment.SourceModule, owner = assignment.OwnerUserId!.Value, id = row.Id }); } } }
            }
            return;
        }
        if (table.Name != "system_job_detail_entity") { return; }
        foreach (var row in table.Rows)
        {
            var scope = JobScope(plan, row) ?? throw new InvalidOperationException("Unproven job ownership cannot be applied.");
            // 平台作业明确写 SQL NULL，避免数据库驱动将无类型空参数解释为文本。
            if (scope == "Application")
                { db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET job_scope=@scope,application_id=@application WHERE id=@id",
                    new { scope, application = context.ApplicationId, id = row.Id }); }
            else
                { db.Ado.ExecuteCommand($"UPDATE {Q(table.Name)} SET job_scope=@scope,application_id=NULL WHERE id=@id",
                    new { scope, id = row.Id }); }
        }
    }

    private static bool IsRuntimeAudit(Table table, Row row, HashSet<long> applicationIds)
    {
        if (Platform.Contains(table.Name))
            { return row.Text(OwnershipColumnNames.EventScope) == "Global" && row.Text(OwnershipColumnNames.ApplicationIdentifier).Length == 0; }
        var applicationId = row.Number(OwnershipColumnNames.ApplicationIdentifier);
        return row.Text(OwnershipColumnNames.EventScope) == "Application" && applicationId > 0 && !string.IsNullOrWhiteSpace(row.Text(OwnershipColumnNames.SourceModule))
            && applicationIds.Contains(applicationId);
    }

    private static HashSet<string> Names(string names) => names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(name => name + "_entity").ToHashSet(StringComparer.Ordinal);
    private static string Q(string identifier) => '"' + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    private static void Add(Plan plan, string table, string key, string code, string detail) => plan.Result.Differences.Add(new(table, key, code, detail));
    private sealed record Table(string Name, HashSet<string> Columns, List<Row> Rows);
    private sealed class Plan
    {
        public OwnershipMigrationResult Result { get; } = new();
        public Dictionary<string, Table> Tables { get; } = new(StringComparer.Ordinal);
        public List<OwnershipMigrationDifference> Reviews { get; } = new();
        public HashSet<long> Players { get; } = new();
        public Dictionary<long, OwnershipFileScopeMap.Entry> FileAssignments { get; } = new();
    }
    private sealed class Row
    {
        private readonly DataRow data;
        public Row(DataRow data) { this.data = data; }
        public string Text(string column) => data.Table.Columns.Contains(column) && data[column] != DBNull.Value ? Convert.ToString(data[column], CultureInfo.InvariantCulture) ?? "" : "";
        public long Number(string column) => long.TryParse(Text(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
        public long Id => Number(OwnershipColumnNames.Identifier);
        public string Key => Text(OwnershipColumnNames.Identifier).Length > 0 ? Text(OwnershipColumnNames.Identifier) : "missing-id";
    }
}
