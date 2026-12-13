using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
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
/// 应用成员关系的并发回归：两个真实数据库会话各自开启事务争用同一个库，不使用进程内锁。
/// 默认在 SQLite 临时文件库上运行；配置 <see cref="PostgresTestDatabase.ConnectionStringEnvironmentVariable"/> 后，
/// <see cref="ApplicationMembershipPostgreSqlTests"/> 在真实 PostgreSQL 上执行同一组场景。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationMembershipConcurrencyTests : IDisposable
{
    private readonly ApplicationTestHost _host = new();

    public ApplicationMembershipConcurrencyTests()
    {
        SeedAccountsAsync(_host).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _host.Dispose();
    }

    [Fact]
    public Task TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator()
    {
        return ApplicationMembershipConcurrencyScenarios.TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator(_host);
    }

    [Fact]
    public Task ConcurrentDuplicateGrants_WriteASingleMembership()
    {
        return ApplicationMembershipConcurrencyScenarios.ConcurrentDuplicateGrants_WriteASingleMembership(_host);
    }

    [Fact]
    public Task GrantWaitsForConcurrentAccountDeletion_ThenRejects()
    {
        return ApplicationMembershipConcurrencyScenarios.GrantWaitsForConcurrentAccountDeletion_ThenRejects(_host);
    }

    [Fact]
    public Task GrantWaitsForConcurrentTemplateDeletion_ThenRejects()
    {
        return ApplicationMembershipConcurrencyScenarios.GrantWaitsForConcurrentTemplateDeletion_ThenRejects(_host);
    }

    internal static async Task SeedAccountsAsync(ApplicationTestHost host)
    {
        await host.SeedBusinessUserAsync(ApplicationTestHost.OperatorA, "operator-a");
        await host.SeedBusinessUserAsync(ApplicationTestHost.OperatorB, "operator-b");
        await host.SeedBusinessUserAsync(ApplicationTestHost.Member, "member");
        await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "root");
    }
}

