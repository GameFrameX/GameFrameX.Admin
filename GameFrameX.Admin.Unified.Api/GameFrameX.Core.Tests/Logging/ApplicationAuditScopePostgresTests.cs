using GameFrameX.Core.Service.Config;
using GameFrameX.Core.SqlSugar;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.EventBus;
using GameFrameX.Core.Logging;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Auth;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Log;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Logging;

/// <summary>服务端归属经过真实 Monitor 快照与数据库 Writer 后，两族日志保持范围及载荷边界。</summary>
[Collection("MenuSeedCatalog")]
public sealed class ApplicationAuditScopePostgresTests
{
    [SkippableTheory]
    [InlineData("Application", false, false)]
    [InlineData("Global", false, false)]
    [InlineData("Unknown", false, false)]
    [InlineData("Application", true, false)]
    [InlineData("Unknown", true, false)]
    [InlineData("Global", false, true)]
    public async Task MonitorAndWriter_PersistTrustedScope(string scope, bool failure, bool visit)
    {
        using (var fixture = new Fixture())
        {
            var context = fixture.Context();
            // 客户端伪造目标不能形成应用归属。
            context.Request.Headers["X-Application-Id"] = "999";
            if (scope == "Application")
            {
                context.Items["AuthorizedApplicationId"] = 123L;
                context.Items["AuthorizedSourceModule"] = "applicationMember";
            }

            if (scope == "Global")
            {
                context.Items["AuthorizedPlatformAction"] = true;
            }

            var method = typeof(ApplicationMemberService).GetMethod(nameof(ApplicationMemberService.PageAsync))!;
            await fixture.CaptureAsync(context, method, () => Task.FromResult<object?>(new { Password = "private-password", Value = "scoped-data" }), failure, visit ? "logout" : "page");
            var db = fixture.Host.Db;
            LogVisitFields row;
            if (failure)
            {
                row = scope == "Application" ? Assert.Single(await db.Queryable<LogExceptionEntity>().ToListAsync()) : Assert.Single(await db.Queryable<SystemLogExceptionEntity>().ToListAsync());
            }
            else
            {
                if (visit)
                {
                    row = Assert.Single(await db.Queryable<SystemLogVisitEntity>().ToListAsync());
                }
                else
                {
                    row = scope == "Application" ? Assert.Single(await db.Queryable<LogOperationEntity>().ToListAsync()) : Assert.Single(await db.Queryable<SystemLogOperationEntity>().ToListAsync());
                }
            }

            Assert.Equal(scope, row.EventScope);
            Assert.Equal(scope == "Application" ? 123L : (long?)null, row.ApplicationId);
            Assert.Equal(scope == "Application" ? "applicationMember" : null, row.SourceModule);
            Assert.DoesNotContain("private-password", JsonSerializer.Serialize(row));
            Assert.Equal(scope == "Application" && !failure ? 1 : 0, await db.Queryable<LogOperationEntity>().CountAsync());
            Assert.Equal(scope != "Application" && !failure && !visit ? 1 : 0, await db.Queryable<SystemLogOperationEntity>().CountAsync());
        }
    }

