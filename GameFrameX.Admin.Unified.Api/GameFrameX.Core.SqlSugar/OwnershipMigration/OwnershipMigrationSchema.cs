using System.Reflection;
using System.Text.RegularExpressions;
using GameFrameX.Entity;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.ClientApiConfig;
using GameFrameX.Entity.Business.Device;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using GameFrameX.Entity.Business.Game.Online;
using GameFrameX.Entity.Business.Game.Release;
using GameFrameX.Entity.Business.Game.RemoteConfig;
using GameFrameX.Entity.Business.Game.Resource;
using GameFrameX.Entity.Business.Game.ServerConfig;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>应用归属结构的兼容准备与最终收紧。调用方独占连接并管理事务，任何失败整体回滚。</summary>
public sealed class OwnershipMigrationSchema : IOwnershipMigrationSchema
{
    /// <summary>直接归属实体的唯一清单；物理名称及列名均读取产品 SqlSugar 元数据。</summary>
    public static IReadOnlyList<Type> DirectEntityTypes { get; } = Array.AsReadOnly(new Type[] {
        typeof(AppSignatureKeyEntity), typeof(ChannelDefinitionEntity), typeof(ClientApiPolicyEntity), typeof(EmailConfigEntity),
        typeof(GameAnnouncementEntity), typeof(GameAntiCheatEventEntity), typeof(GameAppAssetPackageEntity), typeof(GameAppAssetPackageVersionEntity),
        typeof(GameAppDeviceEntity), typeof(GameAppDeviceGroupEntity), typeof(GameAppFeatureSwitchEntity), typeof(GameAppOpenAccessEntity),
        typeof(GameAppPackageEntity), typeof(GameAppReleaseVersionEntity), typeof(GameAppRemoteConfigEntity), typeof(GameAppRemoteConfigKeyEntity),
        typeof(GameAppRemoteConfigModeEntity), typeof(GameAppServerConfigEntity), typeof(GameAppVersionDefinitionEntity), typeof(GameAreaClassifyEntity),
        typeof(GameAreaEntity), typeof(GameBannerAnnouncementEntity), typeof(GameClientLocalizationEntity), typeof(GameCommodityEntity),
        typeof(GameDockerTagEntity), typeof(GameGoodsCatalogueEntity), typeof(GameGoodsEntity), typeof(GameHomeOnlineSampleEntity),
        typeof(GameLoginTicketKeyEntity), typeof(GameMailCampaignEntity), typeof(GameMailEntity), typeof(GameMailTemplateCategoryEntity),
        typeof(GameMailTemplateEntity), typeof(GameOnlinePlayerSegmentEntity), typeof(GameOrderEntity), typeof(GameOrderFulfillmentEntity),
        typeof(GamePaymentConfigEntity), typeof(GamePenaltyEntity), typeof(GameRankEntryEntity), typeof(GameRedeemCodeChannelEntity),
        typeof(GameRedeemCodeEntity), typeof(GameReportEntity), typeof(GameRewardTemplateEntity), typeof(GameRewardTemplateGroupEntity),
        typeof(GameTimeJobEntity), typeof(GameUserArchiveEntity), typeof(GameUserEmailEntity), typeof(GameUserLogoutRecordEntity),
        typeof(GameUserRewardEntity), typeof(GameWebShopEntity), typeof(LogAuditEntity), typeof(LogDiffEntity), typeof(LogExceptionEntity),
        typeof(LogOperationEntity), typeof(LogVisitEntity), typeof(SessionKeyEntity), typeof(OperationsParentMutationEntity),
    });

    /// <summary>存量版本没有的应用、成员、玩家档案和远程操作记录表，由升级事务创建。</summary>
    public static IReadOnlyList<Type> DependencyEntityTypes { get; } = Array.AsReadOnly(new Type[] {
        typeof(ApplicationEntity), typeof(ApplicationMemberEntity), typeof(GameAppPlayerProfileEntity), typeof(OperationsParentMutationEntity),
    });

    /// <summary>历史审计保留在原表，通过明确事件范围隔离，空应用绝不等于全局。</summary>
    public static IReadOnlyList<Type> AuditEntityTypes { get; } = Array.AsReadOnly(new Type[] {
        typeof(LogAuditEntity), typeof(LogDiffEntity), typeof(LogExceptionEntity), typeof(LogOperationEntity), typeof(LogVisitEntity),
        typeof(SystemLogAuditEntity), typeof(SystemLogDiffEntity), typeof(SystemLogExceptionEntity), typeof(SystemLogOperationEntity),
        typeof(SystemLogVisitEntity), typeof(SystemLogOperationArchiveEntity), typeof(SystemLogVisitArchiveEntity),
    });

    private static readonly Type[] MixedEntityTypes = { typeof(FileEntity), typeof(SystemJobDetailEntity) };

    private sealed record CompatibilityTable(Type Type, string[] Columns);

