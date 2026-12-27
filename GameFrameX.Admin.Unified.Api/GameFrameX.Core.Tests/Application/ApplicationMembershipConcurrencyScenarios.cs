using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 应用成员关系的并发场景，与具体数据库无关：每个会话使用独立连接、独立事务与独立登录态。
/// </summary>
internal static class ApplicationMembershipConcurrencyScenarios
{
    /// <summary>
    /// 两名管理员并发互相撤销：后提交者在版本条件确认处冲突，重试后复查到只剩一名管理员并被拒绝，应用始终保留管理员。
    /// </summary>
    public static async Task TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA, ApplicationTestHost.OperatorB);
        using (var sessionA = host.CreateSession())
        {
            using (var sessionB = host.CreateSession())
            {
                sessionA.SignIn(ApplicationTestHost.OperatorA);
                sessionB.SignIn(ApplicationTestHost.OperatorB);

                var revokeB = Task.Run(() => sessionA.Members.RevokeAsync(RevokeEveryRole(application, ApplicationTestHost.OperatorB)));
                var revokeA = Task.Run(() => sessionB.Members.RevokeAsync(RevokeEveryRole(application, ApplicationTestHost.OperatorA)));
                var results = await Task.WhenAll(new[] { revokeA, revokeB }.Select(CaptureAsync));

                // 恰好一方成功：两方都成功意味着应用失去全部管理员，两方都失败意味着撤销被误拒。
                Assert.Single(results, result => result.ErrorCode == null);
                var rejected = Assert.Single(results, result => result.ErrorCode != null);
                // 后到者的管理员关系已被前者撤销，按非成员返回不存在，避免泄露应用信息。
                Assert.Equal(CommonErrorCode.NotFound, rejected.ErrorCode);
                // revokeA 成功表示 B 撤掉 A，留下 B；revokeB 成功则留下 A。
                var survivor = results[0].ErrorCode == null ? ApplicationTestHost.OperatorB : ApplicationTestHost.OperatorA;
                Assert.Equal(
                    new[] { survivor },
                    await host.Db.Queryable<ApplicationMemberEntity>()
                              .Where(member => member.ApplicationId == application)
                              .Select(member => member.UserId)
                              .ToListAsync());
                Assert.Equal(ApplicationEndpointDecision.Allowed, await host.Authorization.AuthorizeEndpointAsync(
                    survivor,
                    false,
                    new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", },
                    application));
            }
        }
    }

    /// <summary>
    /// 多个会话同时授予同一角色：先到者提交后，其余在应用主行的版本条件确认处冲突重试并走幂等分支，全部成功返回，最终只有一条成员关系。
    /// </summary>
    public static async Task ConcurrentDuplicateGrants_WriteASingleMembership(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA);
        var mailRole = await host.SeedTemplateRoleAsync("MAIL");
        var sessions = Enumerable.Range(0, 6).Select(_ =>
        {
            var session = host.CreateSession();
            session.SignIn(ApplicationTestHost.OperatorA);
            return session;
        }).ToList();
        try
        {
            var grants = sessions.Select(session => Task.Run(() => session.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application,
                UserId = ApplicationTestHost.Member,
                RoleIds = new List<long> { mailRole, mailRole },
            }))).ToList();

            await Task.WhenAll(grants);

            Assert.Equal(new[] { mailRole }, await host.MemberRoleIdsAsync(application, ApplicationTestHost.Member));
        }
        finally
        {
            foreach (var session in sessions)
            {
                session.Dispose();
            }
        }
    }

    /// <summary>
    /// 账号删除方在事务内先按删除路径推进账号主行版本并置为已删除且尚未提交：授予在版本条件确认处等待其提交，随后冲突重试、复查到账号已删除并拒绝，不留孤儿成员关系。
    /// </summary>
    public static async Task GrantWaitsForConcurrentAccountDeletion_ThenRejects(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA);
        var mailRole = await host.SeedTemplateRoleAsync("MAIL");
        using (var deleter = host.CreateSession())
        {
            await deleter.Db.Ado.BeginTranAsync();
            await deleter.Db.Updateable<UserEntity>()
                          .SetColumns(user => new UserEntity { IsDeleted = true, RowVersion = user.RowVersion + 1 })
                          .Where(user => user.Id == ApplicationTestHost.Member)
                          .ExecuteCommandAsync();

            var grant = await GrantAndAwaitHolderAsync(host, ApplicationTestHost.OperatorA, application, mailRole, deleter);

            var rejected = Assert.IsType<BusinessException>(grant);
            Assert.Equal(CommonErrorCode.NotFound, rejected.ErrorCode);
            Assert.Empty(await host.Db.Queryable<ApplicationMemberEntity>().Where(member => member.UserId == ApplicationTestHost.Member).ToListAsync());
        }
    }

    /// <summary>
    /// 模板删除方在事务内先按删除路径推进模板主行版本并置为已删除且尚未提交：授予在版本条件确认处等待其提交，随后冲突重试、复查到模板已删除并整批拒绝。
    /// </summary>
    public static async Task GrantWaitsForConcurrentTemplateDeletion_ThenRejects(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA);
        var mailRole = await host.SeedTemplateRoleAsync("MAIL");
        using (var deleter = host.CreateSession())
        {
            await deleter.Db.Ado.BeginTranAsync();
            await deleter.Db.Updateable<RoleEntity>()
                          .SetColumns(role => new RoleEntity { IsDeleted = true, RowVersion = role.RowVersion + 1 })
                          .Where(role => role.Id == mailRole)
                          .ExecuteCommandAsync();

            var grant = await GrantAndAwaitHolderAsync(host, ApplicationTestHost.OperatorA, application, mailRole, deleter);

            var rejected = Assert.IsType<BusinessException>(grant);
            Assert.Equal(AuthErrorCode.Unauthorized, rejected.ErrorCode);
            Assert.Empty(await host.Db.Queryable<ApplicationMemberEntity>().Where(member => member.UserId == ApplicationTestHost.Member).ToListAsync());
        }
    }

    /// <summary>
    /// 启动授予并确认它在删除方提交前一直在版本条件确认处等待，然后提交删除方事务，返回授予的结果或异常。
    /// </summary>
    private static async Task<Exception?> GrantAndAwaitHolderAsync(
        ApplicationTestHost host,
        long operatorId,
        long application,
        long mailRole,
        ApplicationTestSession deleter)
    {
        using (var grantor = host.CreateSession())
        {
            grantor.SignIn(operatorId);
            var grant = Task.Run(() => grantor.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application,
                UserId = ApplicationTestHost.Member,
                RoleIds = new List<long> { mailRole },
            }));

            // 并发仲裁的直接证据：删除方持有未提交的主行写入时，授予的版本条件确认无法完成，也不会提前结束。
            var blockedUntilCommit = await Task.WhenAny(grant, Task.Delay(TimeSpan.FromSeconds(2))) != grant;
            await deleter.Db.Ado.CommitTranAsync();
            Assert.True(blockedUntilCommit, "删除方提交前授予不应完成：授予的版本条件确认必须等待删除方的未提交写入。");

            try
            {
                await grant;
            }
            catch (Exception exception)
            {
                return exception;
            }

            return null;
        }
    }

    /// <summary>
    /// 创建应用并把管理员身份完整移交给指定账号：超级管理员保留对平台的身份，但在该应用内不再是成员。
    /// </summary>
    private static async Task<long> SeedApplicationAdministratedByAsync(ApplicationTestHost host, params long[] administratorIds)
    {
        var application = await host.SeedApplicationAsync("ROMA");
        var administratorRole = await host.AdministratorTemplateIdAsync();
        foreach (var administratorId in administratorIds)
        {
            await host.GrantFromSuperAdministratorAsync(application, administratorId, administratorRole);
        }

        await host.RevokeFromSuperAdministratorAsync(application, ApplicationTestHost.SuperAdministrator);
        return application;
    }

    private static ApplicationMemberChangeRequest RevokeEveryRole(long application, long userId)
    {
        return new ApplicationMemberChangeRequest { ApplicationId = application, UserId = userId, RoleIds = new(), };
    }

    private static async Task<Attempt> CaptureAsync(Task revoke)
    {
        try
        {
            await revoke;
            return new Attempt(null);
        }
        catch (BusinessException exception)
        {
            return new Attempt(exception.ErrorCode);
        }
    }

    private sealed record Attempt(global::System.Enum? ErrorCode);
}