/// <summary>
/// 应用成员关系并发回归在真实 PostgreSQL 上的执行入口：每个用例新建专用测试库，库不存在时整库回收。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationMembershipPostgreSqlTests
{
    [SkippableFact]
    public Task TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator()
    {
        return RunOnPostgreSqlAsync(ApplicationMembershipConcurrencyScenarios.TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator);
    }

    [SkippableFact]
    public Task ConcurrentDuplicateGrants_WriteASingleMembership()
    {
        return RunOnPostgreSqlAsync(ApplicationMembershipConcurrencyScenarios.ConcurrentDuplicateGrants_WriteASingleMembership);
    }

    [SkippableFact]
    public Task GrantWaitsForConcurrentAccountDeletion_ThenRejects()
    {
        return RunOnPostgreSqlAsync(ApplicationMembershipConcurrencyScenarios.GrantWaitsForConcurrentAccountDeletion_ThenRejects);
    }


    [SkippableFact]
    public Task GrantWaitsForConcurrentTemplateDeletion_ThenRejects()
    {
        return RunOnPostgreSqlAsync(ApplicationMembershipConcurrencyScenarios.GrantWaitsForConcurrentTemplateDeletion_ThenRejects);
    }

    [SkippableFact]
    public Task ConcurrentApplicationNames_CommitOneUsableAdministratorPerRound() => RunOnPostgreSqlAsync(async host =>
    {
        new OwnershipMigrationSchema().Complete(host.Db);
        for (var round = 1; round <= 4; round++)
        {
            var name = $"并发应用 {round}";
            using var start = new Barrier(2);
            Task<RequestResult> Create(long actor, string code) => IndependentRequestAsync(host, actor, start,
                session => Applications(session).AddAsync(new() { Name = name, Code = code }));
            var results = await Task.WhenAll(Create(ApplicationTestHost.OperatorA, $"left-{round}"), Create(ApplicationTestHost.OperatorB, $"right-{round}"));
            Assert.NotEqual(results[0].BackendPid, results[1].BackendPid);
            Assert.Single(results, result => result.Error == null);
            Assert.IsType<BusinessException>(Assert.Single(results, result => result.Error != null).Error);
            var application = Assert.Single(await host.Db.Queryable<ApplicationEntity>().Where(row => row.Name == name).ToListAsync());
            var member = Assert.Single(await host.Db.Queryable<ApplicationMemberEntity>().Where(row => row.ApplicationId == application.Id).ToListAsync());
            Assert.True(Assert.Single(await host.Authorization.RequireMemberRolesAsync(member.UserId, application.Id)).IsApplicationAdministrator);
        }
    });

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ApplicationCreation_RequiresEffectiveTemplateThroughoutCommit(bool concurrent) => RunOnPostgreSqlAsync(async host =>
    {
        var template = await host.Db.Queryable<RoleEntity>().SingleAsync(row => row.Code == CommonConst.ApplicationAdministratorRole);
        Task Create(IdentityLifecycleSession session) => Applications(session).AddAsync(new() { Name = "模板竞争", Code = "template-race" });
        Task Disable(IdentityLifecycleSession session) => session.Roles.SetStatusAsync(new RoleRequest { Id = template.Id, IsEnabled = false });
        Exception? creation;
        if (concurrent)
        {
            using var start = new Barrier(2);
            var result = await Task.WhenAll(IndependentRequestAsync(host, ApplicationTestHost.OperatorA, start, Create),
                IndependentRequestAsync(host, ApplicationTestHost.SuperAdministrator, start, Disable));
            Assert.NotEqual(result[0].BackendPid, result[1].BackendPid);
            creation = result[0].Error;
            if (creation == null)
                Assert.Equal((int)GameFrameX.Core.Enum.Errors.RoleMenuErrorCode.ApplicationAdministratorTemplateHeld,
                    Assert.IsType<BusinessException>(result[1].Error).Code);
            else
            {
                Assert.IsType<InvalidOperationException>(creation);
                Assert.Null(result[1].Error);
            }
        }
        else
        {
            var disabled = await IndependentRequestAsync(host, ApplicationTestHost.SuperAdministrator, null, Disable);
            Assert.Null(disabled.Error);
            creation = (await IndependentRequestAsync(host, ApplicationTestHost.OperatorA, null, Create)).Error;
            Assert.IsType<InvalidOperationException>(creation);
        }
        Assert.Equal(creation == null, (await host.Db.Queryable<RoleEntity>().InSingleAsync(template.Id)).IsEnabled);
        var rows = await host.Db.Queryable<ApplicationEntity>().Where(row => row.Code == "template-race").ToListAsync();
        if (creation != null)
        {
            Assert.Empty(rows);
            Assert.Empty(await host.Db.Queryable<ApplicationMemberEntity>().Where(row => row.RoleId == template.Id).ToListAsync());
        }
        else
        {
            var roles = await host.Authorization.RequireMemberRolesAsync(ApplicationTestHost.OperatorA, Assert.Single(rows).Id);
            Assert.True(Assert.Single(roles).IsApplicationAdministrator);
        }
    });

    /// <summary>已签发会话的创建者被删除后，另一数据库连接不得再用其身份建立应用或管理员关系。</summary>
    [SkippableFact]
    public Task ApplicationCreation_AfterCreatorDeletion_RejectsWithoutOrphan() => RunOnPostgreSqlAsync(async host =>
    {
        var actor = ApplicationTestHost.OperatorA;
        var deletion = await IndependentRequestAsync(host, ApplicationTestHost.SuperAdministrator, null,
            session => session.Users.DeleteUserAsync(new() { Id = actor }));
        Assert.Null(deletion.Error);

        var creation = await IndependentRequestAsync(host, actor, null,
            session => Applications(session).AddAsync(new() { Name = "已删除创建者", Code = "deleted-creator" }));
        Assert.IsType<BusinessException>(creation.Error);
        Assert.False(await host.Db.Queryable<ApplicationEntity>().AnyAsync(row => row.Code == "deleted-creator"));
        Assert.False(await host.Db.Queryable<ApplicationMemberEntity>().AnyAsync(row => row.UserId == actor));
    });

    private sealed record RequestResult(int BackendPid, Exception? Error);

    private static ApplicationService Applications(IdentityLifecycleSession session) =>
        new(session.CurrentUserContext, session.Db, new(session.Db), new(session.Db));

    /// <summary>独立请求从空异步上下文建立自己的主库连接，保持连接直到竞争结束，记录真实 PostgreSQL 后端 PID。</summary>
    private static Task<RequestResult> IndependentRequestAsync(ApplicationTestHost host, long actor, Barrier? barrier, Func<IdentityLifecycleSession, Task> operation)
    {
        var config = new DbConnectionConfig
        {
            ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = host.Db.CurrentConnectionConfig.ConnectionString,
            AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit },
        };
        SqlSugarSetup.SetDbConfig(config);
        config.IsAutoCloseConnection = false;
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(async () =>
            {
                using var session = new IdentityLifecycleSession(config);
                session.SignIn(actor, $"operator-{actor}", actor == ApplicationTestHost.SuperAdministrator);
                var pid = await session.Db.Ado.GetIntAsync("SELECT pg_backend_pid()");
                if (barrier != null) Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(10)));
                var error = await Record.ExceptionAsync(() => operation(session));
                Assert.Equal(pid, await session.Db.Ado.GetIntAsync("SELECT pg_backend_pid()"));
                return new RequestResult(pid, error);
            });
        }
    }

    [SkippableFact]
    public Task RoleBatches_ValidateBeforeDeduplicationOrEmptyRevoke() => RunOnPostgreSqlAsync(async host =>
    {
        var a = await host.SeedApplicationAsync("roles-a");
        var b = await host.SeedApplicationAsync("roles-b");
        var role = await host.SeedTemplateRoleAsync("read-only");
        await host.GrantFromSuperAdministratorAsync(b, ApplicationTestHost.Member, role);
        ApplicationMemberChangeRequest Request(params long[] ids) => new() { ApplicationId = a, UserId = ApplicationTestHost.Member, RoleIds = ids.ToList() };
        async Task Check(int expected)
        {
            var rows = await host.Db.Queryable<ApplicationMemberEntity>().Where(row => row.UserId == ApplicationTestHost.Member).ToListAsync();
            Assert.Equal(expected, rows.Count(row => row.ApplicationId == a && row.RoleId == role));
            Assert.Single(rows.Where(row => row.ApplicationId == b && row.RoleId == role));
            Assert.Equal(expected + 1, rows.Count);
        }
        await Assert.ThrowsAsync<BusinessException>(() => host.Members.GrantAsync(Request()));
        await Check(0);
        foreach (var ids in new[] { new long[] { 0 }, new long[] { -1 }, new[] { role, 0L } })
        {
            await Assert.ThrowsAsync<BusinessException>(() => host.Members.GrantAsync(Request(ids)));
            await Check(0);
        }
        await host.Members.GrantAsync(Request(role, role));
        await Check(1);
        foreach (var ids in new[] { new long[] { 0 }, new long[] { -1 }, new[] { role, 0L } })
        {
            await Assert.ThrowsAsync<BusinessException>(() => host.Members.RevokeAsync(Request(ids)));
            await Check(1);
        }
        await host.Members.RevokeAsync(Request(role, role));
        await Check(0);
        await host.Members.GrantAsync(Request(role));
        await host.Members.RevokeAsync(Request());
        await Check(0);
    });

    private static async Task RunOnPostgreSqlAsync(Func<ApplicationTestHost, Task> scenario)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var unavailableReason), unavailableReason);

        using (database)
        {
            var config = new DbConnectionConfig
            {
                ConfigId = "main",
                DbType = DbType.PostgreSQL,
                ConnectionString = database!.ConnectionString,
                IsAutoCloseConnection = true,
                DbSettings = new DbSettings { EnableInitDb = false, EnableDiffLog = false, },
                TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false, },
                SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false, },
                AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit, },
            };
            using var host = new ApplicationTestHost(config);
            await ApplicationMembershipConcurrencyTests.SeedAccountsAsync(host);
            await scenario(host);
        }
    }
}