    private static readonly CompatibilityTable[] CompatibilityColumns = {
        new(typeof(RoleEntity), new[] { "usage", "is_application_administrator" }),
        new(typeof(GlobalApiEndpointEntity), new[] { "is_platform_scoped" }),
    };

    private static readonly string[] ScheduleEvidenceColumns = { "source", "mail_id", "created_id", "updated_id", "update_count", "update_time" };
    private static readonly string[] ScheduleInstructionColumns = { "submitted_by", "instruction_version" };

    /// <summary>核对旧调度表中识别邮件与最后提交者所需的历史列。资料缺失时返回阻断差异及受影响任务数，保留原始记录供维护核对。</summary>
    public static OwnershipMigrationResult InspectScheduleEvidence(ISqlSugarClient db)
    {
        var result = new OwnershipMigrationResult();
        var table = Table(db, typeof(GameTimeJobEntity));
        if (!IsPostgres(db) || !Exists(db, table)) return result;
        var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => column.DbColumnName).ToHashSet();
        var missing = ScheduleEvidenceColumns.Where(column => !columns.Contains(column)).ToArray();
        if (missing.Length == 0) return result;
        // 归因回填涉及调度表中的每一条旧指令，无法依赖缺失的列进一步缩小范围。
        var count = db.Ado.GetLong($"SELECT COUNT(*) FROM {Q(db, table)}");
        result.Differences.Add(new(table, string.Join(",", missing), "SCHEDULE_EVIDENCE_COLUMNS_MISSING",
            $"调度归因材料缺失；影响任务行数={count}。暂停消费并保留任务与草稿，核对原始结构后重新运行维护。"));
        return result;
    }

    /// <summary>先核实旧调度归因材料，再添加过渡列与依赖表。遇到阻断差异时直接返回，所有旧表保持原状。</summary>
    public OwnershipMigrationResult Prepare(ISqlSugarClient db)
    {
        var inspection = InspectScheduleEvidence(db);
        if (inspection.HasBlockingDifferences) return inspection;
        foreach (var type in DependencyEntityTypes)
        {
            var table = Table(db, type);
            if (!Exists(db, table)) db.CodeFirst.InitTables(type);
        }

        foreach (var type in DirectEntityTypes.Concat(AuditEntityTypes).Concat(MixedEntityTypes).Distinct())
        {
            var table = Table(db, type);
            if (!Exists(db, table)) continue;
            AddColumn(db, type, "application_id");
            if (AuditEntityTypes.Contains(type))
            {
                AddColumn(db, type, "source_module");
                AddColumn(db, type, "event_scope");
            }
        }
        foreach (var type in new[] { typeof(GameAntiCheatEventEntity), typeof(GameReportEntity) })
            if (Exists(db, Table(db, type))) AddColumn(db, type, "area_id");
        var files = Table(db, typeof(FileEntity));
        if (Exists(db, files))
        {
            AddColumn(db, typeof(FileEntity), "file_scope");
            AddColumn(db, typeof(FileEntity), "source_module");
            AddColumn(db, typeof(FileEntity), "owner_user_id");
        }
        PrepareOperationalColumns(db);
        var jobs = Table(db, typeof(SystemJobDetailEntity));
        if (Exists(db, jobs)) AddColumn(db, typeof(SystemJobDetailEntity), "job_scope");
        foreach (var schema in CompatibilityColumns)
            if (Exists(db, Table(db, schema.Type)))
                foreach (var column in schema.Columns) AddColumn(db, schema.Type, column);
        return inspection;
    }

    /// <summary>数据核对通过后收紧；历史未知审计允许空归属，应用事件必须具备正应用与来源模块。</summary>
    public void Complete(ISqlSugarClient db)
    {
        foreach (var type in DirectEntityTypes.Concat(new[] { typeof(GameAppPlayerProfileEntity), typeof(ApplicationMemberEntity) }).Where(type => !AuditEntityTypes.Contains(type)))
        {
            var table = Table(db, type);
            if (!Exists(db, table)) continue;
            if (db.Ado.GetInt($"SELECT COUNT(*) FROM {Q(db, table)} WHERE {Q(db, "application_id")} IS NULL OR {Q(db, "application_id")} <= 0") != 0)
                throw new InvalidOperationException($"Unattributed rows prevent schema completion: {table}");
            SetNotNull(db, table, "application_id");
            AddCheck(db, table, "ownership_application", "application_id > 0");
        }
        var profileTable = Table(db, typeof(GameAppPlayerProfileEntity));
        if (Exists(db, profileTable))
        {
            SetNotNull(db, profileTable, "user_id");
            AddCheck(db, profileTable, "profile_user", "user_id > 0");
        }
        foreach (var type in AuditEntityTypes)
        {
            var table = Table(db, type);
            if (!Exists(db, table)) continue;
            // SQL NULL 不通过范围判定，历史空范围归入 Unknown 隔离，而非 Global。
            db.Updateable<Dictionary<string, object>>(new Dictionary<string, object> { ["event_scope"] = "Unknown" })
                .AS(table).Where($"{Q(db, "event_scope")} IS NULL").ExecuteCommand();
            AddCheck(db, table, "ownership_scope", AuditCheckExpression(type));
        }
        foreach (var schema in CompatibilityColumns)
        {
            var table = Table(db, schema.Type);
            if (!Exists(db, table)) continue;
            foreach (var column in schema.Columns)
            {
                var value = column == "usage" ? (object)0 : false;
                db.Updateable<Dictionary<string, object>>(new Dictionary<string, object> { [column] = value })
                    .AS(table).Where($"{Q(db, column)} IS NULL").ExecuteCommand();
                SetNotNull(db, table, column);
            }
        }
        foreach (var type in MixedEntityTypes)
        {
            var table = Table(db, type);
            if (Exists(db, table)) AddCheck(db, table, "ownership_scope", MixedCheckExpression(type));
        }
        foreach (var type in DirectEntityTypes.Concat(DependencyEntityTypes).Concat(MixedEntityTypes).Distinct())
        {
            var table = Table(db, type);
            if (!Exists(db, table)) continue;
            foreach (var index in Indexes(db, type).Where(index => index.Columns.Contains("application_id")))
                ReplaceIndex(db, table, index);
        }

        EnsureOperationalIndexes(db);
        AuthorizationRevisionSchema.Install(db);
    }

    /// <summary>为已完成归属迁移的数据库补齐运营约束。保持原归属、检查点及授权数据。</summary>
    public bool UpgradeOperationalSchema(ISqlSugarClient db)
    {
        if (InspectScheduleEvidence(db).HasBlockingDifferences) return false;
        var revisionInstalled = AuthorizationRevisionSchema.Install(db);
        var differences = Verify(db).Differences;
        if (!differences.Any(item => item.Code is "schema_operational_index" or "schema_protocol_length" || item.Code == "schema_column_missing"
            && (FulfillmentEvidenceColumns.Contains(item.Key) || new[] { "audit_super_admin", "audit_sources", "report_key", "submitted_by", "instruction_version" }.Contains(item.Key))
            || item.Code == "schema_index_mismatch" && item.Key == "ux_game_order_report_key")) return QuarantineUnattributedMail(db) + QuarantineLegacyPurchases(db) > 0 || revisionInstalled;
        PrepareOperationalColumns(db);
        var table = Table(db, typeof(GameOrderEntity));
        if (Exists(db, table))
        {
            var index = Indexes(db, typeof(GameOrderEntity)).Single(value => value.Name == "ux_game_order_report_key");
            if (!IndexMatches(db, table, index) && !db.DbMaintenance.IsAnyIndex(index.Name))
                db.DbMaintenance.CreateIndex(table, index.Columns, index.Name, true);
        }
        EnsureOperationalIndexes(db);
        return true;
    }

    /// <summary>识别旧版 PG 中容量低于实体最小档的协议列。无长度上限或容量更大的列保留原类型。</summary>
    private static bool HasShortDispatchProtocol(ISqlSugarClient db, string table) => IsPostgres(db) &&
        db.Ado.GetInt("SELECT COUNT(*) FROM pg_attribute WHERE attrelid=to_regclass(@table) AND attname='dispatch_protocol' "
            + "AND NOT attisdropped AND atttypid='varchar'::regtype AND atttypmod - 4 BETWEEN 1 AND @maximum",
            new SugarParameter("@table", table), new SugarParameter("@maximum", EntityStringLength.Length256 - 1)) > 0;

    private static readonly string[] FulfillmentEvidenceColumns = { "dispatch_protocol", "receiver_receipt", "recharge_evidence", "historical_credit", "explicit_retry" };

    private static void PrepareOperationalColumns(ISqlSugarClient db)
    {
        if (Exists(db, Table(db, typeof(FileEntity))))
        {
            AddColumn(db, typeof(FileEntity), "audit_super_admin");
            AddColumn(db, typeof(FileEntity), "audit_sources");
        }
        var orders = Table(db, typeof(GameOrderEntity));
        if (Exists(db, orders))
        {
            AddColumn(db, typeof(GameOrderEntity), "report_key");
            if (HasColumns(db, orders, "order_id", "real_money"))
                db.Ado.ExecuteCommand($"UPDATE {Q(db, orders)} SET report_key = order_id WHERE report_key IS NULL AND real_money IS NOT NULL AND order_id <> ''");
        }
        var ledger = Table(db, typeof(GameOrderFulfillmentEntity));
        if (Exists(db, ledger))
        {
            foreach (var column in FulfillmentEvidenceColumns) AddColumn(db, typeof(GameOrderFulfillmentEntity), column);
            if (HasShortDispatchProtocol(db, ledger))
                db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, ledger)} ALTER COLUMN dispatch_protocol TYPE varchar({EntityStringLength.Length256})");
            QuarantineLegacyPurchases(db);
        }
        var schedules = Table(db, typeof(GameTimeJobEntity));
        if (Exists(db, schedules))
        {
            AddColumn(db, typeof(GameTimeJobEntity), "submitted_by");
            AddColumn(db, typeof(GameTimeJobEntity), "instruction_version");
            if (HasColumns(db, schedules, ScheduleEvidenceColumns.Concat(ScheduleInstructionColumns).ToArray()))
                db.Ado.ExecuteCommand($"UPDATE {Q(db, schedules)} SET submitted_by = CASE WHEN updated_id > 0 THEN updated_id WHEN COALESCE(update_count, 0) = 0 AND COALESCE(update_time, 0) = 0 AND created_id > 0 THEN created_id END, instruction_version = CASE WHEN updated_id > 0 THEN 2 ELSE 1 END WHERE instruction_version IS NULL");
            QuarantineUnattributedMail(db);
        }
    }

    /// <summary>冻结缺少协议证明的旧采购失败行，以及订单已发而账本仍失败的矛盾行。保留原失败原因和账本身份。</summary>
    private static int QuarantineLegacyPurchases(ISqlSugarClient db)
    {
        var table = Table(db, typeof(GameOrderFulfillmentEntity));
        var orders = Table(db, typeof(GameOrderEntity));
        if (!Exists(db, table) || !Exists(db, orders) || !HasColumns(db, table, "dispatch_protocol")) return 0;
        return db.Ado.ExecuteCommand($"UPDATE {Q(db, table)} AS ledger SET status=5, dispatch_protocol=CASE WHEN dispatch_protocol='keyed' OR status=6 THEN 'keyed-review' WHEN status=3 THEN 'legacy' ELSE 'legacy-review' END "
            + "WHERE type=1 AND ((dispatch_protocol IS NULL AND status IN (1,3,5)) "
            + $"OR ((status=3 OR (status=6 AND COALESCE(dispatch_protocol,'keyed')='keyed')) AND EXISTS(SELECT 1 FROM {Q(db, orders)} o WHERE o.id=ledger.order_id AND o.application_id=ledger.application_id AND o.status=3)) "
            + $"OR (status=2 AND EXISTS(SELECT 1 FROM {Q(db, orders)} o WHERE o.id=ledger.order_id AND o.application_id=ledger.application_id AND o.status=2)))");
    }

    /// <summary>历史系统邮件指令有编辑痕迹却无最后编辑人时，将版本置零并保留草稿。零版本供运营复核，重复升级不会改写。</summary>
    private static int QuarantineUnattributedMail(ISqlSugarClient db)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL) return 0;
        var table = Table(db, typeof(GameTimeJobEntity));
        if (!Exists(db, table) || !HasColumns(db, table, "source", "mail_id", "submitted_by", "instruction_version",
            "update_count", "update_time", "updated_id")) return 0;
        return db.Ado.ExecuteCommand($"UPDATE {Q(db, table)} SET instruction_version = 0 "
            + "WHERE source = 'System' AND mail_id > 0 AND COALESCE(instruction_version, 1) <> 0 "
            + "AND COALESCE(submitted_by, 0) = 0 AND (COALESCE(update_count, 0) > 0 OR COALESCE(update_time, 0) > 0 OR COALESCE(updated_id, 0) > 0)");
    }

    private sealed record ActiveIndex(Type Type, string Name, string Key, string Predicate);

    private static readonly ActiveIndex[] ActiveIndexes =
    {
        new(typeof(ApplicationEntity), "ux_application_active_name", "name", "is_deleted = false"),
        new(typeof(GameAppPackageEntity), "ux_game_app_package_active_default", "application_id", "is_default = true AND is_deleted = false"),
    };

    internal static void EnsureOperationalIndexes(ISqlSugarClient db)
    {
        foreach (var index in ActiveIndexes)
            EnsureActiveUniqueIndex(db, index.Type, index.Name, index.Key, index.Predicate);
    }

    /// <summary>只读核对列、应用业务唯一索引与检查约束，差异不包含任何业务载荷。</summary>
    public OwnershipMigrationResult Verify(ISqlSugarClient db)
    {
        var result = InspectScheduleEvidence(db);
        if (IsPostgres(db))
            foreach (var missing in AuthorizationRevisionSchema.Missing(db))
                result.Differences.Add(new(missing, "authorization_revision", "schema_authorization_revision", "Authorization revision row or trigger is missing."));
        foreach (var type in DirectEntityTypes.Concat(AuditEntityTypes).Concat(MixedEntityTypes).Concat(DependencyEntityTypes).Distinct())
        {
            var table = Table(db, type);
            if (!Exists(db, table))
            {
                result.Differences.Add(new(table, "", "schema_table_missing", "Required ownership table is missing."));
                continue;
            }
            var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
            var expectedNames = new List<string> { "application_id" };
            if (type == typeof(ApplicationEntity)) expectedNames.Clear();
            if (type == typeof(GameAppPlayerProfileEntity)) expectedNames.Add("user_id");
            if (AuditEntityTypes.Contains(type)) expectedNames.AddRange(new[] { "source_module", "event_scope" });
            if (type == typeof(FileEntity)) expectedNames.AddRange(new[] { "file_scope", "source_module", "owner_user_id", "audit_super_admin", "audit_sources" });
            if (type == typeof(GameOrderEntity)) expectedNames.Add("report_key");
            if (type == typeof(GameOrderFulfillmentEntity))
            {
                expectedNames.AddRange(FulfillmentEvidenceColumns);
                if (HasShortDispatchProtocol(db, table))
                    result.Differences.Add(new(table, "dispatch_protocol", "schema_protocol_length", "Dispatch protocol column is too narrow."));
            }
            if (type == typeof(GameTimeJobEntity)) expectedNames.AddRange(new[] { "submitted_by", "instruction_version" });
            if (type == typeof(SystemJobDetailEntity)) expectedNames.Add("job_scope");
            foreach (var name in expectedNames)
            {
                var column = columns.SingleOrDefault(column => column.DbColumnName == name);
                if (column is null) result.Differences.Add(new(table, name, "schema_column_missing", "Required ownership column is missing."));
                else if (name == "application_id" && !AuditEntityTypes.Contains(type) && !MixedEntityTypes.Contains(type) && column.IsNullable)
                    result.Differences.Add(new(table, name, "schema_nullable_application", "Direct ownership must be NOT NULL."));
                else if (type == typeof(GameAppPlayerProfileEntity) && name == "user_id" && column.IsNullable)
                    result.Differences.Add(new(table, name, "schema_nullable_user", "Profile identity must be NOT NULL."));
            }
            foreach (var index in Indexes(db, type).Where(index => index.Columns.Contains("application_id")))
            {
                if (!IndexMatches(db, table, index)) result.Differences.Add(new(table, index.Name, "schema_index_mismatch", "Ownership index columns or uniqueness differ."));
            }
            if (DirectEntityTypes.Contains(type) && !AuditEntityTypes.Contains(type) || type == typeof(GameAppPlayerProfileEntity) || type == typeof(ApplicationMemberEntity))
                VerifyCheck(db, result, table, "ownership_application", "application_id > 0");
            if (AuditEntityTypes.Contains(type)) VerifyCheck(db, result, table, "ownership_scope", AuditCheckExpression(type));
            if (MixedEntityTypes.Contains(type)) VerifyCheck(db, result, table, "ownership_scope", MixedCheckExpression(type));
            if (type == typeof(GameAppPlayerProfileEntity))
                VerifyCheck(db, result, table, "profile_user", "user_id > 0");
        }
        foreach (var schema in CompatibilityColumns)
        {
            var table = Table(db, schema.Type);
            if (!Exists(db, table)) continue;
            var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
            foreach (var name in schema.Columns)
            {
                var column = columns.SingleOrDefault(column => column.DbColumnName == name);
                if (column is null || column.IsNullable)
                    result.Differences.Add(new(table, name, "schema_compatibility_column", "Authorization metadata column is missing or nullable."));
            }
        }
        if (IsPostgres(db) || IsSqlite(db))
        {
            foreach (var index in ActiveIndexes)
            {
                var table = Table(db, index.Type);
                var definition = IsPostgres(db)
                    ? db.Ado.GetString("SELECT pg_get_indexdef(i.indexrelid) FROM pg_index i WHERE i.indrelid=to_regclass(@table) AND i.indexrelid=to_regclass(@name) AND i.indisvalid AND i.indisready", new SugarParameter("@table", table), new SugarParameter("@name", index.Name))
                    : db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='index' AND tbl_name=@table AND name=@name", new SugarParameter("@table", table), new SugarParameter("@name", index.Name));
                var ddl = (definition ?? string.Empty).Replace("\"", string.Empty);
                var parts = Regex.Split(ddl, @"\s+WHERE\s+", RegexOptions.IgnoreCase);
                if (parts.Length != 2 || !parts[0].StartsWith("CREATE UNIQUE INDEX ", StringComparison.OrdinalIgnoreCase)
                    || !parts[0].EndsWith("(" + index.Key + ")", StringComparison.OrdinalIgnoreCase)
                    || NormalizeCheck(parts[1]) != NormalizeCheck(index.Predicate))
                    result.Differences.Add(new(table, index.Name, "schema_operational_index", "Active uniqueness index is missing or differs."));
            }
        }
        return result;
    }

    /// <summary>新装和升级共用有效记录唯一约束。存量冲突须先由维护者核对，事务不会自动挑选或删除记录。</summary>
    private static void EnsureActiveUniqueIndex(ISqlSugarClient db, Type type, string name, string key, string predicate)
    {
        var table = Table(db, type);
        if ((!IsPostgres(db) && !IsSqlite(db)) || !Exists(db, table)) return;
        var target = Q(db, table);
        if (db.Ado.GetInt($"SELECT COUNT(*) FROM (SELECT {key} FROM {target} WHERE {predicate} GROUP BY {key} HAVING COUNT(*) > 1) duplicates") > 0)
            throw new InvalidOperationException($"存量记录重复，无法创建唯一索引 {name}。");
        db.Ado.ExecuteCommand($"CREATE UNIQUE INDEX IF NOT EXISTS {Q(db, name)} ON {target} ({key}) WHERE {predicate}");
    }

    private static bool HasColumns(ISqlSugarClient db, string table, params string[] required)
    {
        var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(item => item.DbColumnName).ToHashSet();
        return required.All(columns.Contains);
    }

    private static void AddColumn(ISqlSugarClient db, Type type, string name)
    {
        var table = Table(db, type);
        if (db.DbMaintenance.GetColumnInfosByTableName(table, false).Any(item => item.DbColumnName == name)) return;
        var entityColumn = db.EntityMaintenance.GetEntityInfoNoCache(type).Columns.Single(column => column.DbColumnName == name);
        var propertyType = Nullable.GetUnderlyingType(entityColumn.PropertyInfo.PropertyType) ?? entityColumn.PropertyInfo.PropertyType;
        if (propertyType.IsEnum) propertyType = typeof(int);
        db.DbMaintenance.AddColumn(table, new DbColumnInfo {
            DbColumnName = name, TableName = table,
            DataType = entityColumn.DataType == StaticConfig.CodeFirst_BigString && (IsPostgres(db) || IsSqlite(db)) ? "text"
                : string.IsNullOrEmpty(entityColumn.DataType) ? db.Ado.DbBind.GetDbTypeName(propertyType.Name) : entityColumn.DataType,
            Length = entityColumn.Length, DecimalDigits = entityColumn.DecimalDigits,
            IsNullable = true,
        });
    }

    private static void SetNotNull(ISqlSugarClient db, string table, string name)
    {
        var column = db.DbMaintenance.GetColumnInfosByTableName(table, false).Single(column => column.DbColumnName == name);
        if (IsPostgres(db))
            db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ALTER COLUMN {Q(db, name)} SET NOT NULL, ALTER COLUMN {Q(db, name)} DROP DEFAULT");
        else if (IsSqlite(db)) SetSqliteNotNull(db, table, name);
        else if (column.IsNullable)
        {
            column.IsNullable = false;
            db.DbMaintenance.UpdateColumn(table, column);
        }
    }

    private static void SetSqliteNotNull(ISqlSugarClient db, string table, string name)
    {
        var columns = db.DbMaintenance.GetColumnInfosByTableName(table, false);
        if (!columns.Single(column => column.DbColumnName == name).IsNullable) return;
        var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
        var pattern = "(?i)([\\\"`\\[]?" + Regex.Escape(name) + "[\\\"`\\]]?\\s+\\w+(?:\\([^)]*\\))?)(?:\\s+NULL\\b)?";
        var updated = Regex.Replace(sql, pattern, match => match.Groups[1].Value + " NOT NULL");
        RebuildSqlite(db, table, updated);
    }

    private static void RebuildSqlite(ISqlSugarClient db, string table, string createSql)
    {
        var temporary = "ownership_rebuild_" + table;
        var schema = db.Ado.GetDataTable("SELECT sql FROM sqlite_master WHERE tbl_name=@name AND type IN ('index','trigger') AND sql IS NOT NULL", new SugarParameter("@name", table));
        var definitionStart = createSql.IndexOf('(');
        db.Ado.ExecuteCommand($"CREATE TABLE {Q(db, temporary)} " + createSql[definitionStart..]);
        var columnNames = string.Join(",", db.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => Q(db, column.DbColumnName)));
        db.Ado.ExecuteCommand($"INSERT INTO {Q(db, temporary)} ({columnNames}) SELECT {columnNames} FROM {Q(db, table)}");
        db.Ado.ExecuteCommand($"DROP TABLE {Q(db, table)}");
        db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, temporary)} RENAME TO {Q(db, table)}");
        foreach (System.Data.DataRow item in schema.Rows) db.Ado.ExecuteCommand((string)item["sql"]);
    }

    private static void AddCheck(ISqlSugarClient db, string table, string suffix, string expression)
    {
        var name = CheckName(table, suffix);
        if (IsPostgres(db))
        {
            if (db.Ado.GetInt("SELECT COUNT(*) FROM pg_constraint WHERE conrelid=to_regclass(@table) AND conname=@name", new SugarParameter("@table", table), new SugarParameter("@name", name)) == 0)
                db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} ADD CONSTRAINT {Q(db, name)} CHECK ({expression})");
        }
        else if (IsSqlite(db))
        {
            var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
            if (!sql.Contains(Q(db, name), StringComparison.Ordinal))
            {
                var closer = sql.LastIndexOf(')');
                RebuildSqlite(db, table, sql.Insert(closer, $", CONSTRAINT {Q(db, name)} CHECK ({expression})"));
            }
        }
    }

    private static string AuditCheckExpression(Type type) => DirectEntityTypes.Contains(type)
        ? "event_scope IS NOT NULL AND ((event_scope = 'Unknown' AND application_id IS NULL) OR (event_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
        : "event_scope IS NOT NULL AND (event_scope = 'Unknown' OR event_scope = 'Global') AND application_id IS NULL";

    private static string MixedCheckExpression(Type type) => type == typeof(FileEntity)
        ? "file_scope IS NOT NULL AND (((file_scope = 'Unknown' OR file_scope = 'Platform') AND application_id IS NULL) OR (file_scope = 'Self' AND application_id IS NULL AND owner_user_id IS NOT NULL AND owner_user_id > 0) OR (file_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0 AND source_module IS NOT NULL AND length(trim(source_module)) > 0))"
        : "job_scope IS NOT NULL AND (((job_scope = 'Unknown' OR job_scope = 'Platform') AND application_id IS NULL) OR (job_scope = 'Application' AND application_id IS NOT NULL AND application_id > 0))";

    private static void VerifyCheck(ISqlSugarClient db, OwnershipMigrationResult result, string table, string suffix, string expression)
    {
        // SqlSugar 未提供通用 CHECK 元数据；严格的物理表达式校验仅用于已有 PG/SQLite 基线。
        if (!IsPostgres(db) && !IsSqlite(db)) return;
        var name = CheckName(table, suffix);
        string actual;
        if (IsPostgres(db))
            actual = db.Ado.GetString("SELECT pg_get_expr(conbin,conrelid) FROM pg_constraint WHERE conrelid=to_regclass(@table) AND conname=@name AND contype='c' AND convalidated", new SugarParameter("@table", table), new SugarParameter("@name", name));
        else
        {
            var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
            var start = sql.IndexOf(Q(db, name), StringComparison.Ordinal);
            actual = "";
            if (start >= 0)
            {
                start = sql.IndexOf('(', start);
                var depth = 0;
                for (var end = start; start >= 0 && end < sql.Length; end++)
                {
                    if (sql[end] == '(') depth++;
                    if (sql[end] == ')' && --depth == 0) { actual = sql[(start + 1)..end]; break; }
                }
            }
        }
        if (NormalizeCheck(actual) != NormalizeCheck(expression))
            result.Differences.Add(new(table, name, "schema_check_mismatch", "Ownership check expression is missing, unvalidated or differs."));
    }

    private static string NormalizeCheck(string expression) => Regex.Replace(
        Regex.Replace(Regex.Replace(expression.ToLowerInvariant().Replace("btrim(", "trim(", StringComparison.Ordinal),
            @"\btrim\s*\(\s*both\s+from\s+", "trim("), "::(?:text|character varying|bigint|integer)", ""),
        "[\\s()\\\"\\[\\]`]+", "");

    private sealed record OwnershipIndex(string Name, string[] Columns, bool Unique);

    private static IEnumerable<OwnershipIndex> Indexes(ISqlSugarClient db, Type type)
    {
        var info = db.EntityMaintenance.GetEntityInfoNoCache(type);
        foreach (var attribute in type.GetCustomAttributesData().Where(attribute => attribute.AttributeType == typeof(SugarIndexAttribute)))
        {
            var args = attribute.ConstructorArguments;
            var columns = new List<string>();
            for (var i = 1; i + 1 < args.Count; i += 2)
            {
                if (args[i].ArgumentType != typeof(string)) break;
                var property = (string)args[i].Value!;
                columns.Add(info.Columns.Single(column => column.PropertyName == property).DbColumnName);
            }
            yield return new((string)args[0].Value!, columns.ToArray(), args.Last().Value is true);
        }
    }

    private static void ReplaceIndex(ISqlSugarClient db, string table, OwnershipIndex index)
    {
        RemoveLegacyUniqueness(db, table, index);
        // 通用元数据只暴露索引名称，重建同名索引确保列序与唯一性来自实体定义。
        if ((IsPostgres(db) || IsSqlite(db)) && IndexMatches(db, table, index)) return;
        if (IsPostgres(db))
            db.Ado.ExecuteCommand($"ALTER TABLE {Q(db, table)} DROP CONSTRAINT IF EXISTS {Q(db, index.Name)}");
        if (db.DbMaintenance.IsAnyIndex(index.Name)) db.DbMaintenance.DropIndex(index.Name, table);
        db.DbMaintenance.CreateIndex(table, index.Columns, index.Name, index.Unique);
    }

    private sealed class LegacyIndex
    {
        public string Name { get; set; } = "";
        public string Columns { get; set; } = "";
        public string? ConstraintName { get; set; }
    }


    private static void RemoveLegacyUniqueness(ISqlSugarClient db, string table, OwnershipIndex target)
    {
        if (!target.Unique || target.Columns.Length < 2) return;
        var oldColumns = target.Columns.Where(column => column != "application_id").ToArray();
        if (IsPostgres(db))
        {
            var indexes = db.Ado.SqlQuery<LegacyIndex>("SELECT c.relname AS \"Name\", (SELECT string_agg(a.attname, ',' ORDER BY k.ordinality) FROM unnest(i.indkey) WITH ORDINALITY k(attnum,ordinality) JOIN pg_attribute a ON a.attrelid=i.indrelid AND a.attnum=k.attnum) AS \"Columns\", con.conname AS \"ConstraintName\" FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid LEFT JOIN pg_constraint con ON con.conindid=i.indexrelid AND con.contype='u' WHERE i.indrelid=to_regclass(@table) AND i.indisunique AND NOT i.indisprimary", new SugarParameter("@table", table));
            foreach (var index in indexes.Where(index => index.Columns == string.Join(",", oldColumns)))
            {
                if (index.ConstraintName is not null) db.DbMaintenance.DropConstraint(table, index.ConstraintName);
                else db.DbMaintenance.DropIndex(index.Name, table);
            }
            return;
        }
        if (!IsSqlite(db)) return;
        var sqliteIndexes = db.Ado.GetDataTable($"PRAGMA index_list({Q(db, table)})");
        foreach (System.Data.DataRow index in sqliteIndexes.Rows)
        {
            var name = (string)index["name"];
            var origin = (string)index["origin"];
            if (Convert.ToInt32(index["unique"]) != 1 || origin == "pk") continue;
            var columns = db.Ado.GetDataTable($"PRAGMA index_info({Q(db, name)})").Rows.Cast<System.Data.DataRow>()
                .OrderBy(column => Convert.ToInt32(column["seqno"])).Select(column => (string)column["name"]).ToArray();
            if (!columns.SequenceEqual(oldColumns)) continue;
            if (origin != "u") db.DbMaintenance.DropIndex(name, table);
            else
            {
                var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='table' AND name=@name", new SugarParameter("@name", table));
                var keyPattern = string.Join("\\s*,\\s*", oldColumns.Select(column => "[\\\"`\\[]?" + Regex.Escape(column) + "[\\\"`\\]]?"));
                var rewritten = Regex.Replace(sql, ",\\s*(?:CONSTRAINT\\s+(?:\\\"[^\\\"]+\\\"|\\w+)\\s+)?UNIQUE\\s*\\(\\s*" + keyPattern + "\\s*\\)", "", RegexOptions.IgnoreCase);
                if (rewritten == sql && oldColumns.Length == 1)
                    rewritten = Regex.Replace(sql, "([\\\"`\\[]?" + Regex.Escape(oldColumns[0]) + "[\\\"`\\]]?\\s+[^,]*?)\\bUNIQUE\\b", "$1", RegexOptions.IgnoreCase);
                if (rewritten == sql) throw new InvalidOperationException($"Cannot safely remove legacy uniqueness: {table}");
                RebuildSqlite(db, table, rewritten);
            }
        }
    }

    private static bool IndexMatches(ISqlSugarClient db, string table, OwnershipIndex index)
    {
        if (IsPostgres(db))
        {
            var definition = db.Ado.GetString("SELECT pg_get_indexdef(i.indexrelid) FROM pg_index i JOIN pg_class c ON c.oid=i.indexrelid WHERE i.indrelid=to_regclass(@table) AND c.relname=@name AND i.indisvalid", new SugarParameter("@table", table), new SugarParameter("@name", index.Name));
            var normalized = definition.Replace("\"", "", StringComparison.Ordinal);
            return normalized.Contains(index.Unique ? "CREATE UNIQUE INDEX " : "CREATE INDEX ", StringComparison.Ordinal)
                && normalized.EndsWith("(" + string.Join(", ", index.Columns) + ")", StringComparison.Ordinal);
        }
        if (!IsSqlite(db)) return db.DbMaintenance.GetIndexList(table).Contains(index.Name, StringComparer.OrdinalIgnoreCase);
        var sql = db.Ado.GetString("SELECT sql FROM sqlite_master WHERE type='index' AND tbl_name=@table AND name=@name", new SugarParameter("@table", table), new SugarParameter("@name", index.Name));
        var normalizedSql = Regex.Replace(sql.Replace("\"", "", StringComparison.Ordinal), "\\s+", "").ToLowerInvariant();
        return normalizedSql.StartsWith(index.Unique ? "createuniqueindex" : "createindex", StringComparison.Ordinal)
            && normalizedSql.EndsWith("(" + string.Join(",", index.Columns) + ")", StringComparison.Ordinal);
    }

    private static string CheckName(string table, string suffix) => "ck_own_" + table + (suffix == "ownership_application" ? "_app" : suffix == "profile_user" ? "_user" : "_scope");
    // SqlSugar 的进程级实体缓存不区分命名服务；迁移必须读取当前连接的实际映射。
    private static string Table(ISqlSugarClient db, Type type) => db.EntityMaintenance.GetEntityInfoNoCache(type).DbTableName;
    private static bool Exists(ISqlSugarClient db, string table) => db.DbMaintenance.IsAnyTable(table, false);
    private static bool IsPostgres(ISqlSugarClient db) => db.CurrentConnectionConfig.DbType == DbType.PostgreSQL;
    private static string Q(ISqlSugarClient db, string name) => OwnershipMigrationDatabaseGate.Quote(db, name);
    private static bool IsSqlite(ISqlSugarClient db) => db.CurrentConnectionConfig.DbType == DbType.Sqlite;
}
