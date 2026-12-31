using GameFrameX.Core.Authorization;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Role.Dto;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 应用创建、成员授权、撤权与逐请求判定的行为回归（真实单主库 + 真实服务）。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationMembershipTests : IDisposable
{
    private const long PageMenu = 81001;
    private const long MailButton = 81101;
    private const long OrderButton = 81102;
    private const long AutoWriteButton = 81103;

    private readonly ApplicationTestHost _host = new();

    public ApplicationMembershipTests()
    {
        _host.SeedBusinessUserAsync(ApplicationTestHost.OperatorA, "operator-a").GetAwaiter().GetResult();
        _host.SeedBusinessUserAsync(ApplicationTestHost.OperatorB, "operator-b").GetAwaiter().GetResult();
        _host.SeedBusinessUserAsync(ApplicationTestHost.Member, "member").GetAwaiter().GetResult();
        _host.SeedBusinessUserAsync(ApplicationTestHost.Outsider, "outsider").GetAwaiter().GetResult();
        _host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "root").GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _host.Dispose();
    }

    [Fact]
    public async Task Create_MakesCreatorApplicationAdministratorAndIgnoresCallerSuppliedValues()
    {
        _host.SignIn(ApplicationTestHost.OperatorA);

        var application = await _host.Applications.AddAsync(new AddApplicationRequest
        {
            Id = 12345,
            Name = "激战罗马",
            Code = "ROMA",
            Remark = "主应用",
        });

        Assert.NotEqual(12345, application.Id);
        Assert.Equal("激战罗马", application.Name);
        Assert.Equal("ROMA", application.Code);
        Assert.Equal("主应用", application.Remark);
        Assert.True(application.IsEnabled);
        Assert.True(application.CreatedTime > 0);

        // 创建者身份只取登录态：成员关系落在登录账号上，入参携带的数字不产生任何成员关系。
        Assert.Equal(new[] { await _host.AdministratorTemplateIdAsync() }, await _host.MemberRoleIdsAsync(application.Id, ApplicationTestHost.OperatorA));
        Assert.Empty(await _host.MemberRoleIdsAsync(application.Id, 12345));
    }

    [Fact]
    public async Task Create_DuplicateCode_ReportsExistsAndLeavesNoExtraRow()
    {
        _host.SignIn(ApplicationTestHost.OperatorA);
        await _host.Applications.AddAsync(new AddApplicationRequest { Name = "激战罗马", Code = "ROMA", });

        var exception = await Assert.ThrowsAsync<BusinessException>(() => _host.Applications.AddAsync(new AddApplicationRequest
        {
            Name = "激战罗马二",
            Code = "ROMA",
        }));

        Assert.Equal(CommonErrorCode.RecordAlreadyExists, exception.ErrorCode);
        Assert.Equal(1, await CountApplicationsAsync());
    }

    [Fact]
    public async Task Create_WithoutBuiltInAdministratorTemplate_RollsBackApplication()
    {
        await _host.Db.Deleteable<RoleEntity>().Where(role => role.Code == CommonConst.ApplicationAdministratorRole).ExecuteCommandAsync();
        _host.SignIn(ApplicationTestHost.OperatorA);

        await Assert.ThrowsAnyAsync<Exception>(() => _host.Applications.AddAsync(new AddApplicationRequest
        {
            Name = "激战罗马",
            Code = "ROMA",
        }));

        Assert.Equal(0, await CountApplicationsAsync());
    }

    [Fact]
    public async Task Create_CodeTakenAfterPreCheck_UniqueIndexReportsExistsAndLeavesNoOrphan()
    {
        // 并发创建同一编码时，后到者已通过存在性预检，只能由唯一索引兜底；以预检查不到的软删除行复现该竞争窗口。
        await _host.Db.Insertable(new ApplicationEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Name = "已删除的应用",
            Code = "ROMA",
            IsEnabled = true,
            IsDeleted = true,
        }).ExecuteCommandAsync();
        _host.SignIn(ApplicationTestHost.OperatorA);

        var exception = await Assert.ThrowsAsync<BusinessException>(() => _host.Applications.AddAsync(new AddApplicationRequest
        {
            Name = "激战罗马",
            Code = "ROMA",
        }));

        Assert.Equal(CommonErrorCode.RecordAlreadyExists, exception.ErrorCode);
        Assert.Equal(1, _host.Db.Ado.GetInt("SELECT COUNT(*) FROM application_entity"));
        Assert.Equal(0, _host.Db.Ado.GetInt("SELECT COUNT(*) FROM application_member_entity"));
    }

    [Fact]
    public async Task MyList_OnlyReturnsGrantedApplications_AndZeroGrantIsEmpty()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member, await TemplateAsync("READER_B"));

        _host.SignIn(ApplicationTestHost.Outsider);
        var zero = await _host.Applications.MyListAsync();
        Assert.Empty(zero.Items);
        Assert.Equal(0, zero.Total);

        _host.SignIn(ApplicationTestHost.Member);
        var own = await _host.Applications.MyListAsync();
        Assert.Equal(applicationB, Assert.Single(own.Items).Id);
        Assert.Equal(1, own.Total);
        Assert.True(own.Items[0].IsDefault);
        Assert.DoesNotContain(applicationA, own.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task Grant_OnlyAffectsTargetApplication_AndRejectsMixedBatchWithoutWriting()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        var mailRole = await TemplateAsync("MAIL");
        var platformRole = await _host.Db.Queryable<RoleEntity>().Where(role => role.Code == CommonConst.SysAdminRole).FirstAsync();
        var administratorRole = await _host.AdministratorTemplateIdAsync();
        await GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.OperatorA, administratorRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.OperatorB, administratorRole);

        // B 的管理员不能操作 A 的成员：应用 A 对其等同于不存在。
        _host.SignIn(ApplicationTestHost.OperatorB);
        var crossApplication = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationA,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        }));
        Assert.Equal(CommonErrorCode.NotFound, crossApplication.ErrorCode);

        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        // 批次中混入平台角色：整批原子拒绝，合法的角色也不写入。
        var mixed = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationB,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole, platformRole.Id, },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, mixed.ErrorCode);
        Assert.Empty(await _host.MemberRoleIdsAsync(applicationB, ApplicationTestHost.Member));

        await _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationB,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        });
        Assert.Equal(new[] { mailRole }, await _host.MemberRoleIdsAsync(applicationB, ApplicationTestHost.Member));
        Assert.Empty(await _host.MemberRoleIdsAsync(applicationA, ApplicationTestHost.Member));
    }

    [Fact]
    public async Task Grant_ByAdministrator_CanDelegateLowerTemplateItDoesNotHold()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var mailRole = await TemplateAsync("MAIL");
        var orderRole = await TemplateAsync("ORDER");
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.OperatorA, await _host.AdministratorTemplateIdAsync(), mailRole);

        // 可委派范围：应用管理员在本应用拥有全部动作，可授予自己未持有的较低权限模板。
        _host.SignIn(ApplicationTestHost.OperatorA);
        await _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { orderRole, mailRole },
        });

        Assert.Equal(new[] { mailRole, orderRole }, (await _host.MemberRoleIdsAsync(application, ApplicationTestHost.Member)).OrderBy(id => id));
    }

    [Fact]
    public async Task MemberManagement_ByNonAdministratorMember_IsRejected()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var mailRole = await TemplateAsync("MAIL");
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.OperatorA, mailRole);
        _host.SignIn(ApplicationTestHost.OperatorA);

        var grant = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, grant.ErrorCode);

        var revoke = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.OperatorA, RoleIds = new(),
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, revoke.ErrorCode);
        Assert.Equal(new[] { mailRole }, await _host.MemberRoleIdsAsync(application, ApplicationTestHost.OperatorA));
    }

    [Fact]
    public async Task SuperAdministrator_HoldingReadOnlyTemplate_CannotWriteOrManageMembers()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var mailRole = await TemplateAsync("MAIL", MailButton);
        await _host.SeedButtonAsync(PageMenu, "order:page");
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        await _host.SeedButtonAsync(OrderButton, "gamePlayerOrder:page", PageMenu);
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.SuperAdministrator, mailRole);
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.OperatorA, await _host.AdministratorTemplateIdAsync());
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        await _host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.SuperAdministrator,
            RoleIds = new List<long> { await _host.AdministratorTemplateIdAsync() },
        });
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        // 平台身份不传导到应用：持只读模板的超级管理员只能执行该模板授予的动作。
        var read = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        var write = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gamePlayerOrder/page", BoundMenuIds = new HashSet<long> { OrderButton }, };
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.SuperAdministrator, true, read, application));
        Assert.Equal(ApplicationEndpointDecision.ActionForbidden, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.SuperAdministrator, true, write, application));

        var grant = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, grant.ErrorCode);
        var page = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.PageAsync(new PageApplicationMemberRequest
        {
            ApplicationId = application,
            Page = 1,
            PageSize = 10,
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, page.ErrorCode);
        Assert.Empty(await _host.MemberRoleIdsAsync(application, ApplicationTestHost.Member));
    }

    [Fact]
    public async Task DisabledOrDeletedTemplate_TakesEffectOnNextRequest_AndLeavesMemberPageAndMyList()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        var mailRole = await TemplateAsync("MAIL", MailButton);
        var orderRole = await TemplateAsync("ORDER");
        await GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.Member, mailRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.OperatorA, mailRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.OperatorB, orderRole);
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));

        await _host.Db.Updateable<RoleEntity>()
                    .SetColumns(role => role.IsEnabled == false)
                    .Where(role => role.Id == mailRole)
                    .ExecuteCommandAsync();
        await _host.Db.Updateable<RoleEntity>()
                    .SetColumns(role => role.IsDeleted == true)
                    .Where(role => role.Id == orderRole)
                    .ExecuteCommandAsync();

        // 既有会话：模板停用提交后，下一次请求即失去权限；只剩失效角色的应用对本人等同零授权。
        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));
        _host.SignIn(ApplicationTestHost.Member);
        Assert.Equal(0, (await _host.Applications.MyListAsync()).Total);

        // 成员列表与总数不统计失效角色：只剩失效模板的账号整条消失，仍持有有效模板的账号保留。
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        var pageA = await _host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = applicationA, Page = 1, PageSize = 10, });
        Assert.DoesNotContain(pageA.Items, item => item.UserId == ApplicationTestHost.Member);
        var pageB = await _host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = applicationB, Page = 1, PageSize = 10, });
        Assert.Equal(new[] { ApplicationTestHost.SuperAdministrator }, pageB.Items.Select(item => item.UserId));
        Assert.Equal(1, pageB.Total);
    }

    [Fact]
    public async Task DisabledApplication_TakesEffectOnNextRequest()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.Member, await TemplateAsync("MAIL", MailButton));
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, application));

        await _host.Db.Updateable<ApplicationEntity>()
                    .SetColumns(item => item.IsEnabled == false)
                    .Where(item => item.Id == application)
                    .ExecuteCommandAsync();

        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, application));
        _host.SignIn(ApplicationTestHost.Member);
        Assert.Empty((await _host.Applications.MyListAsync()).Items);
    }

    [Fact]
    public async Task DisabledOrDeletedTemplate_CannotBeGranted()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var disabledRole = await TemplateAsync("DISABLED");
        var deletedRole = await TemplateAsync("DELETED");
        await _host.Db.Updateable<RoleEntity>().SetColumns(role => role.IsEnabled == false).Where(role => role.Id == disabledRole).ExecuteCommandAsync();
        await _host.Db.Updateable<RoleEntity>().SetColumns(role => role.IsDeleted == true).Where(role => role.Id == deletedRole).ExecuteCommandAsync();
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        foreach (var roleId in new[] { disabledRole, deletedRole })
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application,
                UserId = ApplicationTestHost.Member,
                RoleIds = new List<long> { roleId },
            }));
            Assert.Equal(AuthErrorCode.Unauthorized, exception.ErrorCode);
        }

        Assert.Empty(await _host.MemberRoleIdsAsync(application, ApplicationTestHost.Member));
    }

    [Fact]
    public async Task Grant_ToDeletedOrDisabledAccount_IsRejected()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var mailRole = await TemplateAsync("MAIL");
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        foreach (var entry in new[] { new { UserId = ApplicationTestHost.Outsider, Disable = true }, new { UserId = ApplicationTestHost.OperatorB, Disable = false }, })
        {
            var userId = entry.UserId;
            var disable = entry.Disable;
            var user = await _host.Db.Queryable<UserEntity>().FirstAsync(item => item.Id == userId);
            if (disable)
            {
                user.IsEnabled = false;
            }
            else
            {
                user.IsDeleted = true;
            }

            await _host.Db.Updateable(user).UpdateColumns(item => new { item.IsEnabled, item.IsDeleted }).ExecuteCommandAsync();
            var exception = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
            {
                ApplicationId = application,
                UserId = userId,
                RoleIds = new List<long> { mailRole },
            }));
            Assert.Equal(CommonErrorCode.NotFound, exception.ErrorCode);
        }

        Assert.Equal(new[] { ApplicationTestHost.SuperAdministrator }, await _host.Db.Queryable<ApplicationMemberEntity>()
            .Where(member => member.ApplicationId == application).Select(member => member.UserId).ToListAsync());
    }

    [Fact]
    public async Task Grant_IsIdempotentForExistingMembership()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var mailRole = await TemplateAsync("MAIL");
        var request = new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole, mailRole },
        };
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.Member, mailRole);
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        await _host.Members.GrantAsync(request);
        await _host.Members.GrantAsync(request);

        Assert.Equal(new[] { mailRole }, await _host.MemberRoleIdsAsync(application, ApplicationTestHost.Member));
    }

    [Fact]
    public async Task Grant_InsideCallerTransaction_RollsBackWithCaller()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        var role = await TemplateAsync("MAIL");
        using (var session = _host.CreateSession())
        {
            session.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
            await session.Db.Ado.BeginTranAsync();
            try
            {
                await session.Members.GrantAsync(new ApplicationMemberChangeRequest
                {
                    ApplicationId = application,
                    UserId = ApplicationTestHost.Member,
                    RoleIds = new List<long> { role },
                });
                Assert.True(await session.Db.Queryable<ApplicationMemberEntity>()
                    .AnyAsync(member => member.ApplicationId == application && member.UserId == ApplicationTestHost.Member));
            }
            finally
            {
                await session.Db.Ado.RollbackTranAsync();
            }

            Assert.Empty(await _host.MemberRoleIdsAsync(application, ApplicationTestHost.Member));
        }
    }

    [Fact]
    public async Task Revoke_RemovesOnlyTargetApplication_AndTakesEffectOnNextRequest()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        var mailRole = await TemplateAsync("MAIL", MailButton);
        await GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.Member, mailRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member, mailRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.OperatorB, await _host.AdministratorTemplateIdAsync());
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        await _host.SeedButtonAsync(PageMenu, "mail:page");
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);

        // 既有会话：同一个登录态不重新登录，撤权前后各判定一次。
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));

        _host.SignIn(ApplicationTestHost.OperatorB);
        var crossApplication = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationA,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        }));
        Assert.Equal(CommonErrorCode.NotFound, crossApplication.ErrorCode);

        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        await _host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationA,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { mailRole },
        });

        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));
        // 撤销 A 不改变 B：B 的成员关系与应用内动作照常生效。
        Assert.Equal(new[] { mailRole }, await _host.MemberRoleIdsAsync(applicationB, ApplicationTestHost.Member));
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationB));
        // 账号本体不受成员撤销影响。
        Assert.True(await _host.Db.Queryable<UserEntity>().AnyAsync(user => user.Id == ApplicationTestHost.Member));
    }

    [Fact]
    public async Task Revoke_LastAdministratorOfApplication_IsRejected()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        var exception = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.RevokeAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = application,
            UserId = ApplicationTestHost.SuperAdministrator, RoleIds = new(),
        }));

        Assert.Equal(AuthErrorCode.Unauthorized, exception.ErrorCode);
        Assert.NotEmpty(await _host.MemberRoleIdsAsync(application, ApplicationTestHost.SuperAdministrator));
    }

    [Fact]
    public async Task MemberPage_RequiresAdministratorOfTargetApplication()
    {
        var applicationA = await CreateApplicationAsync(ApplicationTestHost.OperatorA, "ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member, await TemplateAsync("READER"));

        _host.SignIn(ApplicationTestHost.OperatorA);
        var page = await _host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = applicationA, Page = 1, PageSize = 10, });
        Assert.Equal("operator-a", Assert.Single(page.Items).Account);

        var hidden = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.PageAsync(new PageApplicationMemberRequest
        {
            ApplicationId = applicationB,
            Page = 1,
            PageSize = 10,
        }));
        Assert.Equal(CommonErrorCode.NotFound, hidden.ErrorCode);

        // 只读成员不是管理员，不能查看本应用成员。
        _host.SignIn(ApplicationTestHost.Member);
        var notAdministrator = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.PageAsync(new PageApplicationMemberRequest
        {
            ApplicationId = applicationB,
            Page = 1,
            PageSize = 10,
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, notAdministrator.ErrorCode);
    }

    [Fact]
    public async Task EndpointCheck_DistinguishesActionsAndNeverCrossesApplications()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        var mailRole = await TemplateAsync("MAIL", MailButton);
        await _host.SeedButtonAsync(PageMenu, "order:page");
        await _host.SeedButtonAsync(OrderButton, "gamePlayerOrder:page", PageMenu);
        var mailEndpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        var orderEndpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gamePlayerOrder/page", BoundMenuIds = new HashSet<long> { OrderButton }, };
        await GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.Member, mailRole);

        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, mailEndpoint, applicationA));
        // 有应用授权但缺动作权：403。
        Assert.Equal(ApplicationEndpointDecision.ActionForbidden, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, orderEndpoint, applicationA));
        // 在 A 的角色不带到 B，也不带到未声明的应用：404。
        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, mailEndpoint, applicationB));
        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, mailEndpoint, null));
    }

    [Fact]
    public async Task EndpointCheck_AutomaticReadsRequireExplicitGrant_AndAutomaticWritesRemainForbidden()
    {
        var application = await _host.SeedApplicationAsync("ROMA");
        await _host.SeedButtonAsync(PageMenu, "order:page");
        await _host.SeedButtonAsync(AutoWriteButton, "permission:auto:gamePlayerOrder:export", PageMenu, hidden: true);
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.Member, await TemplateAsync("PAGE_READER", PageMenu));
        var write = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gamePlayerOrder/export", BoundMenuIds = new HashSet<long> { AutoWriteButton }, };
        var read = new EndpointPermissionEntry { HttpMethod = "GET", RoutePath = "api/gamePlayerOrder/detail", BoundMenuIds = new HashSet<long> { AutoWriteButton }, };

        Assert.Equal(ApplicationEndpointDecision.ActionForbidden, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, write, application));
        Assert.Equal(ApplicationEndpointDecision.ActionForbidden, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, read, application));
        await GrantFromSuperAdministratorAsync(application, ApplicationTestHost.Member, await TemplateAsync("EXPLICIT_READER", AutoWriteButton));
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, read, application));
        Assert.Equal(ApplicationEndpointDecision.ActionForbidden, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, write, application));
    }

    [Fact]
    public async Task EndpointCheck_WithoutAnyApplication_RejectsMissingTarget()
    {
        _host.SignOut();
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gamePlayerOrder/page", };

        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, 1));
    }

    [Fact]
    public async Task SuperAdministrator_NeedsExplicitApplicationGrantForDataAndMemberManagement()
    {
        var applicationA = await CreateApplicationAsync(ApplicationTestHost.OperatorA, "ROMA");
        var applicationB = await CreateApplicationAsync(ApplicationTestHost.OperatorB, "OTHER");
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gamePlayerOrder/page", };
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.SuperAdministrator, true, endpoint, applicationB));
        Assert.Empty((await _host.Applications.MyListAsync()).Items);

        var unheldTemplateRole = await TemplateAsync("MAIL");
        var zeroGrantManage = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationA,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { unheldTemplateRole },
        }));
        Assert.Equal(CommonErrorCode.NotFound, zeroGrantManage.ErrorCode);

        // 创建者将本应用的管理员模板授予超级管理员，平台身份本身不带来应用权限。
        var readerRole = await _host.AdministratorTemplateIdAsync();
        _host.SignIn(ApplicationTestHost.OperatorB);
        await _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationB,
            UserId = ApplicationTestHost.SuperAdministrator,
            RoleIds = new List<long> { readerRole },
        });
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.SuperAdministrator, true, endpoint, applicationB));
        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.SuperAdministrator, true, endpoint, applicationA));
        Assert.Equal(applicationB, Assert.Single((await _host.Applications.MyListAsync()).Items).Id);
    }

    [Fact]
    public async Task PlatformRole_CannotBeBoundAsUserRole_AndTemplateCannotBeGrantedAsPlatformRole()
    {
        var templateRole = await TemplateAsync("MAIL");
        var platformRole = await _host.Db.Queryable<RoleEntity>().Where(role => role.Code == CommonConst.SysAdminRole).FirstAsync();

        var template = await Assert.ThrowsAsync<BusinessException>(() => _host.Users.GrantRoleAsync(new UserRoleRequest
        {
            UserId = ApplicationTestHost.Member,
            RoleIdList = new List<long> { platformRole.Id, templateRole },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, template.ErrorCode);
        Assert.False(await _host.Db.Queryable<UserRoleEntity>().AnyAsync(userRole => userRole.UserId == ApplicationTestHost.Member));

        var ownedApplication = await _host.SeedApplicationAsync("ROMA");
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        var platform = await Assert.ThrowsAsync<BusinessException>(() => _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = ownedApplication,
            UserId = ApplicationTestHost.Member,
            RoleIds = new List<long> { platformRole.Id },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, platform.ErrorCode);
    }

    [Fact]
    public async Task GrantMenu_RejectsUsageMixingAtomically()
    {
        await _host.SeedApplicationAsync("ROMA");
        await _host.SeedButtonAsync(PageMenu, "order:page");
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        await _host.SeedEndpointAsync("POST", "api/gameMail/page", false, MailButton);
        var platformButton = await _host.Db.Queryable<GlobalMenuEntity>().FirstAsync(menu => menu.Key == "systemRole:grantMenu");
        await _host.SeedEndpointAsync("POST", "api/role/grantMenu", true, platformButton.Id);
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        var platformRole = await _host.Db.Queryable<RoleEntity>().Where(role => role.Code == CommonConst.SysAdminRole).FirstAsync();
        var templateRole = await TemplateAsync("TEMPLATE");

        // 平台角色混入应用动作（含其所属页面）：整批拒绝，原有授权不变。
        var before = await _host.Db.Queryable<RoleMenuEntity>().CountAsync(binding => binding.RoleId == platformRole.Id);
        var platformMixed = await Assert.ThrowsAsync<BusinessException>(() => _host.Roles.GrantMenuAsync(new RoleMenuRequest
        {
            Id = platformRole.Id,
            MenuIdList = new List<long> { platformButton.Id, PageMenu, },
        }));
        Assert.Equal(before, await _host.Db.Queryable<RoleMenuEntity>().CountAsync(binding => binding.RoleId == platformRole.Id));

        // 应用角色模板混入平台动作：整批拒绝。
        var templateMixed = await Assert.ThrowsAsync<BusinessException>(() => _host.Roles.GrantMenuAsync(new RoleMenuRequest
        {
            Id = templateRole,
            MenuIdList = new List<long> { MailButton, platformButton.Id, },
        }));
        Assert.Equal(AuthErrorCode.Unauthorized, templateMixed.ErrorCode);
        Assert.False(await _host.Db.Queryable<RoleMenuEntity>().AnyAsync(binding => binding.RoleId == templateRole));

        // 纯应用动作授予模板：成功，ownMenuList 只返回该模板自身的菜单定义。
        await _host.Roles.GrantMenuAsync(new RoleMenuRequest { Id = templateRole, MenuIdList = new List<long> { PageMenu, MailButton, }, });
        Assert.Equal(new[] { PageMenu, MailButton }, (await _host.Roles.GetOwnMenuListAsync(new RoleRequest { Id = templateRole, })).OrderBy(id => id));
    }

    [Fact]
    public async Task DeleteBackOfficeAccount_RevokesEveryApplicationMembership()
    {
        var applicationA = await _host.SeedApplicationAsync("ROMA");
        var applicationB = await _host.SeedApplicationAsync("OTHER");
        await _host.SeedButtonAsync(PageMenu, "mail:page");
        await _host.SeedButtonAsync(MailButton, "gameMail:page", PageMenu);
        var mailRole = await TemplateAsync("MAIL", MailButton);
        await GrantFromSuperAdministratorAsync(applicationA, ApplicationTestHost.Member, mailRole);
        await GrantFromSuperAdministratorAsync(applicationB, ApplicationTestHost.Member, mailRole);
        var endpoint = new EndpointPermissionEntry { HttpMethod = "POST", RoutePath = "api/gameMail/page", BoundMenuIds = new HashSet<long> { MailButton }, };
        Assert.Equal(ApplicationEndpointDecision.Allowed, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);

        await _host.Users.DeleteUserAsync(new DeleteUserRequest { Id = ApplicationTestHost.Member });

        Assert.Empty(await _host.MemberRoleIdsAsync(applicationA, ApplicationTestHost.Member));
        Assert.Empty(await _host.MemberRoleIdsAsync(applicationB, ApplicationTestHost.Member));
        Assert.Equal(ApplicationEndpointDecision.ApplicationNotFound, await _host.Authorization.AuthorizeEndpointAsync(ApplicationTestHost.Member, false, endpoint, applicationA));
    }

    [Fact]
    public async Task UpdateBaseInfo_OnlyChangesLoggedInAccount()
    {
        var outsiderInput = new UpdateBaseInfoRequest
        {
            Id = ApplicationTestHost.Outsider,
            NickName = "被冒改",
            IsEnabled = false,
        };
        _host.SignIn(ApplicationTestHost.Member);

        await _host.Users.UpdateBaseInfoAsync(outsiderInput);

        var outsider = await _host.Db.Queryable<UserEntity>().FirstAsync(user => user.Id == ApplicationTestHost.Outsider);
        var member = await _host.Db.Queryable<UserEntity>().FirstAsync(user => user.Id == ApplicationTestHost.Member);
        Assert.NotEqual("被冒改", outsider.NickName);
        Assert.Equal("被冒改", member.NickName);
        Assert.True(member.IsEnabled);
    }

    private async Task<long> CreateApplicationAsync(long creatorId, string code)
    {
        _host.SignIn(creatorId);
        var application = await _host.Applications.AddAsync(new AddApplicationRequest { Name = code, Code = code, });
        return application.Id;
    }

    private async Task<int> CountApplicationsAsync()
    {
        return _host.Db.Ado.GetInt("SELECT COUNT(*) FROM application_entity");
    }

    private async Task<long> TemplateAsync(string code, params long[] menuIds)
    {
        return await _host.SeedTemplateRoleAsync(code, menuIds);
    }

    private async Task GrantFromSuperAdministratorAsync(long applicationId, long userId, params long[] roleIds)
    {
        _host.SignIn(ApplicationTestHost.SuperAdministrator, superAdministrator: true);
        await _host.Members.GrantAsync(new ApplicationMemberChangeRequest
        {
            ApplicationId = applicationId,
            UserId = userId,
            RoleIds = roleIds.ToList(),
        });
    }
}
