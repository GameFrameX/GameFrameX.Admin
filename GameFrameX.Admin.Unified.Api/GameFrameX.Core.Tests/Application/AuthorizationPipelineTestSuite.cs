using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Core.Localization.Errors;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static GameFrameX.Core.Tests.Application.AuthorizationPipelineDatabase;
using System.Text.Json;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Option;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Hub;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.PlatformJwt;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SignalR;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Enum;
using GameFrameX.Web.Api.ApiRouting;
using GameFrameX.Web.Api.DependencyInjection;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 授权管线断言集合。由 SQLite 与 PostgreSQL 两个具体测试类各跑一遍，断言完全一致。
/// </summary>
public abstract class AuthorizationPipelineTestSuite
{
    private const string HubNegotiateRoute = "/hubs/onlineUser/negotiate";
    private const string UserDeleteRoute = "/api/user/delete";
    private const string UserSetStatusRoute = "/api/user/setStatus";
    private const string BaseInfoRoute = "/api/user/baseInfo";
    private const string CreateApplicationRoute = "/api/application/add";
    private const string MyListRoute = "/api/application/myList";

    protected abstract PipelineFixture Fixture { get; }

    [SkippableFact]
    public async Task PlatformEndpoint_SuperAdministratorAllowed_AndAccountWithoutRoleForbidden()
    {
        using (var client = Fixture.CreateClient())
        {
            Fixture.EnsureAvailable();

            var allowed = await Fixture.SendAsync(client, "/api/role/page", AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true);
            var forbidden = await Fixture.SendAsync(client, "/api/role/page", AuthorizationPipelineDatabase.Outsider);
            using (var anonymous = await client.PostAsync("/api/role/page", new StringContent(string.Empty)))
            {

                Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            }
        }
    }

    [SkippableFact]
    public async Task PlatformEndpoint_GlobalPlatformGrantStaysValid_AndIsNotGivenByApplicationMembership()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            var platformOperator = await Fixture.SendAsync(client, Fixture.PlatformRoute, PlatformOperator);
            var superAdministrator = await Fixture.SendAsync(client, Fixture.PlatformRoute, SuperAdministrator, superAdministrator: true);
            var applicationMemberWithoutPlatformGrant = await Fixture.SendAsync(client, Fixture.PlatformRoute, Member);
            var outsider = await Fixture.SendAsync(client, Fixture.PlatformRoute, Outsider);