/// <summary>
/// 应用成员关系的并发场景，与具体数据库无关：每个会话使用独立连接、独立事务与独立登录态。
/// </summary>
internal static class ApplicationMembershipConcurrencyScenarios
{
    /// <summary>
    /// 两名管理员并发互相撤销：后到者等待先到者提交后复查到只剩一名管理员并被拒绝，应用始终保留管理员。
    /// </summary>
    public static async Task TwoAdministratorsRevokingEachOther_KeepsExactlyOneAdministrator(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA, ApplicationTestHost.OperatorB);
        using var sessionA = host.CreateSession();
        using var sessionB = host.CreateSession();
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

    /// <summary>
    /// 多个会话同时授予同一角色：全部成功返回，最终只有一条成员关系，不出现唯一键错误。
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
    /// 账号删除方在事务内先改账号主行且尚未提交：授予等待其提交，随后复查到账号已删除并拒绝，不留孤儿成员关系。
    /// </summary>
    public static async Task GrantWaitsForConcurrentAccountDeletion_ThenRejects(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA);
        var mailRole = await host.SeedTemplateRoleAsync("MAIL");
        using var deleter = host.CreateSession();
        await deleter.Db.Ado.BeginTranAsync();
        await deleter.Db.Updateable<UserEntity>()
                      .SetColumns(user => user.IsDeleted == true)
                      .Where(user => user.Id == ApplicationTestHost.Member)
                      .ExecuteCommandAsync();

