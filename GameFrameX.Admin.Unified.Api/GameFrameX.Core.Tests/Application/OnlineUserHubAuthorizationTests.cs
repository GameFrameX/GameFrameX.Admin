using System.Security.Claims;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Hub;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Message;
using GameFrameX.Core.Service.Message.Dto;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// <see cref="OnlineUserHub"/> 平台消息推送方法级授权边界回归测试。
/// 覆盖零授权账号、仅应用角色账号、未认证主体、停用账号与跨动作越权拒绝（零消息发送副作用），
/// 以及合法平台角色与有效超管的正常推送。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class OnlineUserHubAuthorizationTests
{
    private const long ZeroGrantUserId = 860001;
    private const long AppAdminOnlyUserId = 860002;
    private const long PlatformSenderUserId = 860003;
    private const long SingleActionPlatformUserId = 860004;
    private const long DisabledPlatformUserId = 860005;
    private const long MixedButtonUserId = 860006;
    private const long ActiveSuperAdminId = 860091;
    private const long DisabledSuperAdminId = 860092;
    private const long TargetOnlineUserId = 860100;

    private static readonly HubPushCase[] RealPushCases =
    {
        new("SendUser", "api/systemmessage/senduser", 861001, 862001),
        new("SendAllUser", "api/systemmessage/sendalluser", 861002, 862002),
        new("SendOtherUser", "api/systemmessage/sendotheruser", 861003, 862003),
        new("SendUsers", "api/systemmessage/sendusers", 861004, 862004)
    };

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ZeroGrantAndNonPlatformCallers_AllPushMethodsRejectedWithoutSideEffects(bool postgres)
    {
        using (var fixture = await HubTestFixture.CreateAsync(postgres))
        {
            var unauthorizedPrincipals = new[]
            {
                CreateUnauthenticatedPrincipal(),
                CreatePrincipal(ZeroGrantUserId, AccountTypeEnum.SystemAdmin),
                CreatePrincipal(AppAdminOnlyUserId, AccountTypeEnum.SystemAdmin),
                CreatePrincipal(MixedButtonUserId, AccountTypeEnum.SystemAdmin),
                CreatePrincipal(DisabledPlatformUserId, AccountTypeEnum.SystemAdmin),
                CreatePrincipal(DisabledSuperAdminId, AccountTypeEnum.SuperAdmin)
            };

            foreach (var principal in unauthorizedPrincipals)
            {
                var hub = fixture.CreateHub(principal);
                foreach (var pushCase in RealPushCases)
                {
                    var exception = await Assert.ThrowsAsync<BusinessException>(() => InvokePushAsync(hub, pushCase.Name, CreateMessage()));
                    Assert.Equal(403, exception.HttpStatusCode);
                    Assert.Equal((int)AuthErrorCode.Unauthorized, exception.Code);
                }
            }

            Assert.Empty(fixture.HubSpy.Deliveries);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformAuthorizedAndActiveSuperAdmin_AllPushMethodsSucceed(bool postgres)
    {
        using (var fixture = await HubTestFixture.CreateAsync(postgres))
        {
            var platformHub = fixture.CreateHub(CreatePrincipal(PlatformSenderUserId, AccountTypeEnum.SystemAdmin));
            foreach (var pushCase in RealPushCases)
            {
                await InvokePushAsync(platformHub, pushCase.Name, CreateMessage());
            }

            Assert.Equal(4, fixture.HubSpy.Deliveries.Count);
            Assert.Equal(new[] { "Client:conn-target", "All", "AllExcept:conn-target", "Clients:conn-target" },
                fixture.HubSpy.Deliveries.Select(item => item.Target).ToArray());

            fixture.HubSpy.Deliveries.Clear();

            var superAdminHub = fixture.CreateHub(CreatePrincipal(ActiveSuperAdminId, AccountTypeEnum.SuperAdmin));
            foreach (var pushCase in RealPushCases)
            {
                await InvokePushAsync(superAdminHub, pushCase.Name, CreateMessage());
            }

            Assert.Equal(4, fixture.HubSpy.Deliveries.Count);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformRoleWithSingleAction_CannotInvokeOtherPushMethods(bool postgres)
    {
        using (var fixture = await HubTestFixture.CreateAsync(postgres))
        {
            var hub = fixture.CreateHub(CreatePrincipal(SingleActionPlatformUserId, AccountTypeEnum.SystemAdmin));

            // 仅获授 sendUser 按钮，允许发单人，拒绝广播及其他方法。
            await InvokePushAsync(hub, "SendUser", CreateMessage());
            Assert.Single(fixture.HubSpy.Deliveries);

            foreach (var denied in new[] { "SendAllUser", "SendOtherUser", "SendUsers" })
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() => InvokePushAsync(hub, denied, CreateMessage()));
                Assert.Equal(403, exception.HttpStatusCode);
                Assert.Equal((int)AuthErrorCode.Unauthorized, exception.Code);
            }

            Assert.Single(fixture.HubSpy.Deliveries);
        }
    }

    private static Task InvokePushAsync(OnlineUserHub hub, string actionName, MessageRequest message)
    {
        return actionName switch
        {
            "SendUser" => hub.ClientsSendMessageAsync(message),
            "SendAllUser" => hub.ClientsSendMessagetoAllAsync(message),
            "SendOtherUser" => hub.ClientsSendMessagetoOtherAsync(message),
            "SendUsers" => hub.ClientsSendMessagetoUsersAsync(message),
            _ => throw new ArgumentOutOfRangeException(nameof(actionName), actionName, null)
        };
    }

    private static MessageRequest CreateMessage()
    {
        return new MessageRequest
        {
            UserId = TargetOnlineUserId,
            UserIds = new List<long> { TargetOnlineUserId },
            Title = "平台通知",
            Message = "测试消息"
        };
    }

    private static ClaimsPrincipal CreateUnauthenticatedPrincipal()
    {
        return new ClaimsPrincipal(new ClaimsIdentity());
    }

    private static ClaimsPrincipal CreatePrincipal(long userId, AccountTypeEnum accountType)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimConst.UserId, userId.ToString()),
            new Claim(ClaimConst.Account, $"hub-user-{userId}"),
            new Claim(ClaimConst.AccountType, ((int)accountType).ToString())
        }, "HubTest"));
    }

    private sealed record HubPushCase(string Name, string RoutePath, long EndpointId, long MenuId);

    private sealed record DeliveryRecord(string Target, object Payload);

    private sealed class HubTestFixture : IDisposable
    {
        private readonly AuthorizationPipelineDatabase _database;
        private readonly SystemCacheService _cacheService;
        private readonly SystemMessageService _messageService;

        public RecordingHubContext HubSpy { get; } = new();

        private HubTestFixture(AuthorizationPipelineDatabase database)
        {
            _database = database;
            _cacheService = new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions { Prefix = "hub-test:" }));
            _cacheService.Set(CacheConst.KeyUserOnline + TargetOnlineUserId, new OnlineUserEntity
            {
                UserId = TargetOnlineUserId,
                ConnectionId = "conn-target",
                UserName = "target-user"
            });
            _messageService = new SystemMessageService(_cacheService, new NoOpSystemEmailSender(), HubSpy);
        }

        public static async Task<HubTestFixture> CreateAsync(bool postgres)
        {
            PostgresTestDatabase? pg = null;
            if (postgres)
            {
                var available = PostgresTestDatabase.TryCreate(out pg, out var reason, "c412_hub_auth");
                Skip.IfNot(available, reason);
            }

            var database = new AuthorizationPipelineDatabase(pg);
            try
            {
                await database.SeedBusinessUserAsync(ZeroGrantUserId, "hub-zero-grant");
                await database.SeedBusinessUserAsync(AppAdminOnlyUserId, "hub-app-admin");
                await database.SeedBusinessUserAsync(PlatformSenderUserId, "hub-platform-sender");
                await database.SeedBusinessUserAsync(SingleActionPlatformUserId, "hub-single-action");
                await database.SeedBusinessUserAsync(DisabledPlatformUserId, "hub-disabled-platform");
                await database.SeedSuperAdministratorAsync(ActiveSuperAdminId, "hub-super-active");
                await database.SeedSuperAdministratorAsync(DisabledSuperAdminId, "hub-super-disabled");

                await database.Db.Updateable<UserEntity>()
                    .SetColumns(u => u.IsEnabled == false)
                    .Where(u => u.Id == DisabledPlatformUserId)
                    .ExecuteCommandAsync();
                await database.Db.Updateable<SystemUserEntity>()
                    .SetColumns(u => u.IsEnabled == false)
                    .Where(u => u.Id == DisabledSuperAdminId)
                    .ExecuteCommandAsync();

                var allMenuIds = new List<long>();
                foreach (var pushCase in RealPushCases)
                {
                    await database.Db.Insertable(new GlobalApiEndpointEntity
                    {
                        Id = pushCase.EndpointId,
                        HttpMethod = "POST",
                        RoutePath = pushCase.RoutePath,
                        DisplayName = pushCase.Name,
                        Controller = nameof(SystemMessageService),
                        Action = pushCase.Name + "Async",
                        IsPlatformScoped = true,
                        IsPublic = false,
                        IsAuthenticatedOnly = false,
                        IsOrphan = false,
                        IsEnabled = true,
                        IsDeleted = false
                    }).ExecuteCommandAsync();

                    await database.SeedButtonAsync(pushCase.MenuId, $"systemMessage:{pushCase.Name}");
                    await database.Db.Insertable(new GlobalMenuEndpointEntity
                    {
                        Id = pushCase.EndpointId + 10000,
                        EndpointId = pushCase.EndpointId,
                        MenuId = pushCase.MenuId,
                        IsDeleted = false,
                        IsEnabled = true
                    }).ExecuteCommandAsync();
                    allMenuIds.Add(pushCase.MenuId);
                }

                // 合法平台角色（持有全部 4 个推送端点绑定菜单）
                var fullPlatformRoleId = await database.SeedRoleAsync("HUB-PLATFORM-ALL", RoleUsageEnum.Platform, false, allMenuIds.ToArray());
                await database.GrantPlatformRoleAsync(PlatformSenderUserId, fullPlatformRoleId);
                await database.GrantPlatformRoleAsync(DisabledPlatformUserId, fullPlatformRoleId);

                // 同一菜单同时绑定应用动作与平台动作时，平台角色不能凭该菜单推送。
                const long mixedMenuId = 862099;
                const long applicationEndpointId = 861099;
                await database.SeedBusinessUserAsync(MixedButtonUserId, "mixed-button-user");
                await database.SeedButtonAsync(mixedMenuId, "mixed:send");
                await database.Db.Insertable(new GlobalApiEndpointEntity
                {
                    Id = applicationEndpointId, HttpMethod = "POST", RoutePath = "api/gamearea/add",
                    DisplayName = "应用动作", Controller = "area", Action = "add",
                    IsPlatformScoped = false, IsPublic = false, IsAuthenticatedOnly = false,
                    IsOrphan = false, IsEnabled = true, IsDeleted = false
                }).ExecuteCommandAsync();
                foreach (var endpointId in new[] { applicationEndpointId, RealPushCases[0].EndpointId })
                {
                    await database.Db.Insertable(new GlobalMenuEndpointEntity
                    {
                        MenuId = mixedMenuId, EndpointId = endpointId, IsEnabled = true, IsDeleted = false
                    }).ExecuteCommandAsync();
                }

                var mixedRole = await database.SeedRoleAsync("HUB-MIXED", RoleUsageEnum.Platform, false, mixedMenuId);
                await database.GrantPlatformRoleAsync(MixedButtonUserId, mixedRole);

                // 仅含 SendUser 单个按钮的平台角色
                var singlePlatformRoleId = await database.SeedRoleAsync("HUB-PLATFORM-SINGLE", RoleUsageEnum.Platform, false, RealPushCases[0].MenuId);
                await database.GrantPlatformRoleAsync(SingleActionPlatformUserId, singlePlatformRoleId);

                // 应用管理员模板角色（即使绑定同一菜单 ID，也不能越权调用平台级 Hub 推送）
                var applicationId = await database.SeedApplicationAsync("HUB-APP");
                var appAdminRoleId = await database.SeedRoleAsync("HUB-APP-ADMIN", RoleUsageEnum.ApplicationTemplate, true, allMenuIds.ToArray());
                await database.SeedMembershipAsync(applicationId, AppAdminOnlyUserId, appAdminRoleId);
                await database.GrantPlatformRoleAsync(AppAdminOnlyUserId, appAdminRoleId);

                return new HubTestFixture(database);
            }
            catch
            {
                database.Dispose();
                throw;
            }
        }

        public OnlineUserHub CreateHub(ClaimsPrincipal principal)
        {
            return new OnlineUserHub(_messageService, _cacheService, _database.Db)
            {
                Context = new FakeHubCallerContext(principal)
            };
        }

        public void Dispose()
        {
            _database.Dispose();
        }
    }

    private sealed class FakeHubCallerContext : HubCallerContext
    {
        private readonly IDictionary<object, object?> _items = new Dictionary<object, object?>();

        public FakeHubCallerContext(ClaimsPrincipal user)
        {
            User = user;
        }

        public override string ConnectionId => "conn-caller";
        public override string? UserIdentifier => User?.FindFirst(ClaimConst.UserId)?.Value;
        public override ClaimsPrincipal? User { get; }
        public override IDictionary<object, object?> Items => _items;
        public override IFeatureCollection Features => new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;

        public override void Abort()
        {
        }
    }

    private sealed class RecordingHubContext : IHubContext<OnlineUserHub, IOnlineUserHub>
    {
        public List<DeliveryRecord> Deliveries { get; } = new();
        public IHubClients<IOnlineUserHub> Clients { get; }
        public IGroupManager Groups => throw new NotSupportedException();

        public RecordingHubContext()
        {
            Clients = new RecordingHubClients(Deliveries);
        }
    }

    private sealed class RecordingHubClients : IHubClients<IOnlineUserHub>
    {
        private readonly List<DeliveryRecord> _deliveries;

        public RecordingHubClients(List<DeliveryRecord> deliveries)
        {
            _deliveries = deliveries;
        }

        public IOnlineUserHub All => new RecordingClientProxy(_deliveries, "All");

        public IOnlineUserHub AllExcept(IReadOnlyList<string> excludedConnectionIds)
        {
            return new RecordingClientProxy(_deliveries, "AllExcept:" + string.Join(",", excludedConnectionIds));
        }

        public IOnlineUserHub Client(string connectionId)
        {
            return new RecordingClientProxy(_deliveries, "Client:" + connectionId);
        }

        public IOnlineUserHub Clients(IReadOnlyList<string> connectionIds)
        {
            return new RecordingClientProxy(_deliveries, "Clients:" + string.Join(",", connectionIds));
        }

        public IOnlineUserHub Group(string groupName)
        {
            return new RecordingClientProxy(_deliveries, "Group:" + groupName);
        }

        public IOnlineUserHub GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds)
        {
            return new RecordingClientProxy(_deliveries, "GroupExcept:" + groupName);
        }

        public IOnlineUserHub Groups(IReadOnlyList<string> groupNames)
        {
            return new RecordingClientProxy(_deliveries, "Groups:" + string.Join(",", groupNames));
        }

        public IOnlineUserHub User(string userId)
        {
            return new RecordingClientProxy(_deliveries, "User:" + userId);
        }

        public IOnlineUserHub Users(IReadOnlyList<string> userIds)
        {
            return new RecordingClientProxy(_deliveries, "Users:" + string.Join(",", userIds));
        }
    }

    private sealed class RecordingClientProxy : IOnlineUserHub
    {
        private readonly List<DeliveryRecord> _deliveries;
        private readonly string _target;

        public RecordingClientProxy(List<DeliveryRecord> deliveries, string target)
        {
            _deliveries = deliveries;
            _target = target;
        }

        public Task ForceOfflineAsync(object context)
        {
            return Task.CompletedTask;
        }

        public Task ReceiveMessageAsync(object context)
        {
            _deliveries.Add(new DeliveryRecord(_target, context));
            return Task.CompletedTask;
        }
    }

    private sealed class NoOpSystemEmailSender : ISystemEmailSender
    {
        public string? LastSelectedDefaultToEmail => null;

        public Task<bool> SendAsync(SystemEmailPurpose purpose, string? receiverEmail, string subject, string body)
        {
            return Task.FromResult(false);
        }
    }
}