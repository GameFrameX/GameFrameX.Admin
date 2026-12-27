using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 存量/首装共享后台账号启用列为 SQL NULL 时在应用成员服务中的兼容回归：
/// 覆盖成员分页列表、授予锁定目标账号、撤销最后管理员计数、显式停用/删除排除，以及角色模板与应用原有启用语义。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class LegacyMemberVisibilityTests
{
    private const long LegacyBusinessUserId = 26001;
    private const long ActiveBusinessAdministratorId = 26002;
    private const long DisabledBusinessUserId = 26003;
    private const long DeletedBusinessUserId = 26004;
    private const long DeletedNullEnabledBusinessUserId = 26005;
    private const long LegacySuperAdministratorId = 29001;
    private const long DisabledSuperAdministratorId = 29002;
    private const long DeletedSuperAdministratorId = 29003;
    private const long DeletedNullEnabledSuperAdministratorId = 29004;

    /// <summary>
    /// 首装真实种子超管（启用列为 SQL NULL）创建应用后，成员列表必须可见，且最后管理员计数认可该超管。
    /// </summary>
    [Fact]
    public async Task SeededSuperAdministratorWithNullEnabled_CreatorAppearsInMemberPageAndCountsAsAdministrator()
    {
        using (var host = new ApplicationTestHost())
        {
            await VerifySeededSuperAdministratorWorkflowAsync(host);
        }
    }

    /// <summary>
    /// 启用列为 SQL NULL 的业务账号与超管账号均可被授予角色（锁定账号通过）、在成员列表可见（含非超管全局过滤器与关键词筛选），
    /// 且在撤销最后管理员保护时被计为有效管理员。
    /// </summary>
    [Fact]
    public async Task LegacyNullEnabledAccounts_CanBeGrantedLockedListedAndCountedAsAdministrators()
    {
        using (var host = new ApplicationTestHost())
        {
            await host.SeedBusinessUserAsync(ActiveBusinessAdministratorId, "active-admin");
            await host.SeedBusinessUserAsync(LegacyBusinessUserId, "legacy-null-user");
            await host.SeedSuperAdministratorAsync(LegacySuperAdministratorId, "legacy-null-super");
            await ClearEnabledColumnToSqlNullAsync<UserEntity>(host.Db, LegacyBusinessUserId);
            await ClearEnabledColumnToSqlNullAsync<SystemUserEntity>(host.Db, LegacySuperAdministratorId);

            Assert.True(await IsEnabledColumnSqlNullAsync<UserEntity>(host.Db, LegacyBusinessUserId));
            Assert.True(await IsEnabledColumnSqlNullAsync<SystemUserEntity>(host.Db, LegacySuperAdministratorId));

            host.SignIn(ActiveBusinessAdministratorId);
            var application = await host.Applications.AddAsync(new AddApplicationRequest { Name = "遗留账号兼容应用", Code = "LEGACY_NULL_ACCOUNT", });
            var administratorTemplateId = await host.AdministratorTemplateIdAsync();
            var readerTemplateId = await host.SeedTemplateRoleAsync("LEGACY_READER");

            // 锁定目标账号：SQL NULL 启用的业务账号与超管账号均可被授予。
            await host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = LegacyBusinessUserId,
                RoleIds = new List<long> { administratorTemplateId, readerTemplateId, },
            });
            await host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = LegacySuperAdministratorId,
                RoleIds = new List<long> { readerTemplateId, },
            });

            // 成员列表（无过滤器与挂载生产非超管过滤器两种上下文）均应包含 SQL NULL 启用账号。
            var superView = await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Page = 1, PageSize = 10, });
            Assert.Equal(3, superView.Total);
            Assert.Equal(
                new[] { "active-admin", "legacy-null-super", "legacy-null-user", },
                superView.Items.Select(item => item.Account).OrderBy(account => account).ToArray());

            using (var filteredSession = host.CreateSession())
            {
                var filteredScope = filteredSession.Client.GetMainDatabaseScope();
                SqlSugarUnifiedConfig.ConfigureBaseFilters(filteredScope);
                SqlSugarUnifiedConfig.ConfigureClientFilters(filteredScope);
                filteredSession.SignIn(ActiveBusinessAdministratorId);

                var filteredPage = await filteredSession.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Page = 1, PageSize = 10, });
                Assert.Equal(3, filteredPage.Total);
                Assert.Equal(
                    new[] { "active-admin", "legacy-null-super", "legacy-null-user", },
                    filteredPage.Items.Select(item => item.Account).OrderBy(account => account).ToArray());

                var keywordPage = await filteredSession.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Account = "legacy-null", Page = 1, PageSize = 10, });
                Assert.Equal(2, keywordPage.Total);
                Assert.Equal(
                    new[] { "legacy-null-super", "legacy-null-user", },
                    keywordPage.Items.Select(item => item.Account).OrderBy(account => account).ToArray());

                // 管理员计数：启用列为 SQL NULL 的业务管理员算作有效管理员，因此可以撤销另一名显式 true 管理员；但不可把最后一名也撤销。
                await filteredSession.Members.RevokeAsync(new ApplicationMemberChangeRequest
                {
                    ApplicationId = application.Id,
                    UserId = ActiveBusinessAdministratorId, RoleIds = new(),
                });
                Assert.Empty(await host.MemberRoleIdsAsync(application.Id, ActiveBusinessAdministratorId));

                host.SignIn(LegacyBusinessUserId);
                var lastAdministratorRejected = await Assert.ThrowsAsync<BusinessException>(() => host.Members.RevokeAsync(new ApplicationMemberChangeRequest
                {
                    ApplicationId = application.Id,
                    UserId = LegacyBusinessUserId,
                    RoleIds = new List<long> { administratorTemplateId, },
                }));
                Assert.Equal(AuthErrorCode.Unauthorized, lastAdministratorRejected.ErrorCode);
                Assert.Contains(administratorTemplateId, await host.MemberRoleIdsAsync(application.Id, LegacyBusinessUserId));
            }
        }
    }

    /// <summary>
    /// 显式停用（IsEnabled = false）或已删除（IsDeleted = true，含 IsEnabled 为 NULL 的已删除账号）在两张账号表上均被排除：
    /// 不可授予、不出现在成员列表与总数、不计入有效管理员。
    /// </summary>
    [Fact]
    public async Task ExplicitlyDisabledOrDeletedAccounts_RemainExcludedFromLockListAndAdministratorCount()
    {
        using (var host = new ApplicationTestHost())
        {
            await host.SeedBusinessUserAsync(ActiveBusinessAdministratorId, "active-admin");
            await host.SeedBusinessUserAsync(DisabledBusinessUserId, "disabled-user");
            await host.SeedBusinessUserAsync(DeletedBusinessUserId, "deleted-user");
            await host.SeedBusinessUserAsync(DeletedNullEnabledBusinessUserId, "deleted-null-user");
            await host.SeedSuperAdministratorAsync(DisabledSuperAdministratorId, "disabled-super");
            await host.SeedSuperAdministratorAsync(DeletedSuperAdministratorId, "deleted-super");
            await host.SeedSuperAdministratorAsync(DeletedNullEnabledSuperAdministratorId, "deleted-null-super");

            host.SignIn(ActiveBusinessAdministratorId);
            var application = await host.Applications.AddAsync(new AddApplicationRequest { Name = "停用删除排除应用", Code = "EXCLUDED_ACCOUNTS", });
            var administratorTemplateId = await host.AdministratorTemplateIdAsync();
            var readerTemplateId = await host.SeedTemplateRoleAsync("EXCLUSION_READER");

            // 先在有效态赋予管理员模板，随后停用或软删账号，模拟已有成员关系但账号失效的场景。
            var invalidatedAccountIds = new[]
            {
                DisabledBusinessUserId,
                DeletedBusinessUserId,
                DeletedNullEnabledBusinessUserId,
                DisabledSuperAdministratorId,
                DeletedSuperAdministratorId,
                DeletedNullEnabledSuperAdministratorId,
            };
            foreach (var accountId in invalidatedAccountIds)
            {
                await host.Members.GrantAsync(new ApplicationMemberChangeRequest
                {
                    ApplicationId = application.Id,
                    UserId = accountId,
                    RoleIds = new List<long> { administratorTemplateId, },
                });
            }

            await host.Db.Updateable<UserEntity>().SetColumns(user => user.IsEnabled == false).Where(user => user.Id == DisabledBusinessUserId).ExecuteCommandAsync();
            await host.Db.Updateable<UserEntity>().SetColumns(user => user.IsDeleted == true).Where(user => user.Id == DeletedBusinessUserId).ExecuteCommandAsync();
            await ClearEnabledColumnToSqlNullAsync<UserEntity>(host.Db, DeletedNullEnabledBusinessUserId);
            await host.Db.Updateable<UserEntity>().SetColumns(user => user.IsDeleted == true).Where(user => user.Id == DeletedNullEnabledBusinessUserId).ExecuteCommandAsync();

            await host.Db.Updateable<SystemUserEntity>().SetColumns(user => user.IsEnabled == false).Where(user => user.Id == DisabledSuperAdministratorId).ExecuteCommandAsync();
            await host.Db.Updateable<SystemUserEntity>().SetColumns(user => user.IsDeleted == true).Where(user => user.Id == DeletedSuperAdministratorId).ExecuteCommandAsync();
            await ClearEnabledColumnToSqlNullAsync<SystemUserEntity>(host.Db, DeletedNullEnabledSuperAdministratorId);
            await host.Db.Updateable<SystemUserEntity>().SetColumns(user => user.IsDeleted == true).Where(user => user.Id == DeletedNullEnabledSuperAdministratorId).ExecuteCommandAsync();

            // 成员列表只剩唯一有效账号，失效账号既不进入 Items 也不计入 Total。
            var page = await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Page = 1, PageSize = 20, });
            Assert.Equal(1, page.Total);
            Assert.Equal(ActiveBusinessAdministratorId, Assert.Single(page.Items).UserId);

            // 锁定账号复查拒绝所有显式停用与已删除账号，不新增成员关系。
            foreach (var accountId in invalidatedAccountIds)
            {
                var rejected = await Assert.ThrowsAsync<BusinessException>(() => host.Members.GrantAsync(new ApplicationMemberChangeRequest
                {
                    ApplicationId = application.Id,
                    UserId = accountId,
                    RoleIds = new List<long> { readerTemplateId, },
                }));
                Assert.Equal(CommonErrorCode.NotFound, rejected.ErrorCode);
                Assert.DoesNotContain(readerTemplateId, await host.MemberRoleIdsAsync(application.Id, accountId));
            }

            // 管理员计数不认可已停用或已删除账号：因此不能撤销唯一仍然有效的管理员。
            var lastActiveRejected = await Assert.ThrowsAsync<BusinessException>(() => host.Members.RevokeAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = ActiveBusinessAdministratorId, RoleIds = new(),
            }));
            Assert.Equal(AuthErrorCode.Unauthorized, lastActiveRejected.ErrorCode);
        }
    }

    /// <summary>
    /// 角色模板与应用实体保持原有严格启用语义（IsEnabled == true）：启用列为 SQL NULL 的模板或应用不会被当作启用对象。
    /// </summary>
    [Fact]
    public async Task RoleTemplatesAndApplications_KeepStrictTrueEnabledSemantics()
    {
        using (var host = new ApplicationTestHost())
        {
            await host.SeedBusinessUserAsync(ActiveBusinessAdministratorId, "active-admin");
            await host.SeedBusinessUserAsync(LegacyBusinessUserId, "member-target");

            host.SignIn(ActiveBusinessAdministratorId);
            var application = await host.Applications.AddAsync(new AddApplicationRequest { Name = "严格语义应用", Code = "STRICT_TEMPLATE_APP", });
            var nullEnabledTemplateId = await host.SeedTemplateRoleAsync("NULL_TEMPLATE");
            var activeTemplateId = await host.SeedTemplateRoleAsync("ACTIVE_TEMPLATE");

            await host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = LegacyBusinessUserId,
                RoleIds = new List<long> { nullEnabledTemplateId, },
            });
            await ClearEnabledColumnToSqlNullAsync<RoleEntity>(host.Db, nullEnabledTemplateId);
            Assert.True(await IsEnabledColumnSqlNullAsync<RoleEntity>(host.Db, nullEnabledTemplateId));

            // SQL NULL 角色模板不得被新授予，且已有成员关系不出现在列表与总数。
            var grantNullTemplate = await Assert.ThrowsAsync<BusinessException>(() => host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = ActiveBusinessAdministratorId,
                RoleIds = new List<long> { nullEnabledTemplateId, },
            }));
            Assert.Equal(AuthErrorCode.Unauthorized, grantNullTemplate.ErrorCode);

            var pageAfterTemplateNull = await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Page = 1, PageSize = 10, });
            Assert.Equal(1, pageAfterTemplateNull.Total);
            Assert.Equal(ActiveBusinessAdministratorId, Assert.Single(pageAfterTemplateNull.Items).UserId);

            // SQL NULL 应用不被视为启用：列表、授予、撤销均按不存在拒绝。
            await ClearEnabledColumnToSqlNullAsync<ApplicationEntity>(host.Db, application.Id);
            Assert.True(await IsEnabledColumnSqlNullAsync<ApplicationEntity>(host.Db, application.Id));

            var pageNullApplication = await Assert.ThrowsAsync<BusinessException>(() => host.Members.PageAsync(new PageApplicationMemberRequest
            {
                ApplicationId = application.Id,
                Page = 1,
                PageSize = 10,
            }));
            var grantNullApplication = await Assert.ThrowsAsync<BusinessException>(() => host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = LegacyBusinessUserId,
                RoleIds = new List<long> { activeTemplateId, },
            }));
            var revokeNullApplication = await Assert.ThrowsAsync<BusinessException>(() => host.Members.RevokeAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application.Id,
                UserId = ActiveBusinessAdministratorId, RoleIds = new(),
            }));
            Assert.Equal(CommonErrorCode.NotFound, pageNullApplication.ErrorCode);
            Assert.Equal(CommonErrorCode.NotFound, grantNullApplication.ErrorCode);
            Assert.Equal(CommonErrorCode.NotFound, revokeNullApplication.ErrorCode);
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：首装种子超管（is_enabled IS NULL）创建应用后在成员页可见，行版本确认式授予与管理员计数均按三值逻辑生效。
    /// 未配置 <see cref="PostgresTestDatabase.ConnectionStringEnvironmentVariable"/> 时跳过。
    /// </summary>
    [SkippableFact]
    public async Task PostgreSql_SeededSuperAdministratorWithNullEnabled_VisibleGrantableAndCounted()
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
            using (var host = new ApplicationTestHost(config))
            {
                await VerifySeededSuperAdministratorWorkflowAsync(host);
            }
        }
    }

    /// <summary>
    /// 复现首装真实种子超管（<see cref="SystemUserSeedData.BuildData"/>，IsEnabled 为 SQL NULL）建应用后的成员可见性、授予锁定与管理员计数闭环。
    /// </summary>
    private static async Task VerifySeededSuperAdministratorWorkflowAsync(ApplicationTestHost host)
    {
        var seededSuperAdministrator = SystemUserSeedData.BuildData(string.Empty, passwordConfigured: true).Single();
        await host.Db.Insertable(seededSuperAdministrator).ExecuteCommandAsync();
        await host.SeedBusinessUserAsync(ActiveBusinessAdministratorId, "second-admin");

        Assert.Null(seededSuperAdministrator.IsEnabled);
        Assert.True(await IsEnabledColumnSqlNullAsync<SystemUserEntity>(host.Db, seededSuperAdministrator.Id));

        // 1. 首装超管创建应用后，成员页立即可见创建者。
        host.SignIn(seededSuperAdministrator.Id, superAdministrator: true);
        var application = await host.Applications.AddAsync(new AddApplicationRequest { Name = "首装超管应用", Code = "SEEDED_ROOT_APP", });
        var administratorTemplateId = await host.AdministratorTemplateIdAsync();
        var readerTemplateId = await host.SeedTemplateRoleAsync("SEEDED_READER");

        var initialPage = await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = application.Id, Page = 1, PageSize = 10, });
        Assert.Equal(1, initialPage.Total);
        var creator = Assert.Single(initialPage.Items);
        Assert.Equal(seededSuperAdministrator.Id, creator.UserId);
        Assert.Equal("superadmin", creator.Account);
        Assert.Equal(new[] { administratorTemplateId, }, creator.Roles.Select(role => role.Id).ToArray());

        // 2. 唯一管理员为 SQL NULL 超管时，不能撤销自己。
        var soleRevokeRejected = await Assert.ThrowsAsync<BusinessException>(() => host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application.Id,
            UserId = seededSuperAdministrator.Id, RoleIds = new(),
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, soleRevokeRejected.ErrorCode);

        // 3. 再授一名显式启用的业务管理员，随后由超管撤回该业务管理员：因 SQL NULL 超管计入有效管理员，撤销必须放行。
        await host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application.Id,
            UserId = ActiveBusinessAdministratorId,
            RoleIds = new List<long> { administratorTemplateId, },
        });
        await host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application.Id,
            UserId = ActiveBusinessAdministratorId, RoleIds = new(),
        });
        Assert.Empty(await host.MemberRoleIdsAsync(application.Id, ActiveBusinessAdministratorId));

        // 4. SQL NULL 超管本身作为目标账号同样可以被另一名应用管理员通过锁定复查授予额外角色。
        await host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application.Id,
            UserId = ActiveBusinessAdministratorId,
            RoleIds = new List<long> { administratorTemplateId, },
        });
        host.SignIn(ActiveBusinessAdministratorId);
        await host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application.Id,
            UserId = seededSuperAdministrator.Id,
            RoleIds = new List<long> { readerTemplateId, },
        });
        Assert.Equal(
            new[] { administratorTemplateId, readerTemplateId, }.OrderBy(id => id).ToArray(),
            (await host.MemberRoleIdsAsync(application.Id, seededSuperAdministrator.Id)).OrderBy(id => id).ToArray());
    }

    private static async Task ClearEnabledColumnToSqlNullAsync<TEntity>(ISqlSugarClient database, long id) where TEntity : class, new()
    {
        var tableName = database.EntityMaintenance.GetTableName<TEntity>();
        var idColumn = database.EntityMaintenance.GetDbColumnName<TEntity>("Id");
        var enabledColumn = database.EntityMaintenance.GetDbColumnName<TEntity>("IsEnabled");
        await database.Ado.ExecuteCommandAsync($"UPDATE {tableName} SET {enabledColumn} = NULL WHERE {idColumn} = @id", new { id, });
    }

    private static async Task<bool> IsEnabledColumnSqlNullAsync<TEntity>(ISqlSugarClient database, long id) where TEntity : class, new()
    {
        var tableName = database.EntityMaintenance.GetTableName<TEntity>();
        var idColumn = database.EntityMaintenance.GetDbColumnName<TEntity>("Id");
        var enabledColumn = database.EntityMaintenance.GetDbColumnName<TEntity>("IsEnabled");
        var value = await database.Ado.GetScalarAsync($"SELECT {enabledColumn} FROM {tableName} WHERE {idColumn} = @id", new { id, });
        return value == null || value == DBNull.Value;
    }
}