        var grant = await GrantAndAwaitHolderAsync(host, ApplicationTestHost.OperatorA, application, mailRole, deleter);

        var rejected = Assert.IsType<BusinessException>(grant);
        Assert.Equal(CommonErrorCode.NotFound, rejected.ErrorCode);
        Assert.Empty(await host.Db.Queryable<ApplicationMemberEntity>().Where(member => member.UserId == ApplicationTestHost.Member).ToListAsync());
    }

    /// <summary>
    /// 模板删除方在事务内先改模板主行且尚未提交：授予等待其提交，随后复查到模板已删除并整批拒绝。
    /// </summary>
    public static async Task GrantWaitsForConcurrentTemplateDeletion_ThenRejects(ApplicationTestHost host)
    {
        var application = await SeedApplicationAdministratedByAsync(host, ApplicationTestHost.OperatorA);
        var mailRole = await host.SeedTemplateRoleAsync("MAIL");
        using var deleter = host.CreateSession();
        await deleter.Db.Ado.BeginTranAsync();
        await deleter.Db.Updateable<RoleEntity>()
                      .SetColumns(role => role.IsDeleted == true)
                      .Where(role => role.Id == mailRole)
                      .ExecuteCommandAsync();

        var grant = await GrantAndAwaitHolderAsync(host, ApplicationTestHost.OperatorA, application, mailRole, deleter);

        var rejected = Assert.IsType<BusinessException>(grant);
        Assert.Equal(AuthErrorCode.Unauthorized, rejected.ErrorCode);
        Assert.Empty(await host.Db.Queryable<ApplicationMemberEntity>().Where(member => member.UserId == ApplicationTestHost.Member).ToListAsync());
    }

    /// <summary>
    /// 启动授予并确认它在删除方提交前一直阻塞，然后提交删除方事务，返回授予的结果或异常。
    /// </summary>
    private static async Task<Exception?> GrantAndAwaitHolderAsync(
        ApplicationTestHost host,
        long operatorId,
        long application,
        long mailRole,
        ApplicationTestSession deleter)
    {
        using var grantor = host.CreateSession();
        grantor.SignIn(operatorId);
        var grant = Task.Run(() => grantor.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        }));

        // 行锁生效的直接证据：删除方持有主行锁时，授予读不到提交前的状态，也不会提前完成。
        var blockedUntilCommit = await Task.WhenAny(grant, Task.Delay(TimeSpan.FromSeconds(2))) != grant;
        await deleter.Db.Ado.CommitTranAsync();
        Assert.True(blockedUntilCommit, "删除方提交前授予不应完成：授予必须在事务内等待主行锁。");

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
