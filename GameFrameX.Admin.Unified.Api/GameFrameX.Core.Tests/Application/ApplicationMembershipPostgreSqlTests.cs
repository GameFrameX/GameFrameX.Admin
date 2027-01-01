using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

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
    public Task ConcurrentApplicationNames_CommitOneUsableAdministratorPerRound()
    {
        return RunOnPostgreSqlAsync(async host =>
        {
            for (var round = 1; round <= 4; round++)
            {
                var name = $"并发应用 {round}";
                using (var start = new Barrier(2))
                {
                    Task<RequestResult> Create(long actor, string code)
                    {
                        return IndependentRequestAsync(host, actor, start,
                            session => Applications(session).AddAsync(new AddApplicationRequest { Name = name, Code = code }));
                    }

                    var results = await Task.WhenAll(Create(ApplicationTestHost.OperatorA, $"left-{round}"), Create(ApplicationTestHost.OperatorB, $"right-{round}"));
                    Assert.NotEqual(results[0].BackendPid, results[1].BackendPid);
                    Assert.Single(results, result => result.Error == null);
                    Assert.IsType<BusinessException>(Assert.Single(results, result => result.Error != null).Error);
                    var application = Assert.Single(await host.Db.Queryable<ApplicationEntity>().Where(row => row.Name == name).ToListAsync());
                    var member = Assert.Single(await host.Db.Queryable<ApplicationMemberEntity>().Where(row => row.ApplicationId == application.Id).ToListAsync());
                    Assert.True(Assert.Single(await host.Authorization.RequireMemberRolesAsync(member.UserId, application.Id)).IsApplicationAdministrator);
                }
            }
        });
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ApplicationCreation_RequiresEffectiveTemplateThroughoutCommit(bool concurrent)
    {
        return RunOnPostgreSqlAsync(async host =>
        {
            var template = await host.Db.Queryable<RoleEntity>().SingleAsync(row => row.Code == CommonConst.ApplicationAdministratorRole);

            Task Create(IdentityLifecycleSession session)
            {
                return Applications(session).AddAsync(new AddApplicationRequest { Name = "模板竞争", Code = "template-race" });
            }

            Task Disable(IdentityLifecycleSession session)
            {
                return session.Roles.SetStatusAsync(new RoleRequest { Id = template.Id, IsEnabled = false });
            }

            Exception? creation;
            if (concurrent)
            {
                using (var start = new Barrier(2))
                {
                    var result = await Task.WhenAll(IndependentRequestAsync(host, ApplicationTestHost.OperatorA, start, Create),
                        IndependentRequestAsync(host, ApplicationTestHost.SuperAdministrator, start, Disable));
                    Assert.NotEqual(result[0].BackendPid, result[1].BackendPid);
                    creation = result[0].Error;
                    if (creation == null)
                    {
                        Assert.Equal((int)RoleMenuErrorCode.ApplicationAdministratorTemplateHeld,
                            Assert.IsType<BusinessException>(result[1].Error).Code);
                    }
                    else
                    {
                        Assert.IsType<InvalidOperationException>(creation);
                        Assert.Null(result[1].Error);
                    }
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
    }

    /// <summary>已签发会话的创建者被删除后，另一数据库连接不得再用其身份建立应用或管理员关系。</summary>
    [SkippableFact]
    public Task ApplicationCreation_AfterCreatorDeletion_RejectsWithoutOrphan()
    {
        return RunOnPostgreSqlAsync(async host =>
        {
            var actor = ApplicationTestHost.OperatorA;
            var deletion = await IndependentRequestAsync(host, ApplicationTestHost.SuperAdministrator, null,
                session => session.Users.DeleteUserAsync(new DeleteUserRequest { Id = actor }));
            Assert.Null(deletion.Error);

            var creation = await IndependentRequestAsync(host, actor, null,
                session => Applications(session).AddAsync(new AddApplicationRequest { Name = "已删除创建者", Code = "deleted-creator" }));
            Assert.IsType<BusinessException>(creation.Error);
            Assert.False(await host.Db.Queryable<ApplicationEntity>().AnyAsync(row => row.Code == "deleted-creator"));
            Assert.False(await host.Db.Queryable<ApplicationMemberEntity>().AnyAsync(row => row.UserId == actor));
        });
    }

    private sealed record RequestResult(int BackendPid, Exception? Error);

    private static ApplicationService Applications(IdentityLifecycleSession session)
    {
        return new ApplicationService(session.CurrentUserContext, session.Db, new SqlSugarTransactionRunner(session.Db), new ApplicationAuthorizationService(session.Db));
    }

    /// <summary>独立请求从空异步上下文建立自己的主库连接，保持连接直到竞争结束，记录真实 PostgreSQL 后端 PID。</summary>
    private static Task<RequestResult> IndependentRequestAsync(ApplicationTestHost host, long actor, Barrier? barrier, Func<IdentityLifecycleSession, Task> operation)
    {
        var config = new DbConnectionConfig
        {
            ConfigId = "main", DbType = DbType.PostgreSQL, ConnectionString = host.Db.CurrentConnectionConfig.ConnectionString,
            AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit }
        };
        SqlSugarSetup.SetDbConfig(config);
        config.IsAutoCloseConnection = false;
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(async () =>
            {
                using (var session = new IdentityLifecycleSession(config))
                {
                    session.SignIn(actor, $"operator-{actor}", actor == ApplicationTestHost.SuperAdministrator);
                    var pid = await session.Db.Ado.GetIntAsync("SELECT pg_backend_pid()");
                    if (barrier != null)
                    {
                        Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(10)));
                    }

                    var error = await Record.ExceptionAsync(() => operation(session));
                    Assert.Equal(pid, await session.Db.Ado.GetIntAsync("SELECT pg_backend_pid()"));
                    return new RequestResult(pid, error);
                }
            });
        }
    }

    [SkippableFact]
    public Task RoleBatches_ValidateBeforeDeduplicationOrEmptyRevoke()
    {
        return RunOnPostgreSqlAsync(async host =>
        {
            var a = await host.SeedApplicationAsync("roles-a");
            var b = await host.SeedApplicationAsync("roles-b");
            var role = await host.SeedTemplateRoleAsync("read-only");
            await host.GrantFromSuperAdministratorAsync(b, ApplicationTestHost.Member, role);

            ApplicationMemberChangeRequest Request(params long[] ids)
            {
                return new ApplicationMemberChangeRequest { ApplicationId = a, UserId = ApplicationTestHost.Member, RoleIds = ids.ToList() };
            }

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
    }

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
                DbSettings = new DbSettings { EnableInitDb = false, EnableDiffLog = false },
                TableSettings = new TableSettings { EnableInitTable = true, EnableIncreTable = false },
                SeedSettings = new SeedSettings { EnableInitSeed = true, EnableIncreSeed = false },
                AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit }
            };
            using (var host = new ApplicationTestHost(config))
            {
                await SeedAccountsAsync(host);
                await scenario(host);
            }
        }
    }

    private static async Task SeedAccountsAsync(ApplicationTestHost host)
    {
        await host.SeedBusinessUserAsync(ApplicationTestHost.OperatorA, "operator-a");
        await host.SeedBusinessUserAsync(ApplicationTestHost.OperatorB, "operator-b");
        await host.SeedBusinessUserAsync(ApplicationTestHost.Member, "member");
        await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "root");
    }
}