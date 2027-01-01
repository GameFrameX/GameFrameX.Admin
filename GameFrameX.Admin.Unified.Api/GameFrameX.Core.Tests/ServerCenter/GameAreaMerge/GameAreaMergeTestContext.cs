using System.Net;
using System.Security.Claims;
using System.Text.Json;
using GameFrameX.Application.ServerCenter.GameAreaMerge;
using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Http;
using SqlSugar;

namespace GameFrameX.Core.Tests.ServerCenter.GameAreaMerge;

internal sealed class GameAreaMergeTestContext : IDisposable
{
    private readonly AuthorizationPipelineDatabase _owner;
    private readonly HttpContext? _previousContext = new HttpContextAccessor().HttpContext;
    public long ApplicationId { get; }
    public long OtherApplicationId { get; }
    private readonly HttpClient _httpClient;
    public ISqlSugarClient Database => _owner.Db;
    public HttpContextAccessor Accessor { get; } = new() { HttpContext = new DefaultHttpContext() };
    public MergeHandler Handler { get; } = new();
    public GameAreaMergeService Service { get; }

    public GameAreaMergeTestContext()
    {
        PostgresTestDatabase? postgres = null;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresTestDatabase.ConnectionStringEnvironmentVariable))
            && !PostgresTestDatabase.TryCreate(out postgres, out var reason, "c411_merge_regression"))
        {
            throw new InvalidOperationException(reason);
        }

        _owner = new AuthorizationPipelineDatabase(postgres);
        ApplicationId = _owner.SeedApplicationAsync("merge-a").GetAwaiter().GetResult();
        OtherApplicationId = _owner.SeedApplicationAsync("merge-b").GetAwaiter().GetResult();
        foreach (var identifier in new long[] { 11, 12, 13 })
        {
            _owner.SeedBusinessUserAsync(identifier, $"merge-{identifier}").GetAwaiter().GetResult();
        }

        const long button = 782001;
        _owner.SeedButtonAsync(button, "merge-regression:operate").GetAwaiter().GetResult();
        var writer = _owner.SeedRoleAsync("merge-writer", RoleUsageEnum.ApplicationTemplate, false, button).GetAwaiter().GetResult();
        var reader = _owner.SeedRoleAsync("merge-no-actions", RoleUsageEnum.ApplicationTemplate, false).GetAwaiter().GetResult();
        foreach (var identifier in new long[] { 11, 12 })
        {
            _owner.SeedMembershipAsync(ApplicationId, identifier, writer).GetAwaiter().GetResult();
        }

        _owner.SeedMembershipAsync(ApplicationId, 13, reader).GetAwaiter().GetResult();
        long endpointId = 782010;
        foreach (var action in new[] { "add", "dryRun", "approve", "execute", "cancel", "detail", "page" })
        {
            ReadServiceTestAuthorization.Insert(Database, new GlobalApiEndpointEntity
            {
                Id = endpointId, HttpMethod = action == "detail" ? "GET" : "POST",
                RoutePath = $"api/gameareamerge/{action}".ToLowerInvariant(), IsEnabled = true, IsOrphan = false, IsDeleted = false
            });
            ReadServiceTestAuthorization.Insert(Database, new GlobalMenuEndpointEntity { Id = endpointId + 100, EndpointId = endpointId, MenuId = button });
            endpointId++;
        }

        ReadServiceTestAuthorization.Insert(Database, new GlobalApiEndpointEntity
        {
            Id = endpointId, HttpMethod = "POST", RoutePath = "api/gamearea/page", IsEnabled = true, IsOrphan = false, IsDeleted = false
        });
        ReadServiceTestAuthorization.Insert(Database, new GlobalMenuEndpointEntity { Id = endpointId + 100, EndpointId = endpointId, MenuId = button });
        Database.CodeFirst.InitTables(typeof(GameAreaMergePlanEntity), typeof(GameAreaEntity), typeof(GameAreaClassifyEntity));
        ReadServiceTestAuthorization.Insert(Database, new GameAreaClassifyEntity { Id = 10, ApplicationId = ApplicationId, Name = "合服测试分类", LocalizationKey = "area", IsEnabled = true, IsDeleted = false });
        foreach (var identifier in new long[] { 101, 102, 103, 104 })
        {
            ReadServiceTestAuthorization.Insert(Database, new GameAreaEntity
            {
                Id = identifier, ApplicationId = ApplicationId, Name = $"合服区服{identifier}", ClassifyId = 10, IsEnabled = true, IsDeleted = false, RowVersion = 0,
                HttpManageUrl = "http://127.0.0.1:22390", TcpSocketUrl = "tcp://localhost", WebSocketUrl = "ws://localhost",
                ServerVersion = "1", ServerType = "normal", LocalizationKey = "area", AllowedPlayerProfile = "{}",
                ServerEvents = "[]", AccessControls = "{}", ServerContainerId = "", ServerParams = "{}", AppVersion = "1",
                GmApiPrefix = "gm/api", ControlApiPrefix = "control", OnlineAdminApiPrefix = "online/admin"
            });
        }

        Login(11);
        _httpClient = new HttpClient(Handler);
        var client = new GameAreaMergeClient(_httpClient, new OnlineServerEndpointResolver(), Repository<GameAreaEntity>(),
            new OnlineScopeContextFactory(Repository<GameAreaEntity>()));
        Service = new GameAreaMergeService(Repository<GameAreaMergePlanEntity>(), Repository<GameAreaEntity>(), client, new CurrentUserContext(Accessor));
    }

    public SqlSugarRepository<T> Repository<T>() where T : EntityBase, new()
    {
        return new SqlSugarRepository<T> { Context = Database };
    }

    public void Login(long identifier)
    {
        Accessor.HttpContext!.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimConst.UserId, identifier.ToString()),
            new Claim(ClaimConst.AccountType, ((int)AccountTypeEnum.SystemAdmin).ToString())
        }, "test"));
        Accessor.HttpContext.Request.Headers[ApplicationAuthorizationService.ApplicationIdHeaderName] = ApplicationId.ToString();
    }

    public GameAreaMergeService For(string action, string controller = "gameAreaMerge")
    {
        var route = $"api/{controller}/{action}";
        Accessor.HttpContext!.Request.Method = action == "detail" ? "GET" : "POST";
        Accessor.HttpContext.Request.Path = "/" + route;
        Accessor.HttpContext.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), 0, EndpointMetadataCollection.Empty, route));
        return Service;
    }

    // 独立 HTTP 请求各持有自己的身份上下文、连接和事务。
    public Task<bool> ConcurrentRequestAsync(string action, Func<GameAreaMergeService, Task> operation)
    {
        var userId = long.Parse(Accessor.HttpContext!.User.FindFirst(ClaimConst.UserId)!.Value);
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(async () =>
            {
                using (var connection = new SqlSugarScope(new List<ConnectionConfig> { Database.CurrentConnectionConfig }))
                {
                    SqlSugarUnifiedConfig.ConfigureBaseFilters(connection);
                    ReadServiceTestAuthorization.Enter("api/gameAreaMerge/" + action, userId, ApplicationId);
                    var areas = new SqlSugarRepository<GameAreaEntity> { Context = connection };
                    var client = new GameAreaMergeClient(_httpClient, new OnlineServerEndpointResolver(), areas, new OnlineScopeContextFactory(areas));
                    var service = new GameAreaMergeService(new SqlSugarRepository<GameAreaMergePlanEntity> { Context = connection }, areas, client, new CurrentUserContext(new HttpContextAccessor()));
                    try
                    {
                        await operation(service);
                        return true;
                    }
                    catch (Exceptions.BusinessException)
                    {
                        return false;
                    }
                }
            });
        }
    }

    public Task<GameAreaMergePlanResponse> CreateAsync()
    {
        return For("add").AddAsync(new CreateGameAreaMergePlanRequest
        {
            TargetServerId = 101, SourceServerIds = new List<long> { 103, 102 }, Reason = "合服演练"
        });
    }

    public async Task<GameAreaMergePlanResponse> ApproveAsync()
    {
        var plan = await CreateAsync();
        await For("dryRun").DryRunAsync(new BaseIdRequest { Id = plan.Id });
        Login(12);
        return await For("approve").ApproveAsync(new ApproveGameAreaMergePlanRequest { Id = plan.Id, ReviewerOperatorId = 12, Reason = "复核无全局数据写入" });
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _owner.Dispose();
        Accessor.HttpContext = _previousContext;
    }

    internal sealed class MergeHandler : HttpMessageHandler
    {
        public long GlobalRowsTouched { get; set; }
        public bool AlreadyExecuted { get; set; }
        public string? FailAction { get; set; }
        public Func<Task>? OnExecuteAsync { get; set; }
        public List<string> Actions { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var action = request.RequestUri!.Segments.Last();
            Actions.Add(action);
            if (action == FailAction)
            {
                throw new HttpRequestException("test failure");
            }

            using (var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
            {
                var payload = document.RootElement;
                Assert.Equal(101, payload.GetProperty("ServerId").GetInt64());
                Assert.Equal(101, payload.GetProperty("TargetServerId").GetInt64());
                Assert.Equal("102,103", payload.GetProperty("SourceServerIds").GetString());
            }

            if (action == "execute_server_merge")
            {
                if (OnExecuteAsync != null)
                {
                    await OnExecuteAsync();
                }

                cancellationToken.ThrowIfCancellationRequested();
            }

            var report = new GameAreaMergeReportResponse
            {
                PlanId = "merge-101-102-103", TargetServerId = 101, SourceServerIds = new List<long> { 102, 103 },
                DryRun = action == "dry_run_server_merge", AlreadyExecuted = AlreadyExecuted,
                RowKeySchemaVersion = 1, GlobalDomainRowsTouched = GlobalRowsTouched,
                Steps = new List<GameAreaMergeReportStepResponse> { new() { Step = "players", AffectedCount = 20, Details = new Dictionary<string, long> { ["sourceRows"] = 20 } } }
            };
            var response = new OnlineApiResponse<GameAreaMergeReportResponse> { Code = 0, MessageKey = "ok", RequestId = "merge-test", Data = report };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(HttpJsonResultData<string>.Success(JsonHelper.Serialize(response)).ToString())
            };
        }
    }
}