    [SkippableFact]
    public async Task Members_BindOnlyAfterAuthorization_AndPlatformListsDropPrivatePayloads()
    {
        using (var fixture = new Fixture())
        {
            var host = fixture.Host;
            await host.SeedSuperAdministratorAsync(ApplicationTestHost.SuperAdministrator, "root");
            await host.SeedBusinessUserAsync(ApplicationTestHost.Member, "private-member-name");
            host.SignIn(ApplicationTestHost.SuperAdministrator, true);
            var context = fixture.Context();
            context.Items["AuthorizedPlatformAction"] = true;
            var add = typeof(ApplicationService).GetMethod(nameof(ApplicationService.AddAsync))!;
            var request = new AddApplicationRequest { Name = "private-application-name", Code = "private-code", Remark = "private-remark" };
            ApplicationResponse? created = null;
            await fixture.CaptureAsync(context, add, async () => created = await host.Applications.AddAsync(request), input: request);
            var applicationId = created!.Id;
            var platform = Assert.Single(await host.Db.Queryable<SystemLogOperationEntity>().ToListAsync());
            Assert.Equal("Global", platform.EventScope);
            Assert.DoesNotContain("private-", JsonSerializer.Serialize(platform));
            Assert.Null(platform.RequestParam);
            Assert.Null(JsonNode.Parse(platform.ReturnResult!)!["value"]);

            foreach (var action in new[] { "grant", "page", "grantableRoles", "revoke" })
            {
                context = fixture.Context();
                context.Request.Headers["X-Application-Id"] = "999";
                var change = new ApplicationMemberChangeRequest { ApplicationId = applicationId, UserId = ApplicationTestHost.Member, RoleIds = new List<long> { await host.AdministratorTemplateIdAsync() } };
                var methodName = action switch { "grant" => nameof(ApplicationMemberService.GrantAsync), "revoke" => nameof(ApplicationMemberService.RevokeAsync), "page" => nameof(ApplicationMemberService.PageAsync), _ => nameof(ApplicationMemberService.GrantableRolesAsync) };
                await fixture.CaptureAsync(context, typeof(ApplicationMemberService).GetMethod(methodName)!, async () =>
                {
                    switch (action)
                    {
                        case "grant":
                            await host.Members.GrantAsync(change);
                            return null;
                        case "revoke":
                            await host.Members.RevokeAsync(change);
                            return null;
                        case "page": return await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = applicationId });
                        default: return await host.Members.GrantableRolesAsync(new ApplicationGrantableRolesRequest { ApplicationId = applicationId });
                    }
                }, route: action, input: change);
                Assert.Equal(applicationId, context.Items["AuthorizedApplicationId"]);
            }

