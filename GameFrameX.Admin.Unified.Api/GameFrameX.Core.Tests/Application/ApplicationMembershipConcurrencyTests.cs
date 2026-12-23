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
