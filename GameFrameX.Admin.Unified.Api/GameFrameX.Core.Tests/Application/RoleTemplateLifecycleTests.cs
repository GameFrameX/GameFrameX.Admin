using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.Application;

[Collection("MenuSeedCatalog")]
public sealed class RoleTemplateLifecycleTests
{
    [SkippableTheory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public async Task HeldAdministrator_RejectsMaintenanceAcrossApplications_ThenAllowsReplacement(bool postgres, int operation)
    {
        using (var database = postgres ? IdentityLifecycleDatabase.TryCreatePostgres() : IdentityLifecycleDatabase.CreateSqlite())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var session = database!.OpenSession())
            {
                session.SignIn(IdentityLifecycleDatabase.Operator, "operator");
                await session.SeedBusinessUserAsync(IdentityLifecycleDatabase.Operator, "operator");
                var first = await session.SeedApplicationAsync("FIRST");
                var second = await session.SeedApplicationAsync("SECOND");
                var original = await session.SeedRoleAsync("ORIGINAL", RoleUsageEnum.ApplicationTemplate, true);
                var replacement = await session.SeedRoleAsync("REPLACEMENT", RoleUsageEnum.ApplicationTemplate, true);
                await session.SeedMembershipAsync(first, IdentityLifecycleDatabase.Operator, original.Id);
                await session.SeedMembershipAsync(second, IdentityLifecycleDatabase.Operator, original.Id);
                var members = Members(session);

                // 第二个应用仍只有旧管理员：不能因第一个应用已有替代者就放行全局模板维护。
                await members.GrantAsync(Change(first, replacement.Id));
                await members.RevokeAsync(Change(first, original.Id));
                var error = await Assert.ThrowsAsync<BusinessException>(() => MaintainAsync(session, original, operation));
                Assert.Equal(30100009, Convert.ToInt32(error.ErrorCode));
                var unchanged = await LoadAsync(session, original.Id);
                Assert.True(unchanged.IsEnabled);
                Assert.True(unchanged.IsApplicationAdministrator);
                Assert.Equal(original.Name, unchanged.Name);
                Assert.Equal(original.RowVersion, unchanged.RowVersion);
                Assert.Single(await session.Db.Queryable<ApplicationMemberEntity>().Where(row => row.RoleId == original.Id).ToListAsync());
                await new ApplicationAuthorizationService(session.Db).RequireMemberRolesAsync(IdentityLifecycleDatabase.Operator, second);

                // 正常替换顺序：先补管理员，再撤销旧授权，最后维护已无人持有的模板。
                await members.GrantAsync(Change(second, replacement.Id));
                await members.RevokeAsync(Change(second, original.Id));
                await MaintainAsync(session, original, operation);
                var changed = await LoadAsync(session, original.Id);
                Assert.Equal(operation == 0, changed.IsEnabled);
                Assert.Equal(operation != 0, changed.IsApplicationAdministrator);
                foreach (var application in new[] { first, second })
                {
                    var roles = await new ApplicationAuthorizationService(session.Db).RequireMemberRolesAsync(IdentityLifecycleDatabase.Operator, application);
                    Assert.Contains(roles, role => role.RoleId == replacement.Id && role.IsApplicationAdministrator);
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryHeldTemplate_AndUnusedAdministrator_CanBeDisabled(bool postgres)
    {
        using (var database = postgres ? IdentityLifecycleDatabase.TryCreatePostgres() : IdentityLifecycleDatabase.CreateSqlite())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var session = database!.OpenSession())
            {
                var application = await session.SeedApplicationAsync("ORDINARY");
                var ordinary = await session.SeedRoleAsync("ORDINARY", RoleUsageEnum.ApplicationTemplate);
                var unused = await session.SeedRoleAsync("UNUSED", RoleUsageEnum.ApplicationTemplate, true);
                await session.SeedMembershipAsync(application, IdentityLifecycleDatabase.Operator, ordinary.Id);
                Assert.Equal(1, await session.Roles.SetStatusAsync(new RoleRequest { Id = ordinary.Id, IsEnabled = false }));
                await MaintainAsync(session, unused, 1);
                Assert.False((await LoadAsync(session, ordinary.Id)).IsEnabled);
                Assert.False((await LoadAsync(session, unused.Id)).IsEnabled);
                Assert.Equal(1, await session.Roles.SetStatusAsync(new RoleRequest { Id = unused.Id, IsEnabled = true }));
                await MaintainAsync(session, unused, 0);
                Assert.False((await LoadAsync(session, unused.Id)).IsApplicationAdministrator);
            }
        }
    }

    [SkippableTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task PostgreSQL_GrantFirst_MaintenanceWaitsAndRejects(int operation)
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var holder = database!.OpenSession())
            {
                using (var maintainer = database.OpenSession())
                {
                    holder.SignIn(IdentityLifecycleDatabase.Operator, "operator");
                    await holder.SeedBusinessUserAsync(IdentityLifecycleDatabase.Operator, "operator");
                    await holder.SeedBusinessUserAsync(IdentityLifecycleDatabase.Target, "target");
                    var application = await holder.SeedApplicationAsync("GRANT-FIRST");
                    var administrator = await holder.SeedRoleAsync("ADMIN", RoleUsageEnum.ApplicationTemplate, true);
                    var template = await holder.SeedRoleAsync("NEW-ADMIN", RoleUsageEnum.ApplicationTemplate, true);
                    await holder.SeedMembershipAsync(application, IdentityLifecycleDatabase.Operator, administrator.Id);
                    await holder.Db.Ado.BeginTranAsync();
                    await Members(holder).GrantAsync(new ApplicationMemberChangeRequest { ApplicationId = application, UserId = IdentityLifecycleDatabase.Target, RoleIds = new List<long> { template.Id } });
                    var maintenance = Task.Run(() => Record.ExceptionAsync(() => MaintainAsync(maintainer, template, operation)));
                    await holder.WaitForBlockedSessionAsync(maintenance);
                    await holder.Db.Ado.CommitTranAsync();
                    var error = Assert.IsType<BusinessException>(await maintenance.WaitAsync(TimeSpan.FromSeconds(20)));
                    Assert.Equal(30100009, Convert.ToInt32(error.ErrorCode));
                    var unchanged = await LoadAsync(maintainer, template.Id);
                    Assert.True(unchanged.IsEnabled);
                    Assert.True(unchanged.IsApplicationAdministrator);
                    Assert.Equal(template.Name, unchanged.Name);
                    Assert.Single(await maintainer.MembershipsAsync(IdentityLifecycleDatabase.Target));
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task PostgreSQL_MaintenanceFirst_GrantRechecksLockedTemplate(int operation)
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var holder = database!.OpenSession())
            {
                using (var grantor = database.OpenSession())
                {
                    grantor.SignIn(IdentityLifecycleDatabase.Operator, "operator");
                    await holder.SeedBusinessUserAsync(IdentityLifecycleDatabase.Operator, "operator");
                    await holder.SeedBusinessUserAsync(IdentityLifecycleDatabase.Target, "target");
                    var application = await holder.SeedApplicationAsync("MAINTENANCE-FIRST");
                    var administrator = await holder.SeedRoleAsync("ADMIN", RoleUsageEnum.ApplicationTemplate, true);
                    var template = await holder.SeedRoleAsync("NEW-ADMIN", RoleUsageEnum.ApplicationTemplate, true);
                    await holder.SeedMembershipAsync(application, IdentityLifecycleDatabase.Operator, administrator.Id);
                    Task<Exception?> grant = null!;
                    await new SqlSugarTransactionRunner(holder.Db).ExecuteAsync(async () =>
                    {
                        if (operation == 3)
                        {
                            await holder.Roles.DeleteRoleAsync(new DeleteRoleRequest { Id = template.Id });
                        }
                        else
                        {
                            await MaintainAsync(holder, template, operation);
                        }

                        grant = Task.Run(() => Record.ExceptionAsync(() => Members(grantor).GrantAsync(new ApplicationMemberChangeRequest
                        {
                            ApplicationId = application, UserId = IdentityLifecycleDatabase.Target, RoleIds = new List<long> { administrator.Id, template.Id }
                        })));
                        await holder.WaitForBlockedSessionAsync(grant);
                    });
                    Assert.IsType<BusinessException>(await grant.WaitAsync(TimeSpan.FromSeconds(20)));
                    Assert.Empty(await grantor.MembershipsAsync(IdentityLifecycleDatabase.Target));
                    Assert.Contains(await new ApplicationAuthorizationService(grantor.Db).RequireMemberRolesAsync(IdentityLifecycleDatabase.Operator, application), role => role.IsApplicationAdministrator);
                }
            }
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：撤销尚未提交时，维护按已提交的成员关系判定模板仍被持有而拒绝；撤销提交后重新维护即成功，且操作者的管理员身份由替代模板承接。
    /// 项目不使用数据库锁，维护与撤销不互相等待，由提交后的复查保证一致性。
    /// </summary>
    [SkippableTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task PostgreSQL_ConcurrentRevoke_MaintenanceRechecksAfterRevokeCommits(int operation)
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var revoker = database!.OpenSession())
            {
                using (var maintainer = database.OpenSession())
                {
                    revoker.SignIn(IdentityLifecycleDatabase.Operator, "operator");
                    await revoker.SeedBusinessUserAsync(IdentityLifecycleDatabase.Operator, "operator");
                    var application = await revoker.SeedApplicationAsync("REVOKE-FIRST");
                    var original = await revoker.SeedRoleAsync("ORIGINAL", RoleUsageEnum.ApplicationTemplate, true);
                    var replacement = await revoker.SeedRoleAsync("REPLACEMENT", RoleUsageEnum.ApplicationTemplate, true);
                    await revoker.SeedMembershipAsync(application, IdentityLifecycleDatabase.Operator, original.Id);
                    await revoker.SeedMembershipAsync(application, IdentityLifecycleDatabase.Operator, replacement.Id);
                    // 撤销尚未提交：维护按已提交的成员关系判定模板仍被持有而拒绝，不改动模板。
                    await revoker.Db.Ado.BeginTranAsync();
                    await Members(revoker).RevokeAsync(Change(application, original.Id));
                    var rejected = await Record.ExceptionAsync(() => MaintainAsync(maintainer, original, operation));
                    Assert.Equal(30100009, Convert.ToInt32(Assert.IsType<BusinessException>(rejected).ErrorCode));
                    var untouched = await LoadAsync(maintainer, original.Id);
                    Assert.Equal(original.IsEnabled, untouched.IsEnabled);
                    Assert.Equal(original.IsApplicationAdministrator, untouched.IsApplicationAdministrator);
                    await revoker.Db.Ado.CommitTranAsync();
                    // 撤销提交后重新维护即成功。
                    await MaintainAsync(maintainer, original, operation);
                    var changed = await LoadAsync(maintainer, original.Id);
                    Assert.Equal(operation == 0, changed.IsEnabled);
                    Assert.Equal(operation != 0, changed.IsApplicationAdministrator);
                    var roles = await new ApplicationAuthorizationService(maintainer.Db).RequireMemberRolesAsync(IdentityLifecycleDatabase.Operator, application);
                    Assert.Contains(roles, role => role.RoleId == replacement.Id && role.IsApplicationAdministrator);
                    Assert.DoesNotContain(await maintainer.MembershipsAsync(IdentityLifecycleDatabase.Operator), row => row.RoleId == original.Id);
                }
            }
        }
    }

    private static ApplicationMemberService Members(IdentityLifecycleSession session)
    {
        return new ApplicationMemberService(session.CurrentUserContext, session.Db, new ApplicationAuthorizationService(session.Db));
    }

    private static ApplicationMemberChangeRequest Change(long application, long role)
    {
        return new ApplicationMemberChangeRequest { ApplicationId = application, UserId = IdentityLifecycleDatabase.Operator, RoleIds = new List<long> { role } };
    }

    private static async Task<RoleEntity> LoadAsync(IdentityLifecycleSession session, long role)
    {
        return await session.Db.Queryable<RoleEntity>().Where(row => row.Id == role).FirstAsync();
    }

    private static async Task MaintainAsync(IdentityLifecycleSession session, RoleEntity role, int operation)
    {
        if (operation == 2)
        {
            Assert.Equal(1, await session.Roles.SetStatusAsync(new RoleRequest { Id = role.Id, IsEnabled = false }));
            return;
        }

        await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
        {
            Id = role.Id, Name = role.Name + "-changed", Code = role.Code,
            IsEnabled = operation == 0, IsApplicationAdministrator = operation != 0
        });
    }
}