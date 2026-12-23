using GameFrameX.Application.OwnershipMigration.Grants;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>真实 PostgreSQL 下旧角色动作拆分、撤权幂等与事务回滚的产品模块验证。</summary>
public sealed class OwnershipGrantMigrationTests
{
    [SkippableFact]
    public async Task RestoredLegacySnapshot_UsesProductGrantModule_WithoutAccountCopiesOrImplicitAdministrator()
    {
        var dump = Environment.GetEnvironmentVariable("GFX_OWNERSHIP_LEGACY_DUMP");
        var container = Environment.GetEnvironmentVariable("GFX_OWNERSHIP_PG_CONTAINER")
            ?? Environment.GetEnvironmentVariable("GFX_OWNERSHIP_FIXTURE_CONTAINER");
        if (string.IsNullOrWhiteSpace(dump) || string.IsNullOrWhiteSpace(container))
            { Skip.If(true, "未指定授权隔离容器和旧版快照，跳过可选快照演练。"); }
        Assert.True(File.Exists(dump));
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (var database = postgres!)
        {
            var username = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString).Username!;
            var start = new global::System.Diagnostics.ProcessStartInfo("docker")
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in new[] { "exec", "-i", container!, "pg_restore", "--no-owner", "--no-privileges", "--exit-on-error", "-U", username, "-d", database.DatabaseName })
                { start.ArgumentList.Add(argument); }
            using (var process = global::System.Diagnostics.Process.Start(start)!)
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                using (var input = File.OpenRead(dump!)) { await input.CopyToAsync(process.StandardInput.BaseStream); }
                process.StandardInput.Close();
                await process.WaitForExitAsync();
                await Task.WhenAll(output, error);
                // 恢复错误不回显数据库对象内容或凭据。
                Assert.Equal(0, process.ExitCode);
                using (var db = new SqlSugarClient(database.BuildDbConfig("main", false)))
                {
                    var migration = new OwnershipGrantMigration();
                    var context = new OwnershipMigrationContext(501);
                    var inspected = migration.Inspect(db, context);
                    Assert.False(inspected.HasBlockingDifferences, Codes(inspected));
                    Assert.False(db.DbMaintenance.IsAnyTable("application_entity", false));
                    db.Ado.BeginTran();
                    try
                    {
                        new OwnershipMigrationSchema().Prepare(db);
                        migration.Apply(db, context);
                        var verified = migration.Verify(db, context);
                        Assert.False(verified.HasBlockingDifferences, Codes(verified));
                        migration.Apply(db, context);
                        Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity m JOIN role_entity r ON r.id=m.role_id WHERE m.application_id=501 AND r.is_application_administrator=true"));
                        Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity m JOIN system_user_entity u ON u.id=m.user_id WHERE m.application_id=501"));
                        db.Ado.CommitTran();
                    }
                    catch { db.Ado.RollbackTran(); throw; }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyRoles_MapExactActions_PreserveSharedAccountsAndOtherApplication_AndNeverRegrantRevokedMember(bool postgres)
    {
        using (var fixture = Create(postgres))
        {
            var db = fixture.Db;
            var migration = new OwnershipGrantMigration();
            var context = new OwnershipMigrationContext(501);
            var inspected = migration.Inspect(db, context);
            Assert.False(inspected.HasBlockingDifferences, Codes(inspected));
            Assert.False(db.DbMaintenance.IsAnyTable("system_ownership_grant_migration_entity", false));
            Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=501"));
            fixture.Prepare();
            db.Ado.BeginTran();
            try
            {
                migration.Apply(db, context);
                Assert.False(migration.Verify(db, context).HasBlockingDifferences);
                db.Ado.CommitTran();
            }
            catch { db.Ado.RollbackTran(); throw; }
            var readerRole = db.Ado.GetLong("SELECT role_id FROM application_member_entity WHERE application_id=501 AND user_id=101");
            var mailRole = db.Ado.GetLong("SELECT role_id FROM application_member_entity WHERE application_id=501 AND user_id=102");
            Assert.True(readerRole > 0);
            Assert.True(mailRole > 0);
            Assert.Equal(new long[] { 10, 11, 14 }, MenuIds(db, readerRole));
            Assert.Equal(new long[] { 20, 21 }, MenuIds(db, mailRole));
            Assert.Equal(new long[] { 30, 31 }, MenuIds(db, 201));
            Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM role_entity WHERE is_application_administrator=true"));
            Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=501 AND user_id IN (103,901)"));
            Assert.Equal(1, db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=999 AND user_id=101 AND role_id=299"));
            Assert.Equal(3, db.Ado.GetInt("SELECT count(*) FROM user_entity"));
            Assert.Equal(1, db.Ado.GetInt("SELECT count(*) FROM system_user_entity"));
            Assert.Equal(2, db.Ado.GetInt("SELECT count(*) FROM game_user_entity"));
            var roleCount = db.Ado.GetInt("SELECT count(*) FROM role_entity");
            migration.Apply(db, context);
            Assert.Equal(roleCount, db.Ado.GetInt("SELECT count(*) FROM role_entity"));
            db.Ado.ExecuteCommand("DELETE FROM application_member_entity WHERE application_id=501 AND user_id=101");
            migration.Apply(db, context);
            Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=501 AND user_id=101"));
            var verified = migration.Verify(db, context);
            Assert.False(verified.HasBlockingDifferences, Codes(verified));
            Assert.Contains(verified.Differences, difference => difference.Code == "MEMBERSHIP_REVOKED");
            db.Ado.ExecuteCommand("UPDATE role_entity SET is_application_administrator=true WHERE id=@id", new SugarParameter("@id", mailRole));
            Assert.Contains(migration.Verify(db, context).Differences, difference => difference.Code == "TEMPLATE_SCOPE_CHANGED" && difference.Blocking);
            db.Ado.ExecuteCommand("UPDATE role_entity SET is_application_administrator=false WHERE id=@id", new SugarParameter("@id", mailRole));
            db.Insertable(new RoleMenuEntity { Id = 881, RoleId = mailRole, MenuId = 12 }).ExecuteCommand();
            Assert.Contains(migration.Verify(db, context).Differences, difference => difference.Code == "ACTION_SET_CHANGED" && difference.Blocking);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformRoleSeedRefill_IsAuditedButNotBlocking_AndShrunkPlatformActionsStillBlock(bool postgres)
    {
        using (var fixture = Create(postgres))
        {
            fixture.Prepare();
            var db = fixture.Db;
            var migration = new OwnershipGrantMigration();
            var context = new OwnershipMigrationContext(501);
            db.Ado.BeginTran();
            try
            {
                db.CodeFirst.InitTables(typeof(ApplicationEntity));
                migration.Apply(db, context);
                db.Insertable(new ApplicationEntity { Id = 501, Name = "迁移应用", Code = "migrated-501", IsEnabled = true }).ExecuteCommand();
                db.Ado.CommitTran();
            }
            catch { db.Ado.RollbackTran(); throw; }
            var authorization = new GameFrameX.Core.Service.Application.ApplicationAuthorizationService(db);
            Assert.Equal(new long[] { 501 }, await authorization.GetAccessibleApplicationIdsAsync(101));
            Assert.Equal(new long[] { 501 }, await authorization.GetAccessibleApplicationIdsAsync(102));

            // 宿主启动的内置管理员种子会按种子目录给平台角色补授菜单：迁移核对只报告，不阻断。
            db.Insertable(new RoleMenuEntity { Id = 9901, RoleId = 201, MenuId = 12 }).ExecuteCommand();
            var expanded = migration.Verify(db, context);
            Assert.False(expanded.HasBlockingDifferences, Codes(expanded));
            Assert.Contains(expanded.Differences, difference => difference.Code == "PLATFORM_ACTION_SET_EXPANDED" && !difference.Blocking);

            // 平台角色重新持有应用动作绑定不授予应用访问：成员撤销后应用对该账号不可见，其他成员不受影响。
            db.Ado.ExecuteCommand("DELETE FROM application_member_entity WHERE application_id=501 AND user_id=101");
            Assert.Empty(await authorization.GetAccessibleApplicationIdsAsync(101));
            Assert.Empty(await authorization.GetMemberRolesAsync(101, 501));
            Assert.Equal(new long[] { 501 }, await authorization.GetAccessibleApplicationIdsAsync(102));

            // 迁移授予的平台动作被移除仍属阻断差异：存量账号必须保留已确认的访问范围。
            db.Ado.ExecuteCommand("DELETE FROM role_menu_entity WHERE role_id=201 AND menu_id=31");
            var shrunk = migration.Verify(db, context);
            Assert.Contains(shrunk.Differences, difference => difference.Code == "PLATFORM_ACTION_SET_SHRUNK" && difference.Blocking);
            Assert.True(shrunk.HasBlockingDifferences);
        }
    }

    [SkippableFact]
    public void UnknownBoundAction_BlocksInspectAndApply_WithoutChangingBaseline()
    {
        using (var fixture = Create())
        {
            fixture.Db.Ado.ExecuteCommand("UPDATE global_api_endpoint_entity SET route_path='api/custom/unsafe' WHERE id=411");
            var migration = new OwnershipGrantMigration();
            var context = new OwnershipMigrationContext(501);
            var inspected = migration.Inspect(fixture.Db, context);
            Assert.Contains(inspected.Differences, difference => difference.Code == "UNKNOWN_ACTION" && difference.Blocking);
            fixture.Prepare();
            Assert.Throws<InvalidOperationException>(() => migration.Apply(fixture.Db, context));
            Assert.Equal(new long[] { 10, 11, 30, 31 }, MenuIds(fixture.Db, 201));
            Assert.False(fixture.Db.DbMaintenance.IsAnyTable("system_ownership_grant_migration_entity", false));
        }
    }

    [SkippableFact]
    public void CallerRollback_RemovesEveryGrantAndReceipt_AndAllowsSafeRetry()
    {
        using (var fixture = Create())
        {
            fixture.Prepare();
            var db = fixture.Db;
            var migration = new OwnershipGrantMigration();
            var context = new OwnershipMigrationContext(501);
            db.Ado.BeginTran();
            migration.Apply(db, context);
            Assert.True(db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=501") > 0);
            db.Ado.RollbackTran();
            Assert.Equal(0, db.Ado.GetInt("SELECT count(*) FROM application_member_entity WHERE application_id=501"));
            Assert.False(db.DbMaintenance.IsAnyTable("system_ownership_grant_migration_entity", false));
            Assert.Equal(new long[] { 10, 11, 30, 31 }, MenuIds(db, 201));
            migration.Apply(db, context);
            Assert.False(migration.Verify(db, context).HasBlockingDifferences);
        }
    }

    private static long[] MenuIds(ISqlSugarClient db, long role) => db.Ado.SqlQuery<long>("SELECT menu_id FROM role_menu_entity WHERE role_id=@role ORDER BY menu_id", new SugarParameter("@role", role)).ToArray();
    private static string Codes(OwnershipMigrationResult result) => string.Join(",", result.Differences.Where(item => item.Blocking).Select(item => item.Code + ":" + item.Key));
    private static Fixture Create(bool postgres = true)
    {
        if (!postgres) { return new Fixture(null); }
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var reason), reason);
        return new Fixture(database!);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly PostgresTestDatabase? _postgres;
        public SqlSugarClient Db { get; }
        public Fixture(PostgresTestDatabase? postgres)
        {
            _postgres = postgres;
            Db = postgres is not null ? new SqlSugarClient(postgres.BuildDbConfig("main", false))
                : OwnershipMigrationDatabaseGate.Open(new ConnectionConfig { ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = "Data Source=:memory:" });
            Db.CurrentConnectionConfig.MoreSettings.IsAutoRemoveDataCache = false;
            Db.CodeFirst.InitTables(typeof(RoleEntity), typeof(RoleMenuEntity), typeof(ApplicationMemberEntity));
            Db.Ado.ExecuteCommand(@"
CREATE TABLE user_entity(id bigint PRIMARY KEY,is_enabled boolean,is_deleted boolean);
CREATE TABLE system_user_entity(id bigint PRIMARY KEY,is_enabled boolean,is_deleted boolean);
CREATE TABLE game_user_entity(id bigint PRIMARY KEY);
INSERT INTO user_entity VALUES(101,true,false),(102,true,false),(103,true,false);
INSERT INTO system_user_entity VALUES(901,true,false);
INSERT INTO game_user_entity VALUES(701),(702);
CREATE TABLE user_role_entity(user_id bigint,role_id bigint);
INSERT INTO user_role_entity VALUES(101,201),(102,202),(901,201);
CREATE TABLE global_menu_entity(id bigint PRIMARY KEY,pid bigint,type integer,key text,is_enabled boolean,is_deleted boolean,super_admin_only boolean);
INSERT INTO global_menu_entity VALUES
(10,0,2,'route:gameOrder',true,false,false),
(11,10,3,'gameOrder:page',true,false,false),
(12,10,3,'gameOrder:send',true,false,false),
(13,10,3,'permission:auto:gameorder:send',true,false,false),
(14,10,3,'permission:auto:gameorder:detail',true,false,false),
(15,10,3,'gameOrderFulfillment:export',true,false,false),
(20,0,2,'route:gameMail',true,false,false),
(21,20,3,'gameMail:send',true,false,false),
(30,0,2,'route:user',true,false,false),
(31,30,3,'user:page',true,false,false);
CREATE TABLE global_api_endpoint_entity(id bigint PRIMARY KEY,http_method text,route_path text,is_enabled boolean,is_orphan boolean,is_public boolean,is_authenticated_only boolean);
INSERT INTO global_api_endpoint_entity VALUES
(411,'POST','api/gameorder/page',true,false,false,false),
(412,'POST','api/gameorder/send',true,false,false,false),
(414,'GET','api/gameorder/detail',true,false,false,false),
(415,'POST','api/gameorderfulfillment/export',true,false,false,false),
(421,'POST','api/gamemail/send',true,false,false,false),
(431,'POST','api/user/page',true,false,false,false);
CREATE TABLE global_menu_endpoint_entity(menu_id bigint,endpoint_id bigint);
INSERT INTO global_menu_endpoint_entity VALUES(11,411),(12,412),(13,412),(14,414),(15,415),(21,421),(31,431);");
            Db.Insertable(new RoleEntity { Id = 201, Name = "reader", Code = "reader", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
            Db.Insertable(new RoleEntity { Id = 202, Name = "mail", Code = "mail", IsEnabled = true, IsDeleted = false }).ExecuteCommand();
            Db.Insertable(new RoleEntity { Id = 299, Name = "other", Code = "other", Usage = GameFrameX.Entity.Enum.RoleUsageEnum.ApplicationTemplate, IsEnabled = true, IsDeleted = false }).ExecuteCommand();
            foreach (var roleId in new[] { 201L, 202L })
            {
                var menuIds = roleId == 201 ? new[] { 10L, 11L, 30L, 31L } : new[] { 20L, 21L };
                foreach (var menuId in menuIds)
                    { Db.Insertable(new RoleMenuEntity { Id = 1000 + roleId + menuId, RoleId = roleId, MenuId = menuId }).ExecuteCommand(); }
            }
            // 真实旧结构没有用途列；其他应用的现有模板在兼容阶段恢复其显式用途。
            Db.Ado.ExecuteCommand("ALTER TABLE role_entity DROP COLUMN usage; ALTER TABLE role_entity DROP COLUMN is_application_administrator;");
        }
        public void Prepare()
        {
            Db.Ado.ExecuteCommand("ALTER TABLE role_entity ADD COLUMN usage integer; ALTER TABLE role_entity ADD COLUMN is_application_administrator boolean; UPDATE role_entity SET usage=1 WHERE id=299;");
            Db.Insertable(new ApplicationMemberEntity { Id = 9099, ApplicationId = 999, UserId = 101, RoleId = 299 }).ExecuteCommand();
        }
        public void Dispose() { Db.Dispose(); _postgres?.Dispose(); }
    }
}
