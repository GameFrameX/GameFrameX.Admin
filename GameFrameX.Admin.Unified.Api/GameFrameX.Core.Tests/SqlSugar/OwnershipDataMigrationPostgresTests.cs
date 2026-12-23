using System.Diagnostics;
using GameFrameX.Application.OwnershipMigration.Data;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Job;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Entity.Business.Game;
using SqlSugar;
using GameFrameX.Entity.System;
using Xunit;

namespace GameFrameX.Core.Tests.SqlSugar;

public sealed class OwnershipDataMigrationPostgresTests
{
    private static readonly OwnershipMigrationContext Target = new(915001);

    [SkippableFact]
    public void LegacySnapshot_InspectIsReadOnlyAndPreservesIdentityInventory()
    {
        var dump = Environment.GetEnvironmentVariable("GFX_OWNERSHIP_LEGACY_DUMP");
        var container = Environment.GetEnvironmentVariable("GFX_OWNERSHIP_PG_CONTAINER");
        Skip.If(string.IsNullOrEmpty(dump) || string.IsNullOrEmpty(container), "Explicit isolated legacy snapshot required.");
        using (var database = Database())
        {
            var username = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString).Username!;
            var start = new ProcessStartInfo("docker") { RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            foreach (var argument in new[] { "exec", "-i", container!, "pg_restore", "-U", username, "--no-owner", "--no-privileges", "-d", database.DatabaseName }) { start.ArgumentList.Add(argument); }
            using (var process = Process.Start(start)!)
            {
                using (var input = File.OpenRead(dump!)) { input.CopyTo(process.StandardInput.BaseStream); }
                process.StandardInput.Close();
                process.StandardError.ReadToEnd();
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                Assert.Equal(0, process.ExitCode);
                using (var db = Client(database))
                {
                    var migration = new OwnershipDataMigration();
                    var before = Snapshot(db);
                    var result = migration.Inspect(db, Target);
                    Assert.Equal(before, Snapshot(db));
                    Assert.Equal(102, result.Counts.Count);
                    Assert.Contains(result.Counts, count => count.Table == "game_area_entity" && count.Before >= 2);
                    Assert.Contains(result.Counts, count => count.Table == "game_app_package_entity" && count.Before >= 2);
                    Assert.DoesNotContain(result.Differences, difference => difference.Blocking);
                    Assert.False(db.DbMaintenance.IsAnyTable("system_ownership_review_entity", false));
                    db.Ado.BeginTran();
                    try
                    {
                        new OwnershipMigrationSchema().Prepare(db);
                        migration.Apply(db, Target);
                        migration.Apply(db, Target);
                        var verified = migration.Verify(db, Target);
                        Assert.False(verified.HasBlockingDifferences, string.Join(";", verified.Differences.Where(d => d.Blocking).Select(d => d.Table + "/" + d.Key + "/" + d.Code)));
                        foreach (var count in result.Counts)
                            { Assert.Equal(count.Before, Scalar(db, "SELECT COUNT(*) FROM \"" + count.Table + "\"")); }
                        Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity WHERE application_id=915001 AND user_id=915301"));
                        Assert.Equal(0L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity WHERE user_id=915302"));
                    }
                    finally { db.Ado.RollbackTran(); }
                    Assert.Equal(before, Snapshot(db));
                }
            }
        }
    }

    [SkippableFact]
    public void MultiAreaPackageParentsOrdersMail_ApplyTwiceAndRollbackPreserveRows()
    {
        using (var database = Database())
        {
            using (var db = Client(database))
            {
                Seed(db);
                var migration = new OwnershipDataMigration();
                var before = Snapshot(db);
                Assert.False(migration.Inspect(db, Target).HasBlockingDifferences);
                Assert.Equal(before, Snapshot(db));
                db.Ado.BeginTran();
                migration.Apply(db, Target);
                Assert.False(migration.Verify(db, Target).HasBlockingDifferences);
                db.Ado.RollbackTran();
                Assert.Equal(0L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity"));
                Assert.Equal(2L, Scalar(db, "SELECT COUNT(*) FROM game_area_entity WHERE application_id IS NULL"));
                db.Ado.BeginTran();
                migration.Apply(db, Target);
                migration.Apply(db, Target);
                Assert.False(migration.Verify(db, Target).HasBlockingDifferences);
                db.Ado.CommitTran();
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity WHERE user_id=301 AND application_id=915001"));
                Assert.Equal(0L, Scalar(db, "SELECT COUNT(*) FROM game_app_player_profile_entity WHERE user_id=302"));
                Assert.Equal(2L, Scalar(db, "SELECT COUNT(*) FROM game_area_entity WHERE id IN (201,202) AND server_id IN (1001,1002) AND application_id=915001"));
                Assert.Equal(2L, Scalar(db, "SELECT COUNT(*) FROM game_app_package_entity WHERE id IN (101,102) AND application_id=915001"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM game_order_fulfillment_entity WHERE order_id=501 AND application_id=915001"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM system_ownership_review_entity WHERE table_name='system_log_operation_entity' AND record_key='801'"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM system_log_operation_entity WHERE id=801 AND event_scope='Unknown'"));
            }
        }
    }

    [SkippableFact]
    public void VerifyAfterCompletion_AcceptsScopedRuntimeAuditsAndKeepsHistoricalRowsIsolated()
    {
        using (var database = Database())
        {
            using (var db = Client(database))
            {
                Seed(db);
                db.Ado.ExecuteCommand("CREATE TABLE application_entity(id bigint PRIMARY KEY); INSERT INTO application_entity VALUES(915001); CREATE TABLE log_operation_entity(id bigint PRIMARY KEY, event_scope text, application_id bigint, source_module text)");
                var migration = new OwnershipDataMigration();
                migration.Apply(db, Target);
                db.Ado.ExecuteCommand("INSERT INTO system_log_operation_entity VALUES(802,'Global'); INSERT INTO log_operation_entity VALUES(803,'Application',915001,'applicationMember')");
                var beforeCompletion = migration.Verify(db, Target);
                Assert.Equal(2, beforeCompletion.Differences.Count(d => d.Blocking && d.Code == "UnprovenAuditAttribution"));
                OwnershipMigrationDatabaseGate.MarkCompleted(db, Target.ApplicationId, "isolated-backup");
                Assert.False(migration.Verify(db, Target).HasBlockingDifferences);
                db.Ado.ExecuteCommand("UPDATE system_log_operation_entity SET event_scope='Global' WHERE id=801; INSERT INTO log_operation_entity VALUES(804,'Application',915001,NULL),(805,'Application',999999,'applicationMember'),(806,'Global',NULL,NULL)");
                var rejected = migration.Verify(db, Target).Differences.Where(d => d.Blocking && d.Code == "UnprovenAuditAttribution");
                Assert.Equal(new[] { "801", "804", "805", "806" }, rejected.Select(d => d.Key).Order().ToArray());
            }
        }
    }

    [SkippableFact]
    public void SharedIdentityOnlyAndAccountPayment_AreBlockingAndNeverCreateProfiles()
    {
        using (var database = Database())
        {
            using (var db = Client(database))
            {
                Seed(db);
                db.Ado.ExecuteCommand("CREATE TABLE game_user_archive_entity(id bigint PRIMARY KEY,user_id bigint,application_id bigint); INSERT INTO game_user_archive_entity VALUES(901,301,NULL); INSERT INTO game_order_entity VALUES(502,0,'301','301',NULL)");
                var migration = new OwnershipDataMigration();
                var before = Snapshot(db);
                var result = migration.Inspect(db, Target);
                Assert.Contains(result.Differences, d => d.Table == "game_user_archive_entity" && d.Key == "901" && d.Code == "SharedIdentityOnly" && d.Blocking);
                Assert.Contains(result.Differences, d => d.Table == "game_order_entity" && d.Key == "502" && d.Code == "UnprovenOrderSource" && d.Blocking);
                Assert.Throws<InvalidOperationException>(() => migration.Apply(db, Target));
                Assert.Equal(before, Snapshot(db));
            }
        }
    }

    [SkippableFact]
    public void ConflictingOwnershipAndDanglingParents_AreNotOverwritten()
    {
        using (var database = Database())
        {
            using (var db = Client(database))
            {
                Seed(db);
                db.Ado.ExecuteCommand("UPDATE game_app_package_entity SET application_id=999 WHERE id=102; UPDATE game_mail_entity SET area_id=999 WHERE id=601");
                var migration = new OwnershipDataMigration();
                var result = migration.Inspect(db, Target);
                Assert.Contains(result.Differences, d => d.Table == "game_app_package_entity" && d.Key == "102" && d.Code == "ConflictingApplication");
                Assert.Contains(result.Differences, d => d.Table == "game_mail_entity" && d.Key == "601" && d.Code == "DanglingReference");
                Assert.Throws<InvalidOperationException>(() => migration.Apply(db, Target));
                Assert.Equal(999L, Scalar(db, "SELECT application_id FROM game_app_package_entity WHERE id=102"));
            }
        }
    }

    [SkippableFact]
    public void CyclicPackageAndMismatchedFulfillmentAndMailRecipient_AreBlocking()
    {
        using (var database = Database())
        {
            using (var db = Client(database))
            {
                Seed(db);
                db.Ado.ExecuteCommand("UPDATE game_app_package_entity SET parent_package_id=102 WHERE id=101; UPDATE game_order_fulfillment_entity SET area_id=202,player_id='402' WHERE id=511; UPDATE game_mail_entity SET player_id_list_json='[402]' WHERE id=601");
                var result = new OwnershipDataMigration().Inspect(db, Target);
                Assert.Contains(result.Differences, d => d.Table == "game_app_package_entity" && d.Code == "PackageCycle");
                Assert.Contains(result.Differences, d => d.Table == "game_order_fulfillment_entity" && d.Code == "FulfillmentIdentityMismatch");
                Assert.Contains(result.Differences, d => d.Table == "game_mail_entity" && d.Code == "RoleAreaMismatch");
            }
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaticScannersAndApplicationExecutor_ApplyTwiceAndRollbackPreserveScopes(bool postgres)
    {
        using (var database = postgres ? Database() : null)
        {
            using (var db = JobDatabase(database))
            {
                SeedJobs(db);
                db.Ado.ExecuteCommand("CREATE TABLE system_ownership_grant_migration_entity(id bigint PRIMARY KEY)");
                var migration = new OwnershipDataMigration();
                Assert.False(migration.Inspect(db, Target).HasBlockingDifferences);
                var before = JobSnapshot(db);
                db.Ado.BeginTran();
                migration.Apply(db, Target);
                Assert.False(migration.Verify(db, Target).HasBlockingDifferences);
                db.Ado.RollbackTran();
                Assert.Equal(before, JobSnapshot(db));
                migration.Apply(db, Target);
                migration.Apply(db, Target);
                Assert.False(migration.Verify(db, Target).HasBlockingDifferences);
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM system_job_detail_entity WHERE job_id='job_http' AND job_scope='Platform' AND application_id IS NULL"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM system_job_detail_entity WHERE job_id='GameMailDeliveryJob' AND job_scope='Application' AND application_id=915001"));
                Assert.Equal(2L, Scalar(db, "SELECT COUNT(*) FROM system_job_detail_entity WHERE job_id IN ('job_homeOnlineSample','job_gameTimeJobDispatch') AND job_scope='Platform' AND application_id IS NULL"));
                Assert.Equal(2L, Scalar(db, "SELECT COUNT(*) FROM system_job_trigger_entity t JOIN system_job_detail_entity j ON j.job_id=t.job_id WHERE j.job_scope='Platform' AND j.application_id IS NULL"));
                Assert.Equal(1L, Scalar(db, "SELECT COUNT(*) FROM game_time_job_entity WHERE application_id=915001 AND name='GameMailDeliveryJob'"));
                db.Ado.ExecuteCommand("UPDATE system_job_detail_entity SET job_scope='Platform',application_id=NULL WHERE job_id='GameMailDeliveryJob'");
                Assert.Contains(migration.Verify(db, Target).Differences, d => d.Code == "JobScopeNotApplied" && d.Blocking);
            }
        }
    }

    public static IEnumerable<object[]> UnprovenJobs()
    {
        var mutations = new[]
        {
            "UPDATE system_job_detail_entity SET create_type=2 WHERE job_id='job_http'",
            "UPDATE system_job_detail_entity SET create_type=1,script_code='dynamic' WHERE job_id='GameMailDeliveryJob'",
            "UPDATE system_job_detail_entity SET job_type='Other.Job' WHERE job_id='job_http'",
            "UPDATE system_job_detail_entity SET assembly_name='Other.Assembly' WHERE job_id='GameMailDeliveryJob'",
            "UPDATE system_job_detail_entity SET properties='{\"HttpUrl\":\"https://invalid.test\"}' WHERE job_id='job_http'",
            "UPDATE system_job_detail_entity SET properties='invalid' WHERE job_id='job_http'",
            "INSERT INTO system_job_trigger_entity VALUES(1,'job_http')",
            "INSERT INTO system_job_trigger_entity VALUES(1,'GameMailDeliveryJob')",
            "UPDATE system_job_detail_entity SET properties='{\"MailId\":12}' WHERE job_id='GameMailDeliveryJob'",
            "UPDATE system_job_detail_entity SET create_type=1,script_code='dynamic' WHERE job_id='job_homeOnlineSample'",
            "UPDATE system_job_detail_entity SET job_type='GameFrameX.Core.Job.HttpJob',assembly_name='GameFrameX.Core' WHERE job_id='job_gameTimeJobDispatch'",
            "UPDATE system_job_detail_entity SET assembly_name='Other.Assembly' WHERE job_id='job_homeOnlineSample'",
        };
        foreach (var postgres in new[] { false, true })
            { foreach (var mutation in mutations) { yield return new object[] { postgres, mutation }; } }
    }

    [SkippableTheory]
    [MemberData(nameof(UnprovenJobs))]
    public void SameNameDynamicOrConfiguredJob_IsBlockedBeforeAttribution(bool postgres, string mutation)
    {
        using (var database = postgres ? Database() : null)
        {
            using (var db = JobDatabase(database))
            {
                SeedJobs(db);
                db.Ado.ExecuteCommand(mutation);
                var migration = new OwnershipDataMigration();
                Assert.Contains(migration.Inspect(db, Target).Differences, d => d.Table == "system_job_detail_entity" && d.Code == "UnknownJobScope" && d.Blocking);
                Assert.Throws<InvalidOperationException>(() => migration.Apply(db, Target));
                Assert.Equal(4L, Scalar(db, "SELECT COUNT(*) FROM system_job_detail_entity WHERE application_id IS NULL AND job_scope='Unknown'"));
                Assert.False(db.DbMaintenance.IsAnyTable("system_ownership_review_entity", false));
            }
        }
    }

    public static IEnumerable<object[]> ConflictingJobs()
    {
        var mutations = new Dictionary<string, string>
        {
            ["UPDATE system_job_detail_entity SET job_scope='Application',application_id=915001 WHERE job_id='job_http'"] = "ConflictingJobScope",
            ["UPDATE system_job_detail_entity SET job_scope='Platform' WHERE job_id='GameMailDeliveryJob'"] = "ConflictingJobScope",
            ["UPDATE system_job_detail_entity SET job_id='job_http' WHERE job_id='GameMailDeliveryJob'"] = "DuplicateJobIdentity",
            ["UPDATE system_job_detail_entity SET job_scope='Application',application_id=915001 WHERE job_id='job_homeOnlineSample'"] = "ConflictingJobScope",
            ["UPDATE system_job_detail_entity SET application_id=915001 WHERE job_id='job_gameTimeJobDispatch'"] = "ConflictingJobScope",
            ["UPDATE system_job_detail_entity SET application_id=915002 WHERE job_id='GameMailDeliveryJob'"] = "ConflictingApplication",
            ["INSERT INTO system_job_trigger_entity VALUES(1,'missing-job')"] = "DanglingReference",
        };
        foreach (var postgres in new[] { false, true })
            { foreach (var mutation in mutations) { yield return new object[] { postgres, mutation.Key, mutation.Value }; } }
    }

    [SkippableTheory]
    [MemberData(nameof(ConflictingJobs))]
    public void ExistingDifferentScopeAndDuplicateJobIdentity_AreNotOverwritten(bool postgres, string mutation, string code)
    {
        using (var database = postgres ? Database() : null)
        {
            using (var db = JobDatabase(database))
            {
                SeedJobs(db);
                db.Ado.ExecuteCommand(mutation);
                var before = JobSnapshot(db);
                var migration = new OwnershipDataMigration();
                Assert.Contains(migration.Inspect(db, Target).Differences, d => d.Code == code && d.Blocking);
                Assert.Throws<InvalidOperationException>(() => migration.Apply(db, Target));
                Assert.Equal(before, JobSnapshot(db));
            }
        }
    }

    private static void SeedJobs(ISqlSugarClient db)
    {
        db.CodeFirst.InitTables<SystemJobDetailEntity>();
        db.Ado.ExecuteCommand("CREATE TABLE system_job_trigger_entity(id bigint PRIMARY KEY,job_id text)");
        long id = 100;
        foreach (var builder in new[] { typeof(HttpJob), typeof(GameMailDeliveryJob), typeof(GameHomeOnlineSampleJob), typeof(GameTimeJobDispatchJob) }.ScanToBuilders())
        {
            var detail = builder.GetJobBuilder().Detail;
            db.Insertable(new SystemJobDetailEntity { Id = id++, JobId = detail.JobId!, JobType = detail.JobType, AssemblyName = detail.AssemblyName }).ExecuteCommand();
            foreach (var trigger in builder.GetEnumerable())
                { db.Ado.ExecuteCommand("INSERT INTO system_job_trigger_entity VALUES(@id,@job)", new { id = id++, job = detail.JobId }); }
        }
        db.Ado.ExecuteCommand("CREATE TABLE game_time_job_entity(id bigint PRIMARY KEY,name text,application_id bigint); INSERT INTO game_time_job_entity VALUES(1,'GameMailDeliveryJob',NULL)");
    }

    private static SqlSugarClient JobDatabase(PostgresTestDatabase? database)
    {
        return database is not null ? Client(database) : OwnershipMigrationDatabaseGate.Open(new ConnectionConfig
        {
            ConfigId = "main", DbType = DbType.Sqlite, ConnectionString = "Data Source=:memory:", IsAutoCloseConnection = false,
        });
    }

    private static string JobSnapshot(ISqlSugarClient db) => global::System.Text.Json.JsonSerializer.Serialize(
        db.Ado.GetDataTable("SELECT * FROM system_job_detail_entity ORDER BY id").Rows.Cast<global::System.Data.DataRow>().Select(row => row.ItemArray));

    private static PostgresTestDatabase Database()
    {
        var available = PostgresTestDatabase.TryCreate(out var database, out var reason);
        Skip.IfNot(available, reason);
        return database!;
    }

    private static SqlSugarClient Client(PostgresTestDatabase database) => OwnershipMigrationDatabaseGate.Open(database.BuildDbConfig("main", false));
    private static long Scalar(ISqlSugarClient db, string sql) => Convert.ToInt64(db.Ado.GetScalar(sql));
    private static string Snapshot(ISqlSugarClient db) => string.Join(";", db.DbMaintenance.GetTableInfoList(false).OrderBy(table => table.Name).Select(table => table.Name + ":" + Scalar(db, "SELECT COUNT(*) FROM \"" + table.Name + "\"")));

    private static void Seed(ISqlSugarClient db)
    {
        db.Ado.ExecuteCommand(@"
CREATE TABLE game_app_package_entity(id bigint PRIMARY KEY,parent_package_id bigint,package_name text,application_id bigint);
INSERT INTO game_app_package_entity VALUES(101,NULL,'source.main',NULL),(102,101,'source.child',NULL);
CREATE TABLE game_area_entity(id bigint PRIMARY KEY,server_id bigint,package_id bigint,application_id bigint);
INSERT INTO game_area_entity VALUES(201,1001,101,NULL),(202,1002,102,NULL);
CREATE TABLE game_user_entity(id bigint PRIMARY KEY); INSERT INTO game_user_entity VALUES(301),(302);
CREATE TABLE game_role_entity(id bigint PRIMARY KEY,user_id bigint,area_id bigint);
INSERT INTO game_role_entity VALUES(401,301,201),(402,301,202);
CREATE TABLE game_order_entity(id bigint PRIMARY KEY,area_id bigint,player_id text,account_id text,application_id bigint);
INSERT INTO game_order_entity VALUES(501,201,'401','301',NULL);
CREATE TABLE game_order_fulfillment_entity(id bigint PRIMARY KEY,order_id bigint,area_id bigint,player_id text,account_id text,application_id bigint);
INSERT INTO game_order_fulfillment_entity VALUES(511,501,201,'401','301',NULL);
CREATE TABLE game_mail_template_category_entity(id bigint PRIMARY KEY,application_id bigint);
INSERT INTO game_mail_template_category_entity VALUES(611,NULL);
CREATE TABLE game_mail_template_entity(id bigint PRIMARY KEY,category_id bigint,application_id bigint);
INSERT INTO game_mail_template_entity VALUES(612,611,NULL);
CREATE TABLE game_mail_campaign_entity(id bigint PRIMARY KEY,area_id bigint,template_id bigint,server_ids_json text,application_id bigint);
INSERT INTO game_mail_campaign_entity VALUES(613,201,612,'[1001,1002]',NULL);
CREATE TABLE game_mail_entity(id bigint PRIMARY KEY,area_id bigint,player_id_list_json text,application_id bigint);
INSERT INTO game_mail_entity VALUES(601,201,'[]',NULL);
CREATE TABLE game_area_merge_plan_entity(id bigint PRIMARY KEY,target_server_id bigint,source_server_ids text);
INSERT INTO game_area_merge_plan_entity VALUES(701,1002,'1001');
CREATE TABLE game_app_asset_package_entity(id bigint PRIMARY KEY,name text,application_id bigint);
INSERT INTO game_app_asset_package_entity VALUES(711,'bundle-one',NULL);
CREATE TABLE game_app_asset_package_version_entity(id bigint PRIMARY KEY,asset_package_name text,package text,application_id bigint);
INSERT INTO game_app_asset_package_version_entity VALUES(712,'bundle-one','source.child',NULL);
CREATE TABLE game_app_asset_package_version_history_entity(id bigint PRIMARY KEY,version_id bigint);
INSERT INTO game_app_asset_package_version_history_entity VALUES(713,712);
CREATE TABLE system_log_operation_entity(id bigint PRIMARY KEY,event_scope text);
INSERT INTO system_log_operation_entity VALUES(801,NULL);");
        db.CodeFirst.InitTables<GameAppPlayerProfileEntity>();
    }
}