            var rows = await host.Db.Queryable<LogOperationEntity>().ToListAsync();
            Assert.Equal(4, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(applicationId, row.ApplicationId);
                Assert.Equal("Application", row.EventScope);
                Assert.Equal("applicationMember", row.SourceModule);
            });
            Assert.Contains(rows, row => row.ReturnResult!.Contains("private-member-name"));

            await host.Applications.AddAsync(new AddApplicationRequest { Name = "private-second-app", Code = "private-second-code" });
            Assert.Equal(2, (await host.Applications.MyListAsync()).Total);
            context = fixture.Context();
            await fixture.CaptureAsync(context, typeof(ApplicationService).GetMethod(nameof(ApplicationService.MyListAsync))!, async () => await host.Applications.MyListAsync());
            var globals = await host.Db.Queryable<SystemLogOperationEntity>().ToListAsync();
            Assert.Equal(2, globals.Count);
            Assert.All(globals, row =>
            {
                Assert.Equal("Global", row.EventScope);
                Assert.DoesNotContain("private-", JsonSerializer.Serialize(row));
            });

            host.SignIn(ApplicationTestHost.Member);
            context = fixture.Context();
            await fixture.CaptureAsync(context, typeof(ApplicationMemberService).GetMethod(nameof(ApplicationMemberService.PageAsync))!, async () => await host.Members.PageAsync(new PageApplicationMemberRequest { ApplicationId = applicationId }));
            Assert.False(context.Items.ContainsKey(ApplicationMutationGuard.AuthorizedApplicationKey));
            Assert.Equal("Unknown", Assert.Single(await host.Db.Queryable<SystemLogExceptionEntity>().ToListAsync()).EventScope);
        }
    }

    [SkippableTheory]
    [InlineData(nameof(SystemAuthService.LoginAsync))]
    [InlineData(nameof(SystemAuthService.Logout))]
    public async Task AuthenticationExceptions_FormGlobalEventsWithoutApplicationHeader(string methodName)
    {
        using (var fixture = new Fixture())
        {
            var context = fixture.Context();
            if (methodName == nameof(SystemAuthService.LoginAsync))
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity());
            }

            await fixture.CaptureAsync(context, typeof(SystemAuthService).GetMethod(methodName)!, () => Task.FromResult<object?>(new { Account = "login-account" }), route: methodName == nameof(SystemAuthService.Logout) ? "logout" : "login", input: new { Account = "login-account" });
            if (methodName == nameof(SystemAuthService.Logout))
            {
                Assert.Equal("Global", Assert.Single(await fixture.Host.Db.Queryable<SystemLogVisitEntity>().ToListAsync()).EventScope);
            }
            else
            {
                var row = Assert.Single(await fixture.Host.Db.Queryable<SystemLogOperationEntity>().ToListAsync());
                Assert.Equal("Global", row.EventScope);
                Assert.Equal("login-account", row.Account);
            }
        }
    }

    [SkippableTheory]
    [InlineData(nameof(ApplicationService.AddAsync))]
    [InlineData(nameof(ApplicationService.MyListAsync))]
    public async Task MinimalPlatformFailures_DoNotPersistPrivateExceptionOrPayload(string methodName)
    {
        using (var fixture = new Fixture())
        {
            var context = fixture.Context();
            context.Items["AuthorizedPlatformAction"] = true;
            await fixture.CaptureAsync(context, typeof(ApplicationService).GetMethod(methodName)!,
                () => throw new InvalidOperationException("private-application-and-member-name"),
                input: new { Name = "private-request-name" });
            var row = Assert.Single(await fixture.Host.Db.Queryable<SystemLogExceptionEntity>().ToListAsync());
            Assert.Equal("Global", row.EventScope);
            Assert.DoesNotContain("private-", JsonSerializer.Serialize(row));
            Assert.Contains(nameof(InvalidOperationException), row.Exception);
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly PostgresTestDatabase _postgres;
        private readonly ServiceProvider _services;
        private readonly HttpContextAccessor _accessor = new();
        public ApplicationTestHost Host { get; }

        public Fixture()
        {
            Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
            _postgres = postgres!;
            var config = _postgres.BuildDbConfig("main", true);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            Host = new ApplicationTestHost(config);
            Host.Db.CodeFirst.InitTables<LogExceptionEntity, SystemLogExceptionEntity, LogVisitEntity, SystemLogVisitEntity>();
            Host.Db.Insertable(new GameFrameX.Entity.System.SystemConfigEntity { Id = 912345, Code = CommonConst.SysOpLog, Name = "操作日志", Value = "True", GroupCode = "Log", Remark = "test" }).ExecuteCommand();
            _services = new ServiceCollection().AddSingleton<ISqlSugarClient>(Host.Db)
                .AddSingleton(new SqlSugarRepository<GameFrameX.Entity.System.SystemConfigEntity>(Host.Db))
                .AddSingleton(new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions())))
                .AddScoped<SystemConfigService>().AddSingleton<IEventPublisher, Events>().BuildServiceProvider();
        }

        public DefaultHttpContext Context()
        {
            var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimConst.UserId, "9001"), new Claim(ClaimConst.Account, "root") }, "test")) };
            context.Request.Path = "/api/audit/probe";
            context.Request.QueryString = new QueryString("?name=private-query");
            _accessor.HttpContext = context;
            return context;
        }

        public async Task CaptureAsync(HttpContext context, MethodInfo method, Func<Task<object?>> action, bool failure = false, string route = "probe", object? input = null)
        {
            var descriptor = new ControllerActionDescriptor { MethodInfo = method, ControllerName = method.DeclaringType!.Name, ActionName = route, AttributeRouteInfo = new Microsoft.AspNetCore.Mvc.Routing.AttributeRouteInfo { Template = "api/audit/" + route } };
            var actionContext = new ActionContext(context, new RouteData(), descriptor);
            var queue = new Queue();
            var filter = new MonitorLoggingFilter(queue, new MonitorLoggingRuntimeState(_services), new MonitorLoggingEntry(new ProjectLoggingOptions()));
            await filter.OnActionExecutionAsync(new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?> { ["input"] = input }, this), async () =>
            {
                var result = new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), this);
                try
                {
                    if (failure)
                    {
                        throw new InvalidOperationException("probe-failure");
                    }

                    result.Result = new ObjectResult(await action());
                }
                catch (Exception exception)
                {
                    result.Exception = exception;
                }

                return result;
            });
            // 模拟后台消费：请求上下文消失后仍须使用队列快照中的可靠归属。
            _accessor.HttpContext = null;
            using (var writer = new DatabaseLoggingWriter(_services.GetRequiredService<IServiceScopeFactory>()))
            {
                await writer.WriteAsync(queue.Messages, true);
            }
        }

        public void Dispose()
        {
            _accessor.HttpContext = null;
            _services.Dispose();
            Host.Dispose();
            _postgres.Dispose();
        }
    }

    private sealed class Queue : ILoggingDispatchQueue
    {
        public List<LogMessage> Messages { get; } = new();

        public void Enqueue(LogMessage message)
        {
            Messages.Add(message);
        }

        public Task WaitDrainedAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class Events : IEventPublisher
    {
        public Task PublishAsync(string eventId, object? payload, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}