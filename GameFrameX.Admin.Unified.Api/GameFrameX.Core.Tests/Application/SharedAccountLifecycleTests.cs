using System.Text.Json;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Log;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 共享后台账号删除的事务一致性、并发串行化与分域留痕（C409-R05）。SQLite 覆盖功能与原子性，真实 PostgreSQL 覆盖行版本条件确认下的跨会话竞争。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class SharedAccountLifecycleTests
{
    /// <summary>
    /// 删除共享账号：同事务软删账号、清平台角色、作废全部应用授权，并分别留下一条最小全局事件与逐应用撤权记录。
    /// </summary>
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_RevokesEverythingInOneTransaction_AndLeavesDomainSeparatedAudit(bool postgres)
    {
        using (var database = postgres ? IdentityLifecycleDatabase.TryCreatePostgres() : IdentityLifecycleDatabase.CreateSqlite())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var session = database!.OpenSession())
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);
                var seeded = await SeedSharedAccountAsync(session);

                await session.Users.DeleteUserAsync(new DeleteUserRequest { Id = seeded.UserId, });

                Assert.False(await session.LiveUserExistsAsync(seeded.UserId));
                Assert.True((await session.UserAsync(seeded.UserId))!.IsDeleted);
                Assert.Empty(await session.MembershipsAsync(seeded.UserId));
                Assert.Empty(await session.UserRoleBindingsAsync(seeded.UserId));
                Assert.Equal(new[] { seeded.SurvivorMembershipRole }, (await session.MembershipsAsync(seeded.SurvivorUserId)).Select(member => member.RoleId));

                var globalEvents = await session.GlobalAuditAsync(seeded.Account);
                var globalEvent = Assert.Single(globalEvents);
                Assert.Equal(IdentityLifecycleDatabase.SuperAdministrator, globalEvent.CreatedId);
                Assert.Equal("root", globalEvent.Account);
                using (var document = JsonDocument.Parse(globalEvent.Message!))
                {
                    Assert.Equal(SharedAccountAuditRecorder.AccountDeletedEvent, document.RootElement.GetProperty("event").GetString());
                    Assert.Equal(seeded.UserId, document.RootElement.GetProperty("userId").GetInt64());
                    Assert.Equal(new[] { "account", "event", "userId" }, document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name));
                }

                // 全局事件是最小的：不出现任何应用名称、角色或成员关系。
                Assert.DoesNotContain("ROMA", globalEvent.Message!, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("roleIds", globalEvent.Message!, StringComparison.Ordinal);

                var applicationEvents = await session.ApplicationAuditAsync(seeded.Account);
                Assert.Equal(2, applicationEvents.Count);
                var applicationA = Assert.Single(applicationEvents, log => log.ApplicationId == seeded.ApplicationA);
                var applicationB = Assert.Single(applicationEvents, log => log.ApplicationId == seeded.ApplicationB);
                Assert.Equal(new[] { seeded.TemplateA1, seeded.TemplateA2 }, ReadRoleIds(applicationA.Message!));
                Assert.Equal(new[] { seeded.TemplateB }, ReadRoleIds(applicationB.Message!));
                using (var document = JsonDocument.Parse(applicationA.Message!))
                {
                    Assert.Equal(new[] { "account", "event", "roleIds", "userId" }, document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name));
                    Assert.Equal(SharedAccountAuditRecorder.MembershipRevokedEvent, document.RootElement.GetProperty("event").GetString());
                    Assert.Equal(seeded.UserId, document.RootElement.GetProperty("userId").GetInt64());
                }
                Assert.Equal(IdentityLifecycleDatabase.SuperAdministrator, applicationA.CreatedId);

                // 每个应用的记录只含该应用内被作废的角色，不带出另一应用的角色。
                Assert.DoesNotContain(seeded.TemplateB.ToString(), applicationA.Message!, StringComparison.Ordinal);
                Assert.DoesNotContain(seeded.TemplateA1.ToString(), applicationB.Message!, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// 留痕写入失败时整体回滚：账号、平台角色与全部应用授权保持原状，不存在部分撤权。
    /// </summary>
    [SkippableTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Delete_WhenAuditWriteFails_RollsBackAccountRolesAndMemberships(bool postgres, bool applicationAudit)
    {
        using (var database = postgres ? IdentityLifecycleDatabase.TryCreatePostgres() : IdentityLifecycleDatabase.CreateSqlite())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var session = database!.OpenSession())
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);
                var seeded = await SeedSharedAccountAsync(session);
                // 分别在全局事件和逐应用事件写入时失败，证明较晚失败也回滚先前已写入的审计。
                var auditTable = applicationAudit ? session.Db.EntityMaintenance.GetTableName<LogOperationEntity>() : session.Db.EntityMaintenance.GetTableName<SystemLogOperationEntity>();
                await session.Db.Ado.ExecuteCommandAsync("DROP TABLE " + auditTable);

                await Assert.ThrowsAnyAsync<Exception>(() => session.Users.DeleteUserAsync(new DeleteUserRequest { Id = seeded.UserId, }));

                Assert.True(await session.LiveUserExistsAsync(seeded.UserId));
                Assert.Equal(3, (await session.MembershipsAsync(seeded.UserId)).Count);
                Assert.Equal(new[] { seeded.PlatformRole }, await session.UserRoleBindingsAsync(seeded.UserId));
                if (applicationAudit)
                {
                    Assert.Empty(await session.GlobalAuditAsync(seeded.Account));
                }
                else
                {
                    Assert.Empty(await session.ApplicationAuditAsync(seeded.Account));
                }
            }
        }
    }

    /// <summary>
    /// 账号不存在、目标是超管或本人时拒绝删除，且不产生任何留痕。
    /// </summary>
    [Fact]
    public async Task Delete_RejectsMissingSuperAdministratorAndSelf_WithoutWritingAudit()
    {
        using (var database = IdentityLifecycleDatabase.CreateSqlite())
        {
            using (var session = database.OpenSession())
            {
                await session.SeedBusinessUserAsync(IdentityLifecycleDatabase.Operator, "operator");
                await session.SeedBusinessUserAsync(9100, "platform-root");
                await session.Db.Updateable<UserEntity>().SetColumns(user => user.AccountType == AccountTypeEnum.SuperAdmin).Where(user => user.Id == 9100).ExecuteCommandAsync();
                session.SignIn(IdentityLifecycleDatabase.Operator, "operator");

                var missing = await Assert.ThrowsAsync<BusinessException>(() => session.Users.DeleteUserAsync(new DeleteUserRequest { Id = 424242, }));
                var superAdministrator = await Assert.ThrowsAsync<BusinessException>(() => session.Users.DeleteUserAsync(new DeleteUserRequest { Id = 9100, }));
                var self = await Assert.ThrowsAsync<BusinessException>(() => session.Users.DeleteUserAsync(new DeleteUserRequest { Id = IdentityLifecycleDatabase.Operator, }));

                Assert.Equal(SystemUserErrorCode.AccountNotFound, missing.ErrorCode);
                Assert.Equal(SystemUserErrorCode.DeleteSuperAdminForbidden, superAdministrator.ErrorCode);
                Assert.Equal(SystemUserErrorCode.DeleteSelfForbidden, self.ErrorCode);
                Assert.Empty(await session.GlobalAuditAsync(SharedAccountAuditRecorder.AccountDeletedEvent));
                Assert.True(await session.LiveUserExistsAsync(9100));
                Assert.True(await session.LiveUserExistsAsync(IdentityLifecycleDatabase.Operator));
            }
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：两个会话并发删除同一账号，后提交者在版本条件确认处冲突，重试后复查到“已删除”，只有一个成功、只留一条全局事件。
    /// </summary>
    [SkippableFact]
    public async Task Delete_ConcurrentSessionsOnPostgreSQL_SucceedsOnce()
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL，跳过并发删除测试。");
            using (var first = database!.OpenSession())
            {
                using (var second = database.OpenSession())
                {
                    await SeedSharedAccountAsync(first);
                    first.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);
                    second.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                    var outcomes = await Task.WhenAll(
                        Task.Run(() => TryDeleteAsync(first, SharedAccount)),
                        Task.Run(() => TryDeleteAsync(second, SharedAccount)));

                    Assert.Equal(1, outcomes.Count(outcome => outcome));
                    Assert.False(await first.LiveUserExistsAsync(SharedAccount));
                    Assert.Empty(await first.MembershipsAsync(SharedAccount));
                    Assert.Single(await first.GlobalAuditAsync(SharedAccountName));
                }
            }
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：另一事务在事务内先推进账号主行版本并写入一条新授权（与成员授予提交前的版本确认一致），删除在版本条件确认处等待其提交；
    /// 提交后删除冲突重试，重新读取到的授权同样被作废并留痕。
    /// </summary>
    [SkippableFact]
    public async Task Delete_WaitsForAccountRowVersionAdvance_AndRevokesMembershipGrantedBeforeIt()
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL，跳过并发删除测试。");
            using (var holder = database!.OpenSession())
            {
                using (var deleter = database.OpenSession())
                {
                    var seeded = await SeedSharedAccountAsync(holder);
                    var lateApplication = await holder.SeedApplicationAsync("ROMA-LATE");
                    var lateTemplate = await holder.SeedRoleAsync("LATE_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                    deleter.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                    await holder.Db.Ado.BeginTranAsync();
                    var advanced = await holder.Db.Updateable<UserEntity>()
                                            .SetColumns(user => user.RowVersion == user.RowVersion + 1)
                                            .Where(user => user.Id == SharedAccount)
                                            .ExecuteCommandAsync();
                    Assert.Equal(1, advanced);

                    var deletion = Task.Run(() => deleter.Users.DeleteUserAsync(new DeleteUserRequest { Id = SharedAccount, }));
                    await holder.WaitForBlockedSessionAsync(deletion);
                    Assert.False(deletion.IsCompleted);
                    Assert.True(await holder.LiveUserExistsAsync(SharedAccount));

                    await holder.SeedMembershipAsync(lateApplication, SharedAccount, lateTemplate.Id);
                    await holder.Db.Ado.CommitTranAsync();
                    await deletion;

                    Assert.False(await deleter.LiveUserExistsAsync(SharedAccount));
                    Assert.Empty(await deleter.MembershipsAsync(SharedAccount));
                    var lateEvent = Assert.Single(await deleter.ApplicationAuditAsync(SharedAccountName), log => log.ApplicationId == lateApplication);
                    Assert.Equal(new[] { lateTemplate.Id }, ReadRoleIds(lateEvent.Message!));
                }
            }
        }
    }

    private const long SharedAccount = 777001;

    private const string SharedAccountName = "shared-target";

    private static async Task<bool> TryDeleteAsync(IdentityLifecycleSession session, long userId)
    {
        try
        {
            await session.Users.DeleteUserAsync(new DeleteUserRequest { Id = userId, });
            return true;
        }
        catch (BusinessException exception)
        {
            Assert.Equal(SystemUserErrorCode.AccountNotFound, exception.ErrorCode);
            return false;
        }
    }

    private static long[] ReadRoleIds(string message)
    {
        using (var document = JsonDocument.Parse(message))
        {
            return document.RootElement.GetProperty("roleIds").EnumerateArray().Select(item => item.GetInt64()).ToArray();
        }
    }

    /// <summary>
    /// 准备一个在 A、B 两个应用均有授权的共享账号，以及一个不应受影响的对照账号。
    /// </summary>
    private static async Task<SeededSharedAccount> SeedSharedAccountAsync(IdentityLifecycleSession session)
    {
        var platformRole = await session.SeedRoleAsync("PLATFORM_ROLE", RoleUsageEnum.Platform);
        var templateA1 = await session.SeedRoleAsync("TEMPLATE_A1", RoleUsageEnum.ApplicationTemplate);
        var templateA2 = await session.SeedRoleAsync("TEMPLATE_A2", RoleUsageEnum.ApplicationTemplate);
        var templateB = await session.SeedRoleAsync("TEMPLATE_B", RoleUsageEnum.ApplicationTemplate);
        var applicationA = await session.SeedApplicationAsync("ROMA-A");
        var applicationB = await session.SeedApplicationAsync("ROMA-B");
        await session.SeedBusinessUserAsync(SharedAccount, SharedAccountName);
        await session.SeedBusinessUserAsync(IdentityLifecycleDatabase.Target, "untouched-bystander");
        await session.Db.Insertable(new UserRoleEntity { Id = SnowFlakeIdHelper.Instance.NextId(), UserId = SharedAccount, RoleId = platformRole.Id, }).ExecuteCommandAsync();
        await session.SeedMembershipAsync(applicationA, SharedAccount, templateA1.Id);
        await session.SeedMembershipAsync(applicationA, SharedAccount, templateA2.Id);
        await session.SeedMembershipAsync(applicationB, SharedAccount, templateB.Id);
        await session.SeedMembershipAsync(applicationA, IdentityLifecycleDatabase.Target, templateA1.Id);

        return new SeededSharedAccount(platformRole.Id, templateA1.Id, templateA2.Id, templateB.Id, applicationA, applicationB, IdentityLifecycleDatabase.Target, templateA1.Id);
    }

    private sealed record SeededSharedAccount(long PlatformRole, long TemplateA1, long TemplateA2, long TemplateB, long ApplicationA, long ApplicationB, long SurvivorUserId, long SurvivorMembershipRole)
    {
        public long UserId => SharedAccount;

        public string Account => SharedAccountName;
    }
}
