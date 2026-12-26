using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar.OwnershipMigration;

/// <summary>业务应用与分包的主库引用。只在空库创建，后续启动检查目录，不自动修复历史库。</summary>
public static class ApplicationReferences
{
    /// <summary>日志、历史快照、可无归属的文件和平台作业仅保留逻辑关联。</summary>
    private static readonly HashSet<string> Logical = new(StringComparer.Ordinal)
    {
        "FileEntity", "SystemJobDetailEntity", "GameHomeOnlineSampleEntity", "GameUserArchiveEntity",
        "GameUserLogoutRecordEntity", "GamePurchaseOrderPageSnapshotEntity", "GameReportEntity",
        "GameAntiCheatEventEntity", "OperationsParentMutationEntity"
    };

    /// <summary>逐表列出归属规则，物理表名使用生产 SqlSugar 元数据。</summary>
    public sealed record Reference(string Table, bool Physical, string[] Packages);

    public static IEnumerable<Reference> Inventory(ISqlSugarClient db)
    {
        foreach (var type in typeof(ApplicationEntity).Assembly.GetTypes()
                     .Where(t => t.IsClass && !t.IsAbstract && t.IsDefined(typeof(SugarTable), false))
                     .Where(SqlSugarEntityBoundary.IsMainDatabaseTable).OrderBy(t => t.Name))
        {
            var info = db.EntityMaintenance.GetEntityInfoNoCache(type);
            var columns = info.Columns.Where(c => !c.IsIgnore).Select(c => c.DbColumnName).ToHashSet();
            var packages = new[] { "package_id", "source_package_id", "effective_package_id", "parent_package_id" }
                .Where(columns.Contains).ToArray();
            var app = columns.Contains("application_id");
            if (!app && packages.Length == 0) { continue; }
            yield return new Reference(info.DbTableName, app && !Logical.Contains(type.Name) &&
                !OwnershipMigrationSchema.AuditEntityTypes.Contains(type), packages);
        }
    }

    /// <summary>使用组合外键阻止同一个包号在错误的应用下被引用。</summary>
    public static void Ensure(ISqlSugarClient db, bool create)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.PostgreSQL) { return; }
        var app = db.EntityMaintenance.GetEntityInfoNoCache(typeof(ApplicationEntity)).DbTableName;
        var package = db.EntityMaintenance.GetEntityInfoNoCache(typeof(GameAppPackageEntity)).DbTableName;
        var count = 0;
        void Constraint(string table, string name, string definition)
        {
            if (create) { db.Ado.ExecuteCommand($"ALTER TABLE \"{table}\" ADD CONSTRAINT \"{name}\" {definition}"); }
            var actual = db.Ado.GetString(@"SELECT pg_get_constraintdef(oid) FROM pg_constraint
                WHERE conrelid=to_regclass(@table) AND conname=@name AND convalidated",
                new SugarParameter("@table", table), new SugarParameter("@name", name));
            if (!string.Equals(actual, definition, StringComparison.Ordinal))
                { throw new InvalidOperationException($"应用引用约束不匹配 {table}.{name}，期望 {definition}，实际 {actual}"); }
            count++;
        }

        Constraint(package, "uq_package_application_id", "UNIQUE (application_id, id)");
        foreach (var (table, physical, packages) in Inventory(db))
        {
            if (!physical) { continue; }
            Constraint(table, "fk_business_application", $"FOREIGN KEY (application_id) REFERENCES {app}(id) ON DELETE RESTRICT");
            foreach (var column in packages)
            {
                Constraint(table, "ck_positive_" + column, $"CHECK (({column} > 0))");
                Constraint(table, "fk_business_" + column,
                    $"FOREIGN KEY (application_id, {column}) REFERENCES {package}(application_id, id) ON DELETE RESTRICT");
            }
        }
        Constraint("game_payment_config_entity", "uq_payment_dimension", "UNIQUE (application_id, package_id, pay_channel, is_sandbox, id)");
        Constraint("game_payment_config_version_entity", "fk_payment_config", "FOREIGN KEY (application_id, package_id, pay_channel, is_sandbox, config_id) REFERENCES game_payment_config_entity(application_id, package_id, pay_channel, is_sandbox, id) ON DELETE RESTRICT");
        Constraint("game_payment_config_version_entity", "uq_config_version", "UNIQUE (config_id, id)");
        Constraint("game_payment_config_version_entity", "uq_package_version", "UNIQUE (application_id, package_id, id)");
        Constraint("game_payment_config_entity", "fk_current_version", "FOREIGN KEY (id, current_version_id) REFERENCES game_payment_config_version_entity(config_id, id) ON DELETE RESTRICT");
        // 通用状态是直连三维事实的只读投影，禁止通过旧链独立推进。
        Constraint("game_order_entity", "ck_order_projection",
            "CHECK (((payment_state IS NULL) OR (status =\n" +
            "CASE\n" +
            "    WHEN ((refund_state)::text = 'confirmed'::text) THEN 7\n" +
            "    WHEN ((refund_state)::text = 'requested'::text) THEN 4\n" +
            "    WHEN ((delivery_state)::text = 'settled'::text) THEN 3\n" +
            "    WHEN ((payment_state)::text = 'closedUnpaid'::text) THEN 9\n" +
            "    WHEN ((payment_state)::text = 'paid'::text) THEN 2\n" +
            "    WHEN ((payment_state)::text = 'latePaid'::text) THEN 2\n" +
            "    WHEN ((payment_state)::text = 'pendingPayment'::text) THEN 1\n" +
            "    ELSE '-1'::integer\n" +
            "END)))");
        Constraint("game_order_entity", "ck_mini_revision",
            "CHECK ((((pay_channel)::text <> 'wechatminigame'::text) OR ((payment_config_version_id IS NOT NULL) AND (channel_config_revision IS NOT NULL) AND (channel_config_revision = payment_config_version_id) AND (channel_config_revision > 0) AND (length((merchant_scope)::text) > 0))))");

        Constraint("game_order_entity", "fk_payment_version", "FOREIGN KEY (application_id, effective_package_id, payment_config_version_id) REFERENCES game_payment_config_version_entity(application_id, package_id, id) ON DELETE RESTRICT");
        Console.WriteLine($"PostgreSQL 业务应用及分包已核验 {count} 项约束");
    }
}
