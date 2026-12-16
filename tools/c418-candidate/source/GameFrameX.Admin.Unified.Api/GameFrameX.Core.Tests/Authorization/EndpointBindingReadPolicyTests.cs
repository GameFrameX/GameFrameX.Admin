using System.Security.Claims;
using GameFrameX.Application.GmCenter;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Const;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using SqlSugar;

namespace GameFrameX.Core.Tests.Authorization;

/// <summary>
/// 四处读取对端点、绑定、菜单各状态的旧判据矩阵（分入口固定）。两列主体分别是普通应用成员与超级管理员成员：
/// 超管请求不挂全局查询过滤器，凡把软删状态交给过滤器的入口在两列之间会出现既有的有意差异，这些差异以具名策略保留。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class EndpointBindingReadPolicyTests : IClassFixture<EndpointBindingReadPolicyTests.MatrixFixture>
{
    public const string ReadRoute = "api/c418probe/page";

    public const string PlatformRoute = "api/c418probe/platform";

    public EndpointBindingReadPolicyTests(MatrixFixture fixture)
    {
        Fixture = fixture;
    }

    private MatrixFixture Fixture { get; }

    public enum State
    {
        Alive,
        EndpointSoftDeleted,
        EndpointDisabled,
        BindingSoftDeleted,
        MenuDisabled,
    }

    public enum Subject
    {
        Member,
        SuperAdministratorMember,
    }

    public enum Path
    {
        MutationGuard,
        ReadGuard,
        MixedScopePlatformRead,
        OperationsRead,
    }

    public static TheoryData<State, Subject, Path, int> Matrix => new()
    {
        // 存活：四个入口对两种主体都放行。
        { State.Alive, Subject.Member, Path.MutationGuard, 1 }, { State.Alive, Subject.SuperAdministratorMember, Path.MutationGuard, 1 },
        { State.Alive, Subject.Member, Path.ReadGuard, 1 }, { State.Alive, Subject.SuperAdministratorMember, Path.ReadGuard, 1 },
        { State.Alive, Subject.Member, Path.MixedScopePlatformRead, 1 }, { State.Alive, Subject.SuperAdministratorMember, Path.MixedScopePlatformRead, 1 },
        { State.Alive, Subject.Member, Path.OperationsRead, 1 }, { State.Alive, Subject.SuperAdministratorMember, Path.OperationsRead, 1 },
        // 软删端点：写前复核与运营读取沿用不检查软删的口径，读取复核与混合资源读取拒绝。
        { State.EndpointSoftDeleted, Subject.Member, Path.MutationGuard, 1 }, { State.EndpointSoftDeleted, Subject.SuperAdministratorMember, Path.MutationGuard, 1 },
        { State.EndpointSoftDeleted, Subject.Member, Path.ReadGuard, 0 }, { State.EndpointSoftDeleted, Subject.SuperAdministratorMember, Path.ReadGuard, 0 },
        { State.EndpointSoftDeleted, Subject.Member, Path.MixedScopePlatformRead, 0 }, { State.EndpointSoftDeleted, Subject.SuperAdministratorMember, Path.MixedScopePlatformRead, 0 },
        { State.EndpointSoftDeleted, Subject.Member, Path.OperationsRead, 1 }, { State.EndpointSoftDeleted, Subject.SuperAdministratorMember, Path.OperationsRead, 1 },
        // 停用端点：四个入口一致拒绝。
        { State.EndpointDisabled, Subject.Member, Path.MutationGuard, 0 }, { State.EndpointDisabled, Subject.SuperAdministratorMember, Path.MutationGuard, 0 },
        { State.EndpointDisabled, Subject.Member, Path.ReadGuard, 0 }, { State.EndpointDisabled, Subject.SuperAdministratorMember, Path.ReadGuard, 0 },
        { State.EndpointDisabled, Subject.Member, Path.MixedScopePlatformRead, 0 }, { State.EndpointDisabled, Subject.SuperAdministratorMember, Path.MixedScopePlatformRead, 0 },
        { State.EndpointDisabled, Subject.Member, Path.OperationsRead, 0 }, { State.EndpointDisabled, Subject.SuperAdministratorMember, Path.OperationsRead, 0 },
        // 软删绑定：显式过滤的写前复核与混合资源读取拒绝；交给过滤器的读取复核与运营读取只对超管成员放行（既有差异）。
        { State.BindingSoftDeleted, Subject.Member, Path.MutationGuard, 0 }, { State.BindingSoftDeleted, Subject.SuperAdministratorMember, Path.MutationGuard, 0 },
        { State.BindingSoftDeleted, Subject.Member, Path.ReadGuard, 0 }, { State.BindingSoftDeleted, Subject.SuperAdministratorMember, Path.ReadGuard, 1 },
        { State.BindingSoftDeleted, Subject.Member, Path.MixedScopePlatformRead, 0 }, { State.BindingSoftDeleted, Subject.SuperAdministratorMember, Path.MixedScopePlatformRead, 1 },
        { State.BindingSoftDeleted, Subject.Member, Path.OperationsRead, 0 }, { State.BindingSoftDeleted, Subject.SuperAdministratorMember, Path.OperationsRead, 1 },
        // 停用菜单：应用侧四个入口一致拒绝；混合资源的平台读取对超管沿用放行（超管不经平台角色判定）。
        { State.MenuDisabled, Subject.Member, Path.MutationGuard, 0 }, { State.MenuDisabled, Subject.SuperAdministratorMember, Path.MutationGuard, 0 },
        { State.MenuDisabled, Subject.Member, Path.ReadGuard, 0 }, { State.MenuDisabled, Subject.SuperAdministratorMember, Path.ReadGuard, 0 },
        { State.MenuDisabled, Subject.Member, Path.MixedScopePlatformRead, 0 }, { State.MenuDisabled, Subject.SuperAdministratorMember, Path.MixedScopePlatformRead, 1 },
        { State.MenuDisabled, Subject.Member, Path.OperationsRead, 0 }, { State.MenuDisabled, Subject.SuperAdministratorMember, Path.OperationsRead, 0 },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task A10_FourReads_KeepPerEntryCriteria(State state, Subject subject, Path path, int expected)
    {
        await using var _ = await Fixture.ResetAsync(state);
        var client = Fixture.Client(subject);
        var context = Fixture.Context(subject, path);
        new HttpContextAccessor().HttpContext = context;
        var database = client;
        var allowed = path switch
        {
            Path.MutationGuard => await Allows(() => ApplicationMutationGuard.RequireAsync(database, ReadRoute)),
            Path.ReadGuard => await Allows(() => ApplicationReadGuard.RequireAsync(database, ReadRoute, "POST")),
            Path.MixedScopePlatformRead => await Allows(() => MixedScopeReadGuard.RequirePlatformAsync(database, PlatformRoute, "POST")),
            Path.OperationsRead => await OperationsReadAuthorization.CanReadAsync(database, Fixture.ApplicationA, ReadRoute, "POST"),
            _ => false,
        };
        Assert.Equal(expected == 1, allowed);
    }

    private static async Task<bool> Allows(Func<Task> call)
    {
        try
        {
            await call();
            return true;
        }
        catch (BusinessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 同一库上两种主体的连接：按正式宿主的装配方式为每个作用域配置 AOP，超管主体不挂全局查询过滤器。
    /// </summary>
    public sealed class MatrixFixture : IAsyncLifetime, IDisposable
    {
        private const long Member = 7101;

        private const long SuperMember = 7901;

        private const long ReadButton = 81110;

        private const long PlatformButton = 81111;

        private long _application;

        private long _readEndpoint;

        private long _platformEndpoint;

        private long _readBinding;

        private long _platformBinding;

        public AuthorizationPipelineDatabase Database { get; private set; } = null!;

        public long ApplicationA => _application;

        public async Task InitializeAsync()
        {
            Database = new AuthorizationPipelineDatabase(postgres: null);
            await Database.SeedBusinessUserAsync(Member, "c418-member");
            await Database.SeedSuperAdministratorAsync(SuperMember, "c418-super");
            await Database.SeedButtonAsync(ReadButton, "c418:readButton");
            await Database.SeedButtonAsync(PlatformButton, "c418:platformButton");
            _application = await Database.SeedApplicationAsync("C418_PROBE");
            var template = await Database.SeedRoleAsync("C418_PROBE_TEMPLATE", RoleUsageEnum.ApplicationTemplate, false, ReadButton);
            var platform = await Database.SeedRoleAsync("C418_PROBE_PLATFORM", RoleUsageEnum.Platform, false, PlatformButton);
            await Database.GrantPlatformRoleAsync(Member, platform);
            await Database.SeedMembershipAsync(_application, Member, template);
            await Database.SeedMembershipAsync(_application, SuperMember, template);
            var read = await InsertEndpointAsync("POST", ReadRoute, false, ReadButton);
            _readEndpoint = read.EndpointId;
            _readBinding = read.BindingId;
            var platformProbe = await InsertEndpointAsync("POST", PlatformRoute, true, PlatformButton);
            _platformEndpoint = platformProbe.EndpointId;
            _platformBinding = platformProbe.BindingId;
        }

        private async Task<ProbeEndpoint> InsertEndpointAsync(string method, string route, bool platform, long menuId)
        {
            var endpoint = new GlobalApiEndpointEntity
            {
                HttpMethod = method, RoutePath = route, IsPlatformScoped = platform, IsPublic = false, IsAuthenticatedOnly = false, IsEnabled = true, IsDeleted = false, IsOrphan = false,
            };
            await Database.Db.Insertable(endpoint).ExecuteCommandAsync();
            var binding = new GlobalMenuEndpointEntity { MenuId = menuId, EndpointId = endpoint.Id, IsAuto = false, IsDeleted = false, IsEnabled = true, };
            await Database.Db.Insertable(binding).ExecuteCommandAsync();
            return new ProbeEndpoint(endpoint.Id, binding.Id);
        }

        /// <summary>把探针行恢复到存活状态，再按目标状态改写；返回值释放时恢复存活状态。</summary>
        public async Task<IAsyncDisposable> ResetAsync(State state)
        {
            await Database.Db.Updateable<GlobalApiEndpointEntity>()
                .SetColumns(row => new GlobalApiEndpointEntity { IsDeleted = false, IsEnabled = true, IsOrphan = false })
                .Where(row => row.Id == _readEndpoint || row.Id == _platformEndpoint).ExecuteCommandAsync();
            await Database.Db.Updateable<GlobalMenuEndpointEntity>()
                .SetColumns(row => new GlobalMenuEndpointEntity { IsDeleted = false, IsEnabled = true })
                .Where(row => row.Id == _readBinding || row.Id == _platformBinding).ExecuteCommandAsync();
            await Database.Db.Updateable<GlobalMenuEntity>()
                .SetColumns(row => new GlobalMenuEntity { IsEnabled = true, IsDeleted = false })
                .Where(row => row.Id == ReadButton || row.Id == PlatformButton).ExecuteCommandAsync();
            switch (state)
            {
                case State.EndpointSoftDeleted:
                    await Database.Db.Updateable<GlobalApiEndpointEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == _readEndpoint || row.Id == _platformEndpoint).ExecuteCommandAsync();
                    break;
                case State.EndpointDisabled:
                    await Database.Db.Updateable<GlobalApiEndpointEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == _readEndpoint || row.Id == _platformEndpoint).ExecuteCommandAsync();
                    break;
                case State.BindingSoftDeleted:
                    await Database.Db.Updateable<GlobalMenuEndpointEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == _readBinding || row.Id == _platformBinding).ExecuteCommandAsync();
                    break;
                case State.MenuDisabled:
                    await Database.Db.Updateable<GlobalMenuEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == ReadButton || row.Id == PlatformButton).ExecuteCommandAsync();
                    break;
            }

            return new ResetScope(this);
        }

        private sealed class ResetScope : IAsyncDisposable
        {
            private readonly MatrixFixture _fixture;

            public ResetScope(MatrixFixture fixture)
            {
                _fixture = fixture;
            }

            public async ValueTask DisposeAsync()
            {
                await _fixture.ResetAsync(State.Alive);
            }
        }

        public ISqlSugarClient Client(Subject subject)
        {
            var accessor = new SubjectAccessor(subject == Subject.SuperAdministratorMember ? SuperMember : Member, subject == Subject.SuperAdministratorMember);
            // 与正式宿主相同的装配：每个作用域创建连接时调用 SetDbAop，超管主体在那里跳过全局过滤器。
            var config = Database.Db.CurrentConnectionConfig;
            var scope = new SqlSugarScope(new List<ConnectionConfig> { new()
            {
                ConfigId = config.ConfigId, DbType = config.DbType, ConnectionString = config.ConnectionString, IsAutoCloseConnection = true,
                ConfigureExternalServices = config.ConfigureExternalServices, MoreSettings = config.MoreSettings, AopEvents = new AopEvents(),
            }, }, db => SqlSugarSetup.SetDbAop(db.GetConnectionScope(config.ConfigId), false, accessor));
            return scope;
        }

        public DefaultHttpContext Context(Subject subject, Path path)
        {
            var super = subject == Subject.SuperAdministratorMember;
            var userId = super ? SuperMember : Member;
            var context = new DefaultHttpContext();
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimConst.UserId, userId.ToString()), new Claim(ClaimConst.AccountType, ((int)(super ? AccountTypeEnum.SuperAdmin : AccountTypeEnum.SystemAdmin)).ToString()),
            }, "test"));
            context.Request.Method = "POST";
            context.Request.Headers.Add(ApplicationAuthorizationService.ApplicationIdHeaderName, _application.ToString());
            var route = path == Path.MixedScopePlatformRead ? PlatformRoute : ReadRoute;
            context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), 0, EndpointMetadataCollection.Empty, "probe"));
            return context;
        }

        /// <summary>探针端点及其绑定的行标识。</summary>
        private sealed record ProbeEndpoint(long EndpointId, long BindingId);

        private sealed class SubjectAccessor : IHttpContextAccessor
        {
            public SubjectAccessor(long userId, bool super)
            {
                HttpContext = new DefaultHttpContext();
                HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimConst.UserId, userId.ToString()), new Claim(ClaimConst.AccountType, ((int)(super ? AccountTypeEnum.SuperAdmin : AccountTypeEnum.SystemAdmin)).ToString()),
                }, "test"));
            }

            public HttpContext? HttpContext { get; set; }
        }

        public async Task DisposeAsync()
        {
            await Task.CompletedTask;
        }

        public void Dispose()
        {
            Database?.Dispose();
        }
    }
}