            // 全局平台权限按平台角色判定：持权账号与超管放行。
            Assert.Equal(HttpStatusCode.OK, platformOperator.StatusCode);
            Assert.Equal(HttpStatusCode.OK, superAdministrator.StatusCode);
            // 应用成员身份不带来平台权限；零授权账号同样 403（有登录态、缺全局权）。
            Assert.Equal(HttpStatusCode.Forbidden, applicationMemberWithoutPlatformGrant.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);
        }
    }

    [SkippableFact]
    public async Task CreateApplication_IsPlatformScoped_AndCreatorBecomesAdministrator()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            var forbidden = await Fixture.SendAsync(client, CreateApplicationRoute, Outsider, new { Name = "无权创建", Code = "FORBIDDEN", });
            var created = await Fixture.SendAsync(client, CreateApplicationRoute, PlatformOperator, new { Name = "平台账号自建", Code = "SELF" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), });
            var document = JsonSerializer.Deserialize<JsonElement>(await created.Content.ReadAsStringAsync());

            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            var applicationId = document.GetProperty("data").GetProperty("id").GetInt64();
            Assert.Equal(new[] { await Fixture.AdministratorTemplateIdAsync() }, await database.MemberRoleIdsAsync(applicationId, PlatformOperator));
        }
    }

    [SkippableFact]
    public async Task PersonalOperations_RequireLoginOnly_AndStayValidForZeroGrantAccount()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            using (var anonymous = await client.PostAsync(MyListRoute, new StringContent(string.Empty)))
            {
                var zero = await Fixture.ReadDataAsync(client, HttpMethod.Post, MyListRoute, Outsider);
                var member = await Fixture.ReadDataAsync(client, HttpMethod.Post, MyListRoute, Member);
                using (var baseInfo = await Fixture.SendAsync(client, HttpMethod.Get, BaseInfoRoute, Outsider))
                {
                    var baseInfoDocument = JsonSerializer.Deserialize<JsonElement>(await baseInfo.Content.ReadAsStringAsync());

                    Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
                    Assert.Equal(0, zero.GetProperty("total").GetInt32());
                    Assert.Equal(0, zero.GetProperty("items").GetArrayLength());
                    Assert.Equal(2, member.GetProperty("total").GetInt32());
                    Assert.Equal(new[] { Fixture.ApplicationA, Fixture.ApplicationB }.Order(), member.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()).Order());
                    // 本人信息只作用于登录账号本人：零授权账号照常读取自己的资料。
                    Assert.Equal(HttpStatusCode.OK, baseInfo.StatusCode);
                    Assert.Equal(Outsider, baseInfoDocument.GetProperty("data").GetProperty("id").GetInt64());
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("en-US", "Not found")]
    [InlineData("zh-CN", "没有找到")]
    public async Task ApplicationDenials_MatchRequestedLanguage(string language, string message)
    {
        using (var client = Fixture.CreateClient())
        {
            Fixture.EnsureAvailable();
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
            foreach (var target in new long?[] { null, 123456789, Fixture.ApplicationB })
            {
                using (var response = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.SuperAdministrator,
                    superAdministrator: true, applicationId: target))
                {
                    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                    var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                    Assert.Equal(20000001, body.GetProperty("code").GetInt32());
                    Assert.Equal(message, body.GetProperty("message").GetString());
                    Assert.Equal(JsonValueKind.Null, body.GetProperty("data").ValueKind);
                }
            }
        }
    }

    [SkippableFact]
    public async Task ApplicationEndpoint_RequiresExplicitApplicationGrant_ForEveryAccountIncludingSuperAdministrator()
    {
        using (var client = Fixture.CreateClient())
        {
            Fixture.EnsureAvailable();

            var withoutTarget = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true);
            var unknownTarget = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true, applicationId: 123456789);
            var notMember = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true, applicationId: Fixture.ApplicationB);

            Assert.Equal(await Fixture.NotFoundResponseAsync(withoutTarget), await withoutTarget.Content.ReadAsStringAsync());
            Assert.Equal(await Fixture.NotFoundResponseAsync(unknownTarget), await unknownTarget.Content.ReadAsStringAsync());
            Assert.Equal(await Fixture.NotFoundResponseAsync(notMember), await notMember.Content.ReadAsStringAsync());
        }
    }

    [SkippableFact]
    public async Task ApplicationEndpoint_DistinguishesMissingActionFromMissingGrant()
    {
        using (var client = Fixture.CreateClient())
        {
            Fixture.EnsureAvailable();

            var withAction = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.Member, applicationId: Fixture.ApplicationA);
            var withoutAction = await Fixture.SendAsync(client, Fixture.MailRoute, AuthorizationPipelineDatabase.Member, applicationId: Fixture.ApplicationB);
            var noGrant = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.Outsider, applicationId: Fixture.ApplicationA);
            var noTarget = await Fixture.SendAsync(client, Fixture.PageRoute, AuthorizationPipelineDatabase.Member);

            Assert.Equal(HttpStatusCode.OK, withAction.StatusCode);
            // 已是应用成员但缺动作权：403。
            Assert.Equal(HttpStatusCode.Forbidden, withoutAction.StatusCode);
            // 非成员与缺目标应用：与目标不存在一致。
            Assert.Equal(await Fixture.NotFoundResponseAsync(noGrant), await noGrant.Content.ReadAsStringAsync());
            Assert.Equal(await Fixture.NotFoundResponseAsync(noTarget), await noTarget.Content.ReadAsStringAsync());
        }
    }

    [SkippableFact]
    public async Task LoginModeDeclaration_FollowsTheSameApplicationAndPlatformChecks()
    {
        using (var client = Fixture.CreateClient())
        {
            Fixture.EnsureAvailable();
            // 登录模式只描述会话来源，PC、APP 与无声明的旧会话均不能扩大授权。
            foreach (var loginMode in new LoginModeEnum?[] { null, LoginModeEnum.PC, LoginModeEnum.APP })
            {
                using (var superAdministratorWithoutGrant = await Fixture.SendAsync(client, Fixture.PageRoute, SuperAdministrator, superAdministrator: true, applicationId: Fixture.ApplicationB, loginMode: loginMode))
                {
                    using (var memberWithAction = await Fixture.SendAsync(client, Fixture.PageRoute, Member, applicationId: Fixture.ApplicationA, loginMode: loginMode))
                    {
                        using (var memberWithoutAction = await Fixture.SendAsync(client, Fixture.MailRoute, Member, applicationId: Fixture.ApplicationB, loginMode: loginMode))
                        {
                            using (var outsiderOnPlatformEndpoint = await Fixture.SendAsync(client, Fixture.PlatformRoute, Outsider, loginMode: loginMode))
                            {
                                using (var outsiderPersonalList = await Fixture.SendAsync(client, MyListRoute, Outsider, loginMode: loginMode))
                                {

                                    Assert.Equal(HttpStatusCode.NotFound, superAdministratorWithoutGrant.StatusCode);
                                    Assert.Equal(await Fixture.NotFoundResponseAsync(superAdministratorWithoutGrant), await superAdministratorWithoutGrant.Content.ReadAsStringAsync());
                                    Assert.Equal(HttpStatusCode.OK, memberWithAction.StatusCode);
                                    Assert.Equal(HttpStatusCode.Forbidden, memberWithoutAction.StatusCode);
                                    Assert.Equal(HttpStatusCode.Forbidden, outsiderOnPlatformEndpoint.StatusCode);
                                    Assert.Equal(HttpStatusCode.OK, outsiderPersonalList.StatusCode);
                                    var personalList = JsonSerializer.Deserialize<JsonElement>(await outsiderPersonalList.Content.ReadAsStringAsync());
                                    Assert.Equal(0, personalList.GetProperty("data").GetProperty("total").GetInt32());
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task Revocation_TakesEffectOnExistingSessionNextRequest_AndLeavesOtherAccountsUntouched()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            await database.SeedMembershipAsync(Fixture.ApplicationA, Outsider, Fixture.MailRole);
            try
            {
                // 同一个登录身份（同一客户端、不重新登录）在授权与撤权之间连续请求。
                var granted = await Fixture.SendAsync(client, Fixture.PageRoute, Outsider, applicationId: Fixture.ApplicationA);
                await database.RevokeMembershipAsync(Fixture.ApplicationA, Outsider);
                var afterRevoke = await Fixture.SendAsync(client, Fixture.PageRoute, Outsider, applicationId: Fixture.ApplicationA);
                var otherAccount = await Fixture.SendAsync(client, Fixture.PageRoute, Member, applicationId: Fixture.ApplicationA);

                Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
                Assert.Equal(await Fixture.NotFoundResponseAsync(afterRevoke), await afterRevoke.Content.ReadAsStringAsync());
                // 撤销不影响其他账号在该应用的授权。
                Assert.Equal(HttpStatusCode.OK, otherAccount.StatusCode);
            }
            finally
            {
                await database.RevokeMembershipAsync(Fixture.ApplicationA, Outsider);
            }
        }
    }

    [SkippableFact]
    public async Task ReadOnlySuperAdministrator_IsCheckedAgainstApplicationActions()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            await database.SeedMembershipAsync(Fixture.ApplicationA, SuperAdministrator, Fixture.ReaderRole);
            try
            {
                var allowedByRole = await Fixture.SendAsync(client, Fixture.PageRoute, SuperAdministrator, superAdministrator: true, applicationId: Fixture.ApplicationA);
                var withoutAction = await Fixture.SendAsync(client, Fixture.MailRoute, SuperAdministrator, superAdministrator: true, applicationId: Fixture.ApplicationA);

                // 只读超管：成员角色覆盖的动作放行，角色未覆盖的动作 403（平台身份不放大应用内权限）。
                Assert.Equal(HttpStatusCode.OK, allowedByRole.StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, withoutAction.StatusCode);
            }
            finally
            {
                await database.RevokeMembershipAsync(Fixture.ApplicationA, SuperAdministrator);
            }
        }
    }

    [SkippableFact]
    public async Task MemberManagement_IsCheckedInsideService_NotByApplicationHeader()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            var roleIds = new { applicationId = Fixture.ApplicationB, userId = Outsider, roleIds = new[] { Fixture.MailRole }, };

            // 超级管理员不是 B 的成员：即使带着目标应用请求头也不能管理 B 的成员，响应与目标不存在一致。
            var zeroGrant = await Fixture.SendAsync(client, "/api/applicationMember/grant", SuperAdministrator, roleIds, superAdministrator: true, applicationId: Fixture.ApplicationB);
            var page = await Fixture.SendAsync(client, "/api/applicationMember/page", OperatorA, new { applicationId = Fixture.ApplicationB, page = 1, pageSize = 10, });
            var document = JsonSerializer.Deserialize<JsonElement>(await page.Content.ReadAsStringAsync());
            var accounts = document.GetProperty("data").GetProperty("items").EnumerateArray()
                                   .Select(item => item.GetProperty("account").GetString()).OrderBy(item => item).ToArray();

            Assert.True(zeroGrant.StatusCode == HttpStatusCode.NotFound, await zeroGrant.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            // 应用管理员看得到本应用全部成员；被拒绝的授予没有留下任何成员关系。
            Assert.Equal(new[] { "member", "operator-a", }, accounts);
            Assert.Empty(await database.MemberRoleIdsAsync(Fixture.ApplicationB, Outsider));
        }
    }

    [SkippableTheory]
    [InlineData("grant")]
    [InlineData("revoke")]
    [InlineData("page")]
    [InlineData("grantableRoles")]
    public async Task MemberApis_ReturnNotFoundForMissingMembership_AndForbiddenForReadOnlyMembers(string action)
    {
        using (var client = Fixture.CreateClient())
        {
            var route = "/api/applicationMember/" + action;
            foreach (var applicationId in new[] { Fixture.ApplicationA, long.MaxValue, 0L })
            {
                using (var response = await Fixture.SendAsync(client, route, Outsider,
                    new { applicationId, userId = Outsider, roleIds = new[] { Fixture.ReaderRole }, page = 1, pageSize = 10 },
                    applicationId: Fixture.ApplicationB))
                {
                    Assert.Equal(await Fixture.NotFoundResponseAsync(response), await response.Content.ReadAsStringAsync());
                }
            }

            await Fixture.Database.SeedMembershipAsync(Fixture.ApplicationA, SuperAdministrator, Fixture.ReaderRole);
            try
            {
                foreach (var entry in new[] { new { UserId = Member, SuperAdministrator = false }, new { UserId = SuperAdministrator, SuperAdministrator = true } })
                {
                    var userId = entry.UserId;
                    var superAdministrator = entry.SuperAdministrator;
                    using (var response = await Fixture.SendAsync(client, route, userId,
                        new { applicationId = Fixture.ApplicationA, userId = Outsider, roleIds = new[] { Fixture.ReaderRole }, page = 1, pageSize = 10 },
                        superAdministrator: superAdministrator))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                        var envelope = await response.Content.ReadFromJsonAsync<JsonElement>();
                        Assert.Equal((int)AuthErrorCode.Unauthorized, envelope.GetProperty("code").GetInt32());
                        Assert.False(envelope.TryGetProperty("errorCode", out _));
                    }
                }
            }
            finally
            {
                await Fixture.Database.RevokeMembershipAsync(Fixture.ApplicationA, SuperAdministrator);
            }
        }
    }

    /// <summary>通过 MVC 读取原始 JSON，显式空数组才可撤销全部角色；每次写入后逐应用核对完整持有集合。</summary>
    [SkippableFact]
    public async Task RoleBatchJson_RequiresExplicitRoleIdsForEveryMutation()
    {
        using (var client = Fixture.CreateClient())
        {
            var db = Fixture.Database;
            var a = Fixture.ApplicationA;
            var b = Fixture.ApplicationB;
            var role = Fixture.ReaderRole;
            await db.SeedMembershipAsync(a, Outsider, role);
            await db.SeedMembershipAsync(b, Outsider, role);
            async Task AssertRoles(bool granted)
            {
                var rows = await db.Db.Queryable<GameFrameX.Entity.Business.ApplicationMemberEntity>()
                    .Where(row => row.UserId == Outsider).OrderBy(row => row.RoleId).ToListAsync();
                Assert.Equal(granted ? new[] { role } : Array.Empty<long>(), rows.Where(row => row.ApplicationId == a).Select(row => row.RoleId));
                Assert.Equal(new[] { role }, rows.Where(row => row.ApplicationId == b).Select(row => row.RoleId));
            }

            async Task Change(string action, long[]? roles, bool omit, bool success)
            {
                var payload = new Dictionary<string, object?> { ["applicationId"] = a, ["userId"] = Outsider };
                if (!omit) { payload["roleIds"] = roles; }
                using (var response = await Fixture.SendAsync(client, "/api/applicationMember/" + action, OperatorA, payload))
                {
                    Assert.True((int)response.StatusCode < 500);
                    var envelope = await response.Content.ReadFromJsonAsync<JsonElement>();
                    Assert.Equal(success, response.IsSuccessStatusCode && envelope.GetProperty("code").GetInt32() == 0);
                }
            }

            try
            {
                foreach (var action in new[] { "grant", "revoke" })
                {
                    await Change(action, null, true, false);
                    await AssertRoles(true);
                    foreach (var roles in new long[]?[] { null, new long[] { 0 }, new[] { role, -1L } })
                    {
                        await Change(action, roles, false, false);
                        await AssertRoles(true);
                    }
                }
                await Change("grant", Array.Empty<long>(), false, false);
                await AssertRoles(true);
                foreach (var roles in new[] { new[] { role, role }, Array.Empty<long>() })
                {
                    await Change("revoke", roles, false, true);
                    await AssertRoles(false);
                    await Change("grant", new[] { role, role }, false, true);
                    await AssertRoles(true);
                }
            }
            finally
            {
                await db.RevokeMembershipAsync(a, Outsider);
                await db.RevokeMembershipAsync(b, Outsider);
            }
        }
    }

    [SkippableFact]
    public async Task GrantableRoles_OrdinaryAdministratorDiscoversOthersTemplate_GrantsAndRevokesOnlyTargetApplication()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            var roleId = await database.SeedRoleAsync("DISCOVER-" + Guid.NewGuid().ToString("N"), RoleUsageEnum.ApplicationTemplate, false, ReaderButton);
            await database.Db.Updateable<GameFrameX.Entity.Business.RoleEntity>()
                .SetColumns(role => role.CreatedId == PlatformOperator).Where(role => role.Id == roleId).ExecuteCommandAsync();
            try
            {
                using (var candidates = await Fixture.SendAsync(client, "/api/applicationMember/grantableRoles", OperatorA,
                    new { applicationId = Fixture.ApplicationA }, applicationId: Fixture.ApplicationB))
                {
                    Assert.Equal(HttpStatusCode.OK, candidates.StatusCode);
                    var items = (await candidates.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
                    var discovered = Assert.Single(items.EnumerateArray().Where(item => item.GetProperty("id").GetInt64() == roleId));
                    Assert.Equal(new[] { "id", "name" }, discovered.EnumerateObject().Select(property => property.Name).OrderBy(name => name).ToArray());
                    var discoveredRoleId = discovered.GetProperty("id").GetInt64();
                    foreach (var applicationId in new[] { Fixture.ApplicationA, Fixture.ApplicationB })
                    {
                        using (var grant = await Fixture.SendAsync(client, "/api/applicationMember/grant", OperatorA,
                            new { applicationId, userId = Outsider, roleIds = new[] { discoveredRoleId } }))
                        {
                            Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
                            using (var allowed = await Fixture.SendAsync(client, Fixture.PageRoute, Outsider, applicationId: applicationId))
                            {
                                Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
                            }
                        }
                    }

                    using (var page = await Fixture.SendAsync(client, "/api/applicationMember/page", OperatorA,
                        new { applicationId = Fixture.ApplicationA, page = 1, pageSize = 100 }))
                    {
                        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                        var member = Assert.Single((await page.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("items")
                            .EnumerateArray().Where(item => item.GetProperty("userId").GetInt64() == Outsider));
                        Assert.Contains(member.GetProperty("roles").EnumerateArray(), role => role.GetProperty("id").GetInt64() == discoveredRoleId);
                        using (var revoke = await Fixture.SendAsync(client, "/api/applicationMember/revoke", OperatorA,
                            new { applicationId = Fixture.ApplicationA, userId = Outsider, roleIds = new[] { discoveredRoleId } }))
                        {
                            Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
                            using (var revoked = await Fixture.SendAsync(client, Fixture.PageRoute, Outsider, applicationId: Fixture.ApplicationA))
                            {
                                Assert.Equal(await Fixture.NotFoundResponseAsync(revoked), await revoked.Content.ReadAsStringAsync());
                                using (var retained = await Fixture.SendAsync(client, Fixture.PageRoute, Outsider, applicationId: Fixture.ApplicationB))
                                {
                                    Assert.Equal(HttpStatusCode.OK, retained.StatusCode);
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                await database.RevokeMembershipAsync(Fixture.ApplicationA, Outsider);
                await database.RevokeMembershipAsync(Fixture.ApplicationB, Outsider);
                await database.Db.Deleteable<GameFrameX.Entity.Business.RoleMenuEntity>().Where(row => row.RoleId == roleId).ExecuteCommandAsync();
                await database.Db.Deleteable<GameFrameX.Entity.Business.RoleEntity>().Where(role => role.Id == roleId).ExecuteCommandAsync();
            }
        }
    }

    [SkippableFact]
    public async Task GrantableRoles_ExcludesPlatformDisabledAndDeletedTemplates_AndGrantRevalidatesSelection()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            var template = await database.SeedRoleAsync("STALE-" + Guid.NewGuid().ToString("N"), RoleUsageEnum.ApplicationTemplate, false, ReaderButton);
            var disabled = await database.SeedRoleAsync("DISABLED-" + Guid.NewGuid().ToString("N"), RoleUsageEnum.ApplicationTemplate, false, ReaderButton);
            var deleted = await database.SeedRoleAsync("DELETED-" + Guid.NewGuid().ToString("N"), RoleUsageEnum.ApplicationTemplate, false, ReaderButton);
            var platform = await database.SeedRoleAsync("PLATFORM-" + Guid.NewGuid().ToString("N"), RoleUsageEnum.Platform, false, ReaderButton);
            var roleIds = new[] { template, disabled, deleted, platform };
            try
            {
                await database.Db.Updateable<GameFrameX.Entity.Business.RoleEntity>().SetColumns(role => role.IsEnabled == false).Where(role => role.Id == disabled).ExecuteCommandAsync();
                await database.Db.Updateable<GameFrameX.Entity.Business.RoleEntity>().SetColumns(role => role.IsDeleted == true).Where(role => role.Id == deleted).ExecuteCommandAsync();
                using (var candidates = await Fixture.SendAsync(client, "/api/applicationMember/grantableRoles", OperatorA, new { applicationId = Fixture.ApplicationA }))
                {
                    Assert.Equal(HttpStatusCode.OK, candidates.StatusCode);
                    var ids = (await candidates.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").EnumerateArray().Select(item => item.GetProperty("id").GetInt64()).ToArray();
                    Assert.Contains(template, ids);
                    Assert.DoesNotContain(disabled, ids);
                    Assert.DoesNotContain(deleted, ids);
                    Assert.DoesNotContain(platform, ids);
                    await database.Db.Updateable<GameFrameX.Entity.Business.RoleEntity>().SetColumns(role => role.IsEnabled == false).Where(role => role.Id == template).ExecuteCommandAsync();
                    foreach (var roleId in roleIds)
                    {
                        using (var rejected = await Fixture.SendAsync(client, "/api/applicationMember/grant", OperatorA,
                            new { applicationId = Fixture.ApplicationA, userId = Outsider, roleIds = new[] { roleId } }))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
                            Assert.Equal((int)AuthErrorCode.Unauthorized, (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetInt32());
                        }
                    }

                    using (var absentAccount = await Fixture.SendAsync(client, "/api/applicationMember/grant", OperatorA,
                        new { applicationId = Fixture.ApplicationA, userId = long.MaxValue, roleIds = new[] { Fixture.ReaderRole } }))
                    {
                        Assert.Equal(await Fixture.NotFoundResponseAsync(absentAccount), await absentAccount.Content.ReadAsStringAsync());
                        using (var lastAdministrator = await Fixture.SendAsync(client, "/api/applicationMember/revoke", OperatorA,
                            new { applicationId = Fixture.ApplicationA, userId = OperatorA, roleIds = Array.Empty<long>() }))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, lastAdministrator.StatusCode);
                            Assert.Equal((int)AuthErrorCode.Unauthorized, (await lastAdministrator.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetInt32());
                            Assert.Empty(await database.MemberRoleIdsAsync(Fixture.ApplicationA, Outsider));
                        }
                    }
                }
            }
            finally
            {
                await database.Db.Deleteable<GameFrameX.Entity.Business.RoleMenuEntity>().Where(row => roleIds.Contains(row.RoleId)).ExecuteCommandAsync();
                await database.Db.Deleteable<GameFrameX.Entity.Business.RoleEntity>().Where(role => roleIds.Contains(role.Id)).ExecuteCommandAsync();
            }
        }
    }

    [SkippableFact]
    public async Task DeletedAccount_ExistingSessionIsRejectedFromEveryProtectedEntryPoint()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            // 既有会话在删号前可达：仅需登录、应用级、平台级（403 说明已进入平台判定而非 401）与网站 Hub 入口。
            var listBefore = await Fixture.SendAsync(client, MyListRoute, DeletedAccount);
            var applicationBefore = await Fixture.SendAsync(client, Fixture.PageRoute, DeletedAccount, applicationId: Fixture.ApplicationA);
            var platformBefore = await Fixture.SendAsync(client, Fixture.PlatformRoute, DeletedAccount);
            var hubBefore = await Fixture.SendAsync(client, HubNegotiateRoute, DeletedAccount);
            var deleted = await Fixture.SendAsync(client, UserDeleteRoute, SuperAdministrator, new { id = DeletedAccount, }, superAdministrator: true);

            // 同一身份的下一批请求：不重新登录、令牌声明不变。
            var listAfter = await Fixture.SendAsync(client, MyListRoute, DeletedAccount);
            var applicationAfter = await Fixture.SendAsync(client, Fixture.PageRoute, DeletedAccount, applicationId: Fixture.ApplicationA);
            var platformAfter = await Fixture.SendAsync(client, Fixture.PlatformRoute, DeletedAccount);
            var hubAfter = await Fixture.SendAsync(client, HubNegotiateRoute, DeletedAccount);
            var publicProtocol = await Fixture.SendAsync(client, Fixture.PublicRoute, DeletedAccount);
            var otherAccount = await Fixture.SendAsync(client, Fixture.PageRoute, Member, applicationId: Fixture.ApplicationA);

            Assert.Equal(HttpStatusCode.OK, listBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, applicationBefore.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, platformBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, hubBefore.StatusCode);
            Assert.True(deleted.StatusCode == HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
            // 平台删号在同一事务内作废了该账号的全部应用成员授权。
            Assert.Empty(await database.MemberRoleIdsAsync(Fixture.ApplicationA, DeletedAccount));

            Assert.Equal(HttpStatusCode.Unauthorized, listAfter.StatusCode);
            Assert.Equal(await PipelineFixture.UnauthorizedResponseAsync(listAfter), await listAfter.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Unauthorized, applicationAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, platformAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, hubAfter.StatusCode);
            // 匿名协议不纳入主体失效校验：同一身份访问公开端点仍是公开响应。
            Assert.Equal(HttpStatusCode.OK, publicProtocol.StatusCode);
            Assert.Equal(HttpStatusCode.OK, otherAccount.StatusCode);
        }
    }

    [SkippableFact]
    public async Task DisabledAccount_ExistingSessionIsRejectedFromEveryProtectedEntryPoint()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            var listBefore = await Fixture.SendAsync(client, MyListRoute, DisabledAccount);
            var hubBefore = await Fixture.SendAsync(client, HubNegotiateRoute, DisabledAccount);
            var disabled = await Fixture.SendAsync(client, UserSetStatusRoute, SuperAdministrator, new { id = DisabledAccount, isEnabled = false, }, superAdministrator: true);

            var listAfter = await Fixture.SendAsync(client, MyListRoute, DisabledAccount);
            var applicationAfter = await Fixture.SendAsync(client, Fixture.PageRoute, DisabledAccount, applicationId: Fixture.ApplicationA);
            var platformAfter = await Fixture.SendAsync(client, Fixture.PlatformRoute, DisabledAccount);
            var hubAfter = await Fixture.SendAsync(client, HubNegotiateRoute, DisabledAccount);

            Assert.Equal(HttpStatusCode.OK, listBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, hubBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, listAfter.StatusCode);
            Assert.Equal(await PipelineFixture.UnauthorizedResponseAsync(listAfter), await listAfter.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Unauthorized, applicationAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, platformAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, hubAfter.StatusCode);
        }
    }

    [SkippableFact]
    public async Task DeletedSuperAdministrator_ExistingSessionIsRejectedFromEveryProtectedEntryPoint()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;

            var platformBefore = await Fixture.SendAsync(client, Fixture.PlatformRoute, DeletedSuperAdministrator, superAdministrator: true);
            var hubBefore = await Fixture.SendAsync(client, HubNegotiateRoute, DeletedSuperAdministrator, superAdministrator: true);
            await database.RemoveSuperAdministratorAsync(DeletedSuperAdministrator);

            var listAfter = await Fixture.SendAsync(client, MyListRoute, DeletedSuperAdministrator, superAdministrator: true);
            var platformAfter = await Fixture.SendAsync(client, Fixture.PlatformRoute, DeletedSuperAdministrator, superAdministrator: true);
            var hubAfter = await Fixture.SendAsync(client, HubNegotiateRoute, DeletedSuperAdministrator, superAdministrator: true);

            Assert.Equal(HttpStatusCode.OK, platformBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, hubBefore.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, listAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, platformAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, hubAfter.StatusCode);
        }
    }

    [SkippableFact]
    public async Task DeletedAccount_RealBearerToken_AndTokenRefresh_AreRejectedOnNextRequest()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            // 真实平台 JWT 签发服务（与登录同一签发入口）签发的访问令牌与刷新令牌。
            var accessToken = await Fixture.IssueAccessTokenAsync(TokenAccount, superAdministrator: false);
            var expiredAccessToken = await Fixture.IssueAccessTokenAsync(TokenAccount, superAdministrator: false, expired: true);
            var refreshToken = await Fixture.IssueRefreshTokenAsync(expiredAccessToken);

            var applicationBefore = await Fixture.SendWithTokenAsync(client, Fixture.PageRoute, accessToken, applicationId: Fixture.ApplicationA);
            var hubBefore = await Fixture.SendWithTokenAsync(client, HubNegotiateRoute, accessToken);
            // 访问令牌已过期 + 刷新令牌：宿主在授权处理器内以刷新令牌换发新访问令牌后继续判定。
            var refreshedBefore = await Fixture.SendWithTokenAsync(client, Fixture.PageRoute, expiredAccessToken, refreshToken, Fixture.ApplicationA);
            var deleted = await Fixture.SendAsync(client, UserDeleteRoute, SuperAdministrator, new { id = TokenAccount, }, superAdministrator: true);

            var listAfter = await Fixture.SendWithTokenAsync(client, MyListRoute, accessToken);
            var applicationAfter = await Fixture.SendWithTokenAsync(client, Fixture.PageRoute, accessToken, applicationId: Fixture.ApplicationA);
            var platformAfter = await Fixture.SendWithTokenAsync(client, Fixture.PlatformRoute, accessToken);
            var hubAfter = await Fixture.SendWithTokenAsync(client, HubNegotiateRoute, accessToken);
            var refreshedAfter = await Fixture.SendWithTokenAsync(client, Fixture.PageRoute, expiredAccessToken, refreshToken, Fixture.ApplicationA);

            Assert.Equal(HttpStatusCode.OK, applicationBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, hubBefore.StatusCode);
            Assert.Equal(HttpStatusCode.OK, refreshedBefore.StatusCode);
            Assert.False(string.IsNullOrEmpty(refreshedBefore.Headers.GetValues("access-token").SingleOrDefault()), "删号前的刷新应换发新访问令牌");
            Assert.True(deleted.StatusCode == HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Unauthorized, listAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, applicationAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, platformAfter.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, hubAfter.StatusCode);
            // 换发路径同样被主体校验拦下：刷新换发照常发生，但请求仍按未登录拒绝。
            Assert.False(string.IsNullOrEmpty(refreshedAfter.Headers.GetValues("access-token").SingleOrDefault()), "删号后的刷新换发仍会发生");
            Assert.Equal(HttpStatusCode.Unauthorized, refreshedAfter.StatusCode);
        }
    }

    /// <summary>
    /// 存量种子形态：账号启用列为 SQL NULL（登录代码只把显式 false 视为停用）。这类合法账号的会话必须照常通过主体校验，
    /// 显式停用后才按未登录拒绝；业务账号与超管账号、仅需登录与平台级入口、APP 登录模式声明一并覆盖。
    /// </summary>
    [SkippableFact]
    public async Task LegacyNullEnabledAccounts_StayValid_UntilExplicitlyDisabled()
    {
        using (var client = Fixture.CreateClient())
        {
            var database = Fixture.Database;
            await database.SeedBusinessUserAsync(LegacyNullEnabledAccount, "legacy-null-enabled");
            await database.SeedSuperAdministratorAsync(LegacyNullEnabledSuperAdministrator, "legacy-null-root");
            await database.ResetEnabledToNullAsync(superAdministrator: false, LegacyNullEnabledAccount);
            await database.ResetEnabledToNullAsync(superAdministrator: true, LegacyNullEnabledSuperAdministrator);

            var accountList = await Fixture.SendAsync(client, MyListRoute, LegacyNullEnabledAccount);
            var accountPlatform = await Fixture.SendAsync(client, Fixture.PlatformRoute, LegacyNullEnabledAccount, loginMode: LoginModeEnum.APP);
            var accountHub = await Fixture.SendAsync(client, HubNegotiateRoute, LegacyNullEnabledAccount);
            var rootList = await Fixture.SendAsync(client, MyListRoute, LegacyNullEnabledSuperAdministrator, superAdministrator: true);
            var rootPlatform = await Fixture.SendAsync(client, Fixture.PlatformRoute, LegacyNullEnabledSuperAdministrator, superAdministrator: true, loginMode: LoginModeEnum.APP);
            var rootHub = await Fixture.SendAsync(client, HubNegotiateRoute, LegacyNullEnabledSuperAdministrator, superAdministrator: true);

            Assert.Equal(HttpStatusCode.OK, accountList.StatusCode);
            // 平台级入口返回 403 而非 401：主体有效，只是缺全局权限。
            Assert.Equal(HttpStatusCode.Forbidden, accountPlatform.StatusCode);
            Assert.Equal(HttpStatusCode.OK, accountHub.StatusCode);
            Assert.Equal(HttpStatusCode.OK, rootList.StatusCode);
            Assert.Equal(HttpStatusCode.OK, rootPlatform.StatusCode);
            Assert.Equal(HttpStatusCode.OK, rootHub.StatusCode);

            await database.DisableAccountAsync(superAdministrator: false, LegacyNullEnabledAccount);
            await database.DisableAccountAsync(superAdministrator: true, LegacyNullEnabledSuperAdministrator);

            var disabledAccount = await Fixture.SendAsync(client, MyListRoute, LegacyNullEnabledAccount);
            var disabledRoot = await Fixture.SendAsync(client, Fixture.PlatformRoute, LegacyNullEnabledSuperAdministrator, superAdministrator: true);

            Assert.Equal(HttpStatusCode.Unauthorized, disabledAccount.StatusCode);
            Assert.Equal(await PipelineFixture.UnauthorizedResponseAsync(disabledAccount), await disabledAccount.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Unauthorized, disabledRoot.StatusCode);
        }
    }

    [SkippableFact]
    public async Task ForbiddenHandler_DoesNotOverwriteResponseAlreadyStartedByApplicationDenial()
    {
        using (var client = Fixture.CreateClient())
        {
            var token = await Fixture.IssueAccessTokenAsync(SuperAdministrator, superAdministrator: true);
            // 必须通过 Kestrel 写出响应：DefaultHttpContext 的内存响应不会在 WriteAsync 后变成 HasStarted。
            using (var response = await Fixture.SendWithTokenAsync(client, Fixture.PageRoute, token, applicationId: Fixture.ApplicationB))
            {

                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Equal(await Fixture.NotFoundResponseAsync(response), await response.Content.ReadAsStringAsync());
            }
        }
    }

    /// <summary>
    /// 管线夹具：真实服务容器 + 真实控制器约定 + 真实授权策略 + 真实端点目录同步 + 真实网站 Hub 端点，库内预置两个应用、角色与账号。
    /// 登录态方案为「测试请求头方案 + 真实 JWT Bearer 方案」并存于同一授权策略：前者还原已通过令牌校验的身份声明，后者走真实平台 JWT 验签。
    /// </summary>
    public class PipelineFixture : IAsyncLifetime
    {
        private readonly PostgresTestDatabase? _postgres;
        private readonly string _unavailableReason = string.Empty;
        private AuthorizationPipelineDatabase? _database;

        protected PipelineFixture(bool usePostgres = false, string databasePrefix = "gfx_test")
        {
            PostgresTestDatabase? postgres = null;
            if (usePostgres && !PostgresTestDatabase.TryCreate(out postgres, out _unavailableReason, databasePrefix))
            {
                return;
            }

            _postgres = postgres;
        }

        /// <summary>
        /// PostgreSQL 夹具在数据库不可达时跳过，其余情况返回测试库。
        /// </summary>
        public AuthorizationPipelineDatabase Database
        {
            get
            {
                EnsureAvailable();
                return _database!;
            }
        }

        public WebApplication App { get; private set; } = null!;

        public long ApplicationA { get; private set; }

        public long ApplicationB { get; private set; }

        /// <summary>
        /// 应用级探针（绑定运营邮件与商业化两个动作），路由形式为 <c>api/...</c>。
        /// </summary>
        public string PageRoute { get; private set; } = string.Empty;

        /// <summary>
        /// 应用级探针，只绑定运营邮件动作。
        /// </summary>
        public string MailRoute { get; private set; } = string.Empty;

        /// <summary>
        /// 平台级探针，只绑定平台动作按钮。
        /// </summary>
        public string PlatformRoute { get; private set; } = string.Empty;

        /// <summary>
        /// 匿名公开探针。
        /// </summary>
        public string PublicRoute { get; private set; } = string.Empty;

        public long MailRole { get; private set; }

        public long ReaderRole { get; private set; }

        /// <summary>
        /// 数据库不可达时跳过当前测试；否则不产生任何效果。
        /// </summary>
        public void EnsureAvailable()
        {
            Skip.If(_unavailableReason.Length > 0, _unavailableReason);
        }

        public async Task InitializeAsync()
        {
            if (_unavailableReason.Length > 0)
            {
                return;
            }

            var database = new AuthorizationPipelineDatabase(_postgres);
            _database = database;
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.OperatorA, "operator-a");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.Member, "member");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.Outsider, "outsider");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.PlatformOperator, "platform-operator");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.DeletedAccount, "deleted-account");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.DisabledAccount, "disabled-account");
            await database.SeedBusinessUserAsync(AuthorizationPipelineDatabase.TokenAccount, "token-account");
            await database.SeedSuperAdministratorAsync(AuthorizationPipelineDatabase.SuperAdministrator, "root");
            await database.SeedSuperAdministratorAsync(AuthorizationPipelineDatabase.DeletedSuperAdministrator, "removed-root");
            await database.SeedButtonAsync(AuthorizationPipelineDatabase.MailButton, "gameMail:page");
            await database.SeedButtonAsync(AuthorizationPipelineDatabase.ReaderButton, "authorizationProbe:reader");
            await database.SeedButtonAsync(AuthorizationPipelineDatabase.PlatformButton, "authorizationProbe:platform");
            // 创建应用用生产种子及正式端点绑定，避免伪造第二个同名按钮。

            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            // 真实 Kestrel 宿主监听本机随机端口。
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
            builder.Services.AddSingleton<GameFrameX.Core.Extension.Cache.ICache>(new MemoryCacheService());
            builder.Services.AddSingleton<ISqlSugarClient>(database.Db);
            // 与生产注册一致：仓储按请求创建，不能跨请求持有第一次解析的数据库作用域。
            builder.Services.AddScoped(typeof(SqlSugarRepository<>));
            // 与宿主一致：项目服务按类型目录自动注册（含授权判定、角色菜单、缓存与事务运行器）。
            builder.Services.AddProjectDependencyInjection();
            var mvc = builder.Services.AddControllersWithViews().AddAdminServiceControllers()
                .AddJsonOptions(options => options.JsonSerializerOptions.TypeInfoResolver = GameFrameX.Core.Serialization.JsonSerializerOptionsProvider.Envelope.TypeInfoResolver);
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(RoleService).Assembly));
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(SystemJobService).Assembly));
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(UserService).Assembly));
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(typeof(AuthorizationProbeService).Assembly));
            mvc.AddMvcOptions(options =>
            {
                options.Filters.Add(new AuthorizeFilter());
                options.Filters.Add<AdminResultFilter>();
            });
            builder.Services.AddPlatformJwt();
            builder.Services.AddProjectSignalR();
            // 登录态方案：测试请求头方案在前（不携带测试头时不产生身份），真实 JWT Bearer 方案在后；授权策略与处理器仍为宿主真实实现。
            builder.Services.PostConfigure<AuthorizationOptions>(options =>
            {
                options.DefaultPolicy = new AuthorizationPolicyBuilder(options.DefaultPolicy)
                                        .AddAuthenticationSchemes(TestAuthenticationHandler.SchemeName, JwtBearerDefaults.AuthenticationScheme)
                                        .Build();
            });
            builder.Services.AddAuthentication(options => { options.DefaultChallengeScheme = TestAuthenticationHandler.SchemeName; })
                           .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(TestAuthenticationHandler.SchemeName, _ => { });
            ConfigureServices(builder.Services);
            App = builder.Build();
            App.UseWhen(ctx => ctx.Request.Headers.ContainsKey("Accept-Language"), branch =>
                GameFrameX.Core.Bootstrap.HostBootstrapRequestLocalizationExtensions.UseHostRequestLocalization(branch));
            App.UseRouting();
            App.UseAuthentication();
            App.UseAuthorization();
            App.MapControllers();
            // 与宿主一致：网站 Hub 端点显式要求授权。
            App.MapHub<OnlineUserHub>(OnlineUserHub.HubPath).RequireAuthorization();
            await App.StartAsync();
            await RunHostedServiceAsync<PlatformJwtStartupValidator>();
            await ReloadEndpointCatalogAsync();
            PageRoute = ResolveProbeRoute("Page");
            MailRoute = ResolveProbeRoute("Mail");
            PlatformRoute = ResolveProbeRoute("Platform");
            PublicRoute = ResolveProbeRoute("Public");

            ApplicationA = await database.SeedApplicationAsync("ROMA");
            ApplicationB = await database.SeedApplicationAsync("OTHER");
            MailRole = await database.SeedRoleAsync("MAIL", RoleUsageEnum.ApplicationTemplate, isApplicationAdministrator: false, AuthorizationPipelineDatabase.MailButton);
            ReaderRole = await database.SeedRoleAsync("READER", RoleUsageEnum.ApplicationTemplate, isApplicationAdministrator: false, AuthorizationPipelineDatabase.ReaderButton);
            var platformRole = await database.SeedRoleAsync("PLATFORM-PROBE", RoleUsageEnum.Platform, isApplicationAdministrator: false, AuthorizationPipelineDatabase.PlatformButton, AuthorizationPipelineDatabase.CreateApplicationButton);
            await database.GrantPlatformRoleAsync(AuthorizationPipelineDatabase.PlatformOperator, platformRole);
            var administratorRole = await AdministratorTemplateIdAsync();
            await database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.OperatorA, administratorRole);
            await database.SeedMembershipAsync(ApplicationB, AuthorizationPipelineDatabase.OperatorA, administratorRole);
            await database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.Member, MailRole);
            await database.SeedMembershipAsync(ApplicationB, AuthorizationPipelineDatabase.Member, ReaderRole);
            await database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.DeletedAccount, MailRole);
            await database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.DisabledAccount, MailRole);
            await database.SeedMembershipAsync(ApplicationA, AuthorizationPipelineDatabase.TokenAccount, MailRole);
            await database.BindEndpointAsync("POST", PageRoute, AuthorizationPipelineDatabase.MailButton, AuthorizationPipelineDatabase.ReaderButton);
            await database.BindEndpointAsync("POST", MailRoute, AuthorizationPipelineDatabase.MailButton);
            await database.BindEndpointAsync("POST", PlatformRoute, AuthorizationPipelineDatabase.PlatformButton);
            await ReloadEndpointCatalogAsync();
        }

        protected virtual void ConfigureServices(IServiceCollection services) { }

        public HttpClient CreateClient()
        {
            EnsureAvailable();
            return new HttpClient { BaseAddress = new Uri(App.Urls.Single()), };
        }

        /// <summary>
        /// 以测试登录态方案发送请求。
        /// </summary>
        public Task<HttpResponseMessage> SendAsync(HttpClient client, string route, long userId, object? body = null, bool superAdministrator = false, long? applicationId = null, LoginModeEnum? loginMode = null)
        {
            return SendAsync(client, HttpMethod.Post, route, userId, body, superAdministrator, applicationId, loginMode);
        }

        public async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, long userId, object? body = null, bool superAdministrator = false, long? applicationId = null, LoginModeEnum? loginMode = null)
        {
            var request = new HttpRequestMessage(method, route);
            request.Headers.Add(TestAuthenticationHandler.UserHeader, userId.ToString());
            if (superAdministrator)
            {
                request.Headers.Add(TestAuthenticationHandler.SuperAdministratorHeader, "1");
            }

            if (loginMode != null)
            {
                request.Headers.Add(TestAuthenticationHandler.LoginModeHeader, ((int)loginMode.Value).ToString());
            }

            AddApplicationHeader(request, applicationId);
            request.Content = JsonContent.Create(body ?? new { });
            return await client.SendAsync(request);
        }

        /// <summary>
        /// 以真实 JWT Bearer 方案发送请求。<paramref name="refreshToken"/> 不为空时同时携带刷新令牌。
        /// </summary>
        public async Task<HttpResponseMessage> SendWithTokenAsync(HttpClient client, string route, string accessToken, string? refreshToken = null, long? applicationId = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            if (refreshToken != null)
            {
                request.Headers.Add("X-Authorization", "Bearer " + refreshToken);
            }

            AddApplicationHeader(request, applicationId);
            request.Content = JsonContent.Create(new { });
            return await client.SendAsync(request);
        }

        /// <summary>
        /// 用真实平台 JWT 签发服务签发访问令牌，声明集合与登录签发一致（账号Id与账号类型）。过期令牌用于触发刷新换发路径。
        /// </summary>
        public async Task<string> IssueAccessTokenAsync(long userId, bool superAdministrator, bool expired = false)
        {
            using (var scope = App.Services.CreateScope())
            {
                var tokens = scope.ServiceProvider.GetRequiredService<PlatformJwtTokenService>();
                return await tokens.CreateAccessTokenAsync(new Dictionary<string, object>
                {
                    { ClaimConst.UserId, userId },
                    { ClaimConst.AccountType, superAdministrator ? (int)AccountTypeEnum.SuperAdmin : (int)AccountTypeEnum.SystemAdmin },
                }, expired ? -5 : 10);
            }
        }

        public async Task<string> IssueRefreshTokenAsync(string accessToken)
        {
            using (var scope = App.Services.CreateScope())
            {
                return await scope.ServiceProvider.GetRequiredService<PlatformJwtTokenService>().GenerateRefreshTokenAsync(accessToken, 10);
            }
        }

        /// <summary>
        /// 读取成功响应的 data 节点。
        /// </summary>
        public async Task<JsonElement> ReadDataAsync(HttpClient client, HttpMethod method, string route, long userId)
        {
            using (var response = await SendAsync(client, method, route, userId))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync()).GetProperty("data");
            }
        }

        /// <summary>
        /// 与业务层“没有找到”逐字一致的响应体，用于比对无应用授权时的响应。
        /// </summary>
        public async Task<string> NotFoundResponseAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            var business = BusinessError.Oh(CommonErrorCode.NotFound);
            var payload = HttpJsonResultData<object>.Error(business.Code, business.Message);
            var options = App.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;
            var expected = JsonSerializer.SerializeToNode(payload, options)!;
            var actual = await response.Content.ReadFromJsonAsync<JsonElement>();
            // 时间戳取该次响应，避免跨秒；其余字段及 JSON 编码仍逐字校验。
            Assert.True(actual.GetProperty("time").GetInt64() > 0);
            expected["time"] = actual.GetProperty("time").GetInt64();
            return expected.ToJsonString(options);
        }

        /// <summary>
        /// 与宿主未登录响应逐字一致的响应体（令牌校验失败与主体失效共用），用于比对已删除或停用账号的响应。
        /// </summary>
        public static async Task<string> UnauthorizedResponseAsync(HttpResponseMessage response)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            var payload = HttpJsonResultData<object>.Error((int)AuthErrorCode.TokenExpired, ErrorLocalizer.Localize(AuthErrorCode.TokenExpired));
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            var expected = JsonSerializer.SerializeToNode(payload, options)!;
            expected.AsObject().Remove("errorCode");
            var actual = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(actual.TryGetProperty("errorCode", out _));
            Assert.True(actual.GetProperty("time").GetInt64() > 0);
            expected["time"] = actual.GetProperty("time").GetInt64();
            return expected.ToJsonString(options);
        }

        public async Task<long> AdministratorTemplateIdAsync()
        {
            EnsureAvailable();
            return await _database!.Db.Queryable<GameFrameX.Entity.Business.RoleEntity>()
                                   .Where(role => role.Code == CommonConst.ApplicationAdministratorRole)
                                   .Select(role => role.Id)
                                   .FirstAsync();
        }

        public async Task ReloadEndpointCatalogAsync()
        {
            // 真实启动服务：端点登记 → 绑定迁移 → 自动隐藏按钮 → 预热权限缓存。
            await RunHostedServiceAsync<ApiEndpointCatalogSync>();
        }

        public async Task DisposeAsync()
        {
            if (App != null)
            {
                await App.StopAsync();
                await App.DisposeAsync();
            }

            // 宿主初始化失败时仍释放已创建的 PostgreSQL 库。
            if (_database != null)
            {
                _database.Dispose();
            }
            else
            {
                _postgres?.Dispose();
            }
        }

        private async Task RunHostedServiceAsync<TService>() where TService : IHostedService
        {
            await ActivatorUtilities.CreateInstance<TService>(App.Services).StartAsync(CancellationToken.None);
        }

        private static void AddApplicationHeader(HttpRequestMessage request, long? applicationId)
        {
            if (applicationId is > 0)
            {
                request.Headers.Add(ApplicationAuthorizationService.ApplicationIdHeaderName, applicationId.Value.ToString());
            }
        }

        private string ResolveProbeRoute(string actionName)
        {
            var sources = App.Services.GetRequiredService<EndpointDataSource>();
            var endpoint = sources.Endpoints.OfType<RouteEndpoint>()
                                 .Single(item => item.Metadata.GetMetadata<ControllerActionDescriptor>() is { } descriptor
                                                && descriptor.ControllerTypeInfo.AsType() == typeof(AuthorizationProbeService)
                                                && descriptor.ActionName == actionName);
            return ApiEndpointIdentity.NormalizeRoutePath(endpoint.RoutePattern.RawText);
        }
    }
}
