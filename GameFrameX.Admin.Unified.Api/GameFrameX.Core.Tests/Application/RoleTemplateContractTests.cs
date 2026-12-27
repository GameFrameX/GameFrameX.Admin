using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using SqlSugar;
using Xunit;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 角色模板用途与应用管理员标识的管理 API 契约（C409-R06 / R07）：创建、回显、修改往返，用途不被悄悄转换，已被成员持有的模板不能删除。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class RoleTemplateContractTests
{
    private const long ApplicationPageMenu = 85001;
    private const long MailButton = 85101;
    private const long PlatformPageMenu = 85002;
    private const long AccountButton = 85102;
    private const long TemplateHolder = 2002;

    /// <summary>
    /// 只读模板经标准管理入口往返：创建后列表与分页回显用途与管理员标识；不认识用途的旧客户端编辑不会把模板改回平台角色；显式传入才变更标识。
    /// </summary>
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadOnlyTemplate_RoundTripsThroughManagementApi(bool postgres)
    {
        using (var database = postgres ? IdentityLifecycleDatabase.TryCreatePostgres() : IdentityLifecycleDatabase.CreateSqlite())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL。");
            using (var session = await CreateSessionAsync(database!))
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                await session.Roles.AddRoleAsync(new AddRoleRequest
                {
                    Name = "只读模板",
                    Code = "READ_ONLY",
                    Usage = RoleUsageEnum.ApplicationTemplate,
                    IsApplicationAdministrator = false,
                    OrderNo = 30,
                    IsEnabled = true,
                    MenuIdList = new List<long> { ApplicationPageMenu, MailButton, },
                });
                var template = await FindRoleAsync(session, "READ_ONLY");
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, template.Usage);
                Assert.False(template.IsApplicationAdministrator);

                var page = await session.Roles.PageAsync(new PageRoleRequest { Page = 1, PageSize = 50, });
                var listed = Assert.Single(page.Items, role => role.Code == "READ_ONLY");
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, listed.Usage);
                Assert.False(listed.IsApplicationAdministrator);
                var allRoles = await session.Roles.GetListAsync();
                var listRole = Assert.Single(allRoles, role => role.Id == template.Id);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, listRole.Usage);
                Assert.False(listRole.IsApplicationAdministrator);
                Assert.Contains(MailButton, await session.Roles.GetOwnMenuListAsync(new RoleRequest { Id = template.Id, }));

                // 旧客户端的编辑载荷：只带名称、编码、菜单，不带用途与管理员标识。
                await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = template.Id,
                    Name = "只读模板-已改名",
                    Code = "READ_ONLY",
                    OrderNo = 30,
                    IsEnabled = true,
                    MenuIdList = new List<long> { ApplicationPageMenu, MailButton, },
                });
                template = await FindRoleAsync(session, "READ_ONLY");
                Assert.Equal("只读模板-已改名", template.Name);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, template.Usage);
                Assert.False(template.IsApplicationAdministrator);
                Assert.Contains(MailButton, await session.Roles.GetOwnMenuListAsync(new RoleRequest { Id = template.Id, }));

                await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = template.Id,
                    Name = "只读模板-已改名",
                    Code = "READ_ONLY",
                    OrderNo = 30,
                    IsEnabled = true,
                    IsApplicationAdministrator = true,
                });
                template = await FindRoleAsync(session, "READ_ONLY");
                Assert.True(template.IsApplicationAdministrator);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, template.Usage);
                Assert.Contains(MailButton, await session.Roles.GetOwnMenuListAsync(new RoleRequest { Id = template.Id, }));

                await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = template.Id,
                    Name = "只读模板-已改名",
                    Code = "READ_ONLY",
                    OrderNo = 30,
                    IsEnabled = true,
                    IsApplicationAdministrator = false,
                });
                Assert.False((await FindRoleAsync(session, "READ_ONLY")).IsApplicationAdministrator);
            }
        }
    }

    /// <summary>
    /// 创建时的用途冲突整批拒绝且不写入角色：平台角色不得带应用管理员标识，任一用途不得混入另一类动作。
    /// </summary>
    [Fact]
    public async Task Add_RejectsUsageConflicts_WithoutWritingRole()
    {
        using (var database = IdentityLifecycleDatabase.CreateSqlite())
        {
            using (var session = await CreateSessionAsync(database))
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                var administratorOnPlatform = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.AddRoleAsync(new AddRoleRequest
                {
                    Name = "伪应用管理员",
                    Code = "FAKE_ADMIN",
                    Usage = RoleUsageEnum.Platform,
                    IsApplicationAdministrator = true,
                }));
                var platformWithApplicationAction = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.AddRoleAsync(new AddRoleRequest
                {
                    Name = "越界平台角色",
                    Code = "PLATFORM_OVERREACH",
                    Usage = RoleUsageEnum.Platform,
                    MenuIdList = new List<long> { MailButton, },
                }));
                var templateWithPlatformAction = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.AddRoleAsync(new AddRoleRequest
                {
                    Name = "越界模板",
                    Code = "TEMPLATE_OVERREACH",
                    Usage = RoleUsageEnum.ApplicationTemplate,
                    MenuIdList = new List<long> { AccountButton, },
                }));

                Assert.Equal(CommonErrorCode.ParameterValidationFailed, administratorOnPlatform.ErrorCode);
                Assert.Equal(AuthErrorCode.Unauthorized, platformWithApplicationAction.ErrorCode);
                Assert.Equal(AuthErrorCode.Unauthorized, templateWithPlatformAction.ErrorCode);
                Assert.Empty(await session.Db.Queryable<RoleEntity>().Where(role => role.Code == "FAKE_ADMIN" || role.Code == "PLATFORM_OVERREACH" || role.Code == "TEMPLATE_OVERREACH").ToListAsync());
            }
        }
    }

    /// <summary>
    /// 用途只在未绑定时允许变更：已被应用成员持有的模板、已绑定账号的平台角色变更用途均被明确拒绝且保持原状。
    /// </summary>
    [Fact]
    public async Task Update_ChangesUsageOnlyWhileRoleIsUnbound()
    {
        using (var database = IdentityLifecycleDatabase.CreateSqlite())
        {
            using (var session = await CreateSessionAsync(database))
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);
                var application = await session.SeedApplicationAsync("USAGE-CHANGE");
                var heldTemplate = await session.SeedRoleAsync("HELD_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                await session.SeedBusinessUserAsync(TemplateHolder, "template-holder");
                await session.SeedMembershipAsync(application, TemplateHolder, heldTemplate.Id);
                var boundPlatformRole = await session.SeedRoleAsync("BOUND_PLATFORM", RoleUsageEnum.Platform);
                await session.Db.Insertable(new UserRoleEntity { Id = SnowFlakeIdHelper.Instance.NextId(), UserId = TemplateHolder, RoleId = boundPlatformRole.Id, }).ExecuteCommandAsync();
                var unboundTemplate = await session.SeedRoleAsync("UNBOUND_TEMPLATE", RoleUsageEnum.ApplicationTemplate, isApplicationAdministrator: true);

                var held = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = heldTemplate.Id,
                    Name = "HELD_TEMPLATE",
                    Code = "HELD_TEMPLATE",
                    Usage = RoleUsageEnum.Platform,
                }));
                var bound = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = boundPlatformRole.Id,
                    Name = "BOUND_PLATFORM",
                    Code = "BOUND_PLATFORM",
                    Usage = RoleUsageEnum.ApplicationTemplate,
                    IsApplicationAdministrator = true,
                }));

                Assert.Equal(RoleMenuErrorCode.RoleBoundUsageImmutable, held.ErrorCode);
                Assert.Equal(RoleMenuErrorCode.RoleBoundUsageImmutable, bound.ErrorCode);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, (await LoadRoleAsync(session, heldTemplate.Id))!.Usage);
                Assert.Equal(RoleUsageEnum.Platform, (await LoadRoleAsync(session, boundPlatformRole.Id))!.Usage);
                Assert.False((await LoadRoleAsync(session, boundPlatformRole.Id))!.IsApplicationAdministrator);

                // 未绑定的角色显式变更用途成功；转为平台角色时管理员标识随之回落，不会把平台角色变成应用管理员。
                await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = unboundTemplate.Id,
                    Name = "UNBOUND_TEMPLATE",
                    Code = "UNBOUND_TEMPLATE",
                    Usage = RoleUsageEnum.Platform,
                });
                var converted = (await LoadRoleAsync(session, unboundTemplate.Id))!;
                Assert.Equal(RoleUsageEnum.Platform, converted.Usage);
                Assert.False(converted.IsApplicationAdministrator);

                await session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = unboundTemplate.Id,
                    Name = "UNBOUND_TEMPLATE",
                    Code = "UNBOUND_TEMPLATE",
                    Usage = RoleUsageEnum.ApplicationTemplate,
                    IsApplicationAdministrator = true,
                });
                converted = (await LoadRoleAsync(session, unboundTemplate.Id))!;
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, converted.Usage);
                Assert.True(converted.IsApplicationAdministrator);
            }
        }
    }

    /// <summary>
    /// 删除：已被成员持有的模板被拒绝且成员关系保持完整；无人持有的模板删除并清理菜单绑定；内置应用管理员模板不可删除也不可取消管理员标识。
    /// </summary>
    [Fact]
    public async Task Delete_RejectsHeldAndBuiltInTemplates_RemovesUnheldTemplate()
    {
        using (var database = IdentityLifecycleDatabase.CreateSqlite())
        {
            using (var session = await CreateSessionAsync(database))
            {
                session.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);
                var application = await session.SeedApplicationAsync("TEMPLATE-DELETE");
                var heldTemplate = await session.SeedRoleAsync("HELD_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                await session.SeedBusinessUserAsync(TemplateHolder, "template-holder");
                await session.SeedMembershipAsync(application, TemplateHolder, heldTemplate.Id);
                var unheldTemplate = await session.SeedRoleAsync("UNHELD_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                await session.Db.Insertable(new RoleMenuEntity { Id = SnowFlakeIdHelper.Instance.NextId(), RoleId = unheldTemplate.Id, MenuId = MailButton, }).ExecuteCommandAsync();
                var builtIn = (await LoadRoleByCodeAsync(session, CommonConst.ApplicationAdministratorRole))!;

                var held = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.DeleteRoleAsync(new DeleteRoleRequest { Id = heldTemplate.Id, }));
                var builtInDelete = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.DeleteRoleAsync(new DeleteRoleRequest { Id = builtIn.Id, }));
                var builtInFlag = await Assert.ThrowsAsync<BusinessException>(() => session.Roles.UpdateRoleAsync(new UpdateRoleRequest
                {
                    Id = builtIn.Id,
                    Name = builtIn.Name,
                    Code = builtIn.Code,
                    IsApplicationAdministrator = false,
                }));

                Assert.Equal(RoleMenuErrorCode.RoleHeldByApplicationMember, held.ErrorCode);
                Assert.Equal(RoleMenuErrorCode.DeleteBuiltInApplicationAdministratorRoleForbidden, builtInDelete.ErrorCode);
                Assert.Equal(CommonErrorCode.ParameterValidationFailed, builtInFlag.ErrorCode);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, (await LoadRoleAsync(session, heldTemplate.Id))!.Usage);
                Assert.Equal(new[] { heldTemplate.Id }, (await session.MembershipsAsync(TemplateHolder)).Select(member => member.RoleId).ToList());
                var builtInAfter = (await LoadRoleAsync(session, builtIn.Id))!;
                Assert.True(builtInAfter.IsApplicationAdministrator);
                Assert.Equal(RoleUsageEnum.ApplicationTemplate, builtInAfter.Usage);

                await session.Roles.DeleteRoleAsync(new DeleteRoleRequest { Id = unheldTemplate.Id, });

                Assert.False(await session.Db.Queryable<RoleEntity>().AnyAsync(role => role.Id == unheldTemplate.Id));
                Assert.Equal(0, await session.Db.Queryable<RoleMenuEntity>().CountAsync(binding => binding.RoleId == unheldTemplate.Id));
                Assert.Equal(1, (await session.MembershipsAsync(TemplateHolder)).Count);
            }
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：另一事务在事务内先推进模板主行版本（与成员授予的版本确认一致）并授予成员，删除在版本条件确认处等待其提交；
    /// 授予提交后删除冲突重试、复查到成员并被拒绝，不留下持有已删除模板的成员关系。
    /// </summary>
    [SkippableFact]
    public async Task Delete_OnPostgreSQL_WaitsForGrant_AndRejectsOnceMemberExists()
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL，跳过并发删除测试。");
            using (var holder = database!.OpenSession())
            {
                using (var deleter = database.OpenSession())
                {
                    var application = await holder.SeedApplicationAsync("ROMA");
                    var template = await holder.SeedRoleAsync("GRANTED_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                    await holder.SeedBusinessUserAsync(TemplateHolder, "template-holder");
                    deleter.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                    await holder.Db.Ado.BeginTranAsync();
                    Assert.Equal(1, await holder.Db.Updateable<RoleEntity>()
                        .SetColumns(role => role.RowVersion == role.RowVersion + 1)
                        .Where(role => role.Id == template.Id)
                        .ExecuteCommandAsync());

                    var deletion = Task.Run(() => DeleteTemplateAsync(deleter, template.Id));
                    await holder.WaitForBlockedSessionAsync(deletion);
                    Assert.False(deletion.IsCompleted);
                    Assert.True(await holder.Db.Queryable<RoleEntity>().AnyAsync(role => role.Id == template.Id));

                    await holder.SeedMembershipAsync(application, TemplateHolder, template.Id);
                    await holder.Db.Ado.CommitTranAsync();
                    var outcome = await deletion;

                    Assert.Equal(RoleMenuErrorCode.RoleHeldByApplicationMember, outcome!.ErrorCode);
                    Assert.True(await deleter.Db.Queryable<RoleEntity>().AnyAsync(role => role.Id == template.Id));
                    Assert.Equal(new[] { template.Id }, (await deleter.MembershipsAsync(TemplateHolder)).Select(member => member.RoleId).ToList());
                }
            }
        }
    }

    /// <summary>
    /// 真实 PostgreSQL：持写事务方未授予成员即提交时，等待中的删除冲突重试，复查后正常完成。
    /// </summary>
    [SkippableFact]
    public async Task Delete_OnPostgreSQL_ProceedsWhenLockHolderGrantsNothing()
    {
        using (var database = IdentityLifecycleDatabase.TryCreatePostgres())
        {
            Skip.If(database == null, "未配置隔离 PostgreSQL，跳过并发删除测试。");
            using (var holder = database!.OpenSession())
            {
                using (var deleter = database.OpenSession())
                {
                    var template = await holder.SeedRoleAsync("GRANTED_TEMPLATE", RoleUsageEnum.ApplicationTemplate);
                    deleter.SignIn(IdentityLifecycleDatabase.SuperAdministrator, "root", superAdministrator: true);

                    await holder.Db.Ado.BeginTranAsync();
                    Assert.Equal(1, await holder.Db.Updateable<RoleEntity>()
                        .SetColumns(role => role.RowVersion == role.RowVersion + 1)
                        .Where(role => role.Id == template.Id)
                        .ExecuteCommandAsync());

                    var deletion = Task.Run(() => DeleteTemplateAsync(deleter, template.Id));
                    await holder.WaitForBlockedSessionAsync(deletion);
                    Assert.False(deletion.IsCompleted);

                    await holder.Db.Ado.CommitTranAsync();
                    Assert.Null(await deletion);
                    Assert.False(await deleter.Db.Queryable<RoleEntity>().AnyAsync(role => role.Id == template.Id));
                }
            }
        }
    }

    private static async Task<BusinessException?> DeleteTemplateAsync(IdentityLifecycleSession session, long roleId)
    {
        try
        {
            await session.Roles.DeleteRoleAsync(new DeleteRoleRequest { Id = roleId, });
            return null;
        }
        catch (BusinessException exception)
        {
            return exception;
        }
    }

    private static async Task<IdentityLifecycleSession> CreateSessionAsync(IdentityLifecycleDatabase database)
    {
        var session = database.OpenSession();
        // 应用隔离启用后才强制校验用途：建一个应用，并把应用动作与平台动作分别绑定到不同页面的按钮上。
        await session.SeedApplicationAsync("ROMA");
        await session.SeedButtonAsync(ApplicationPageMenu, "gameMail:page");
        await session.SeedButtonAsync(MailButton, "gameMail:send", ApplicationPageMenu);
        await session.SeedButtonAsync(PlatformPageMenu, "user:page");
        await session.SeedButtonAsync(AccountButton, "user:add", PlatformPageMenu);
        await session.SeedEndpointAsync("api/gameMail/page", false, MailButton);
        await session.SeedEndpointAsync("api/user/page", true, AccountButton);
        return session;
    }

    private static async Task<RoleEntity> FindRoleAsync(IdentityLifecycleSession session, string code)
    {
        return (await LoadRoleByCodeAsync(session, code))!;
    }

    private static async Task<RoleEntity?> LoadRoleByCodeAsync(IdentityLifecycleSession session, string code)
    {
        return await session.Db.Queryable<RoleEntity>().Where(role => role.Code == code).FirstAsync();
    }

    private static async Task<RoleEntity?> LoadRoleAsync(IdentityLifecycleSession session, long roleId)
    {
        return await session.Db.Queryable<RoleEntity>().Where(role => role.Id == roleId).FirstAsync();
    }
}
