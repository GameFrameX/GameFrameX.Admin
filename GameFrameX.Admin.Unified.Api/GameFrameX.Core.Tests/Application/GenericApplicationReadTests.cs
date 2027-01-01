using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory;
using GameFrameX.Core.Api;
using GameFrameX.Core.Const.MenuSeed;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using System.Net;
using System.Text.Json;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using MiniExcelLibs;
using SqlSugar;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Application;

/// <summary>通用读取经过正式 MVC、实时授权与 SqlSugar PostgreSQL 执行，使用专属可销毁测试库。</summary>
[Collection("MenuSeedCatalog")]
public sealed class GenericApplicationReadTests : IClassFixture<GenericApplicationReadTests.Fixture>
{
    private const string Category = "api/gameMailTemplateCategory/";
    private const string Channel = "api/channelDefinition/";
    private readonly Fixture _fixture;

    public GenericApplicationReadTests(Fixture fixture)
    {
        _fixture = fixture;
    }

    public sealed record QueryStatement(string Sql, SugarParameter[] Parameters);

    private sealed class QueryTraceFilter : Microsoft.AspNetCore.Mvc.Filters.IAsyncActionFilter
    {
        private readonly global::System.Collections.Concurrent.ConcurrentQueue<QueryStatement> _statements;

        public QueryTraceFilter(global::System.Collections.Concurrent.ConcurrentQueue<QueryStatement> statements)
        {
            _statements = statements;
        }

        public async Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context, Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
        {
            var database = context.HttpContext.RequestServices.GetRequiredService<GameFrameX.Core.SqlSugar.SqlSugarRepository<GameMailTemplateCategoryEntity>>().Context;
            database.Aop.OnLogExecuting = (sql, parameters) =>
            {
                if (sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && sql.Contains("game_mail_template_category_entity"))
                {
                    _statements.Enqueue(new QueryStatement(sql, parameters));
                }
            };
            try
            {
                await next();
            }
            finally
            {
                database.Aop.OnLogExecuting = null;
            }
        }
    }

    public sealed class Fixture : AuthorizationPipelineTestSuite.PipelineFixture, IAsyncLifetime
    {
        public Fixture() : base("c412_query")
        {
        }

        public global::System.Collections.Concurrent.ConcurrentQueue<QueryStatement> Statements { get; } = new();

        protected override void ConfigureServices(IServiceCollection services)
        {
            services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options => options.Filters.Add(new QueryTraceFilter(Statements)));
        }

        public new async Task InitializeAsync()
        {
            await base.InitializeAsync();
            EnsureAvailable();
            Database.Db.CodeFirst.InitTables<GameMailTemplateCategoryEntity, ChannelDefinitionEntity>();
            foreach (var prefix in new[] { Category, Channel })
            {
                foreach (var action in new[] { "page", "select", "selectString" })
                {
                    await Database.BindEndpointAsync("POST", (prefix + action).ToLowerInvariant(), AuthorizationPipelineDatabase.MailButton);
                }

                await Database.BindEndpointAsync("GET", (prefix + "detail").ToLowerInvariant(), AuthorizationPipelineDatabase.MailButton);
            }

            await Database.BindEndpointAsync("POST", (Channel + "export").ToLowerInvariant(), AuthorizationPipelineDatabase.ReaderButton);
            await ReloadEndpointCatalogAsync();
            foreach (var item in new[] { new { ApplicationId = ApplicationA, Name = "A-one" }, new { ApplicationId = ApplicationA, Name = "A-two" }, new { ApplicationId = ApplicationB, Name = "B-secret" } })
            {
                await Database.Db.Insertable(new GameMailTemplateCategoryEntity { ApplicationId = item.ApplicationId, Name = item.Name, Description = "read-test", Icon = "mail", IsEnabled = true }).ExecuteCommandAsync();
                await Database.Db.Insertable(new ChannelDefinitionEntity { ApplicationId = item.ApplicationId, Name = item.Name, Description = "read-test", Code = item.Name, Scope = ChannelScopeEnum.Business, PlatformCode = "test", IsEnabled = true }).ExecuteCommandAsync();
            }

            var evidenceDirectory = Environment.GetEnvironmentVariable("GFX_C412_QUERY_EVIDENCE_DIR");
            if (!string.IsNullOrEmpty(evidenceDirectory))
            {
                Directory.CreateDirectory(evidenceDirectory);
                var rows = new List<string> { "method\troute\tentity\tclassification\timplementation\tevidence_reference" };
                foreach (var endpoint in App.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>())
                {
                    var descriptor = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>();
                    var declaring = descriptor?.MethodInfo.DeclaringType;
                    if (declaring?.IsGenericType != true)
                    {
                        continue;
                    }

                    var action = endpoint.RoutePattern.RawText?.Split('/').Last();
                    if (action is not ("page" or "detail" or "select" or "selectString"))
                    {
                        continue;
                    }

                    var definition = declaring.GetGenericTypeDefinition();
                    if (definition != typeof(Service.Base.GenericCrudService<,,,,>)
                        && definition != typeof(Service.Base.GenericCrudSelectService<,,,,>))
                    {
                        continue;
                    }

                    var entity = declaring.GenericTypeArguments[0];
                    var verbs = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods;
                    var route = endpoint.RoutePattern.RawText!;
                    var evidence = route.StartsWith(Category, StringComparison.OrdinalIgnoreCase) || string.Equals(route, Channel + "page", StringComparison.OrdinalIgnoreCase)
                        ? "GenericApplicationReadTests:formal-HTTP-regression-see-TRX"
                        : "shared-implementation-only;per-route-HTTP-evidence-owned-by-domain-group";
                    rows.Add($"{string.Join(',', verbs)}\t{route}\t{entity.FullName}\t{(ApplicationReadQuery.Supports(entity) ? "application-sql-scope" : "domain-platform-policy")}\t{definition.Name}\t{evidence}");
                }

                rows.Add($"POST\t{Channel}export\t{typeof(ChannelDefinitionEntity).FullName}\tapplication-sql-scope\tGenericCrudService.ExportCoreAsync\tGenericApplicationReadTests:formal-HTTP-and-Excel-regression-see-TRX");
                await File.WriteAllLinesAsync(Path.Combine(evidenceDirectory, "C412-query-inventory.tsv"), rows.Take(1).Concat(rows.Skip(1).Order(StringComparer.Ordinal)));
            }
        }
    }

    [SkippableFact]
    public async Task Page_FiltersBeforeCountAndPaging_WithoutApplicationIdInResponse()
    {
        using (var client = _fixture.CreateClient())
        {
            var names = new List<string>();
            var statements = _fixture.Statements;
            statements.Clear();
            for (var page = 1; page <= 2; page++)
            {
                using (var response = await _fixture.SendAsync(client, Category + "page", AuthorizationPipelineDatabase.Member,
                           new { Page = page, PageSize = 1, OrderBy = "Name", IsDescending = false }, applicationId: _fixture.ApplicationA))
                {
                    var data = await Data(response);
                    Assert.Equal(2, data.GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                    names.Add(Assert.Single(data.GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray()).GetProperty(nameof(GameMailTemplateCategoryResponse.Name)).GetString()!);
                }
            }

            Assert.Equal(new[] { "A-one", "A-two" }, names);
            var evidenceDirectory = Environment.GetEnvironmentVariable("GFX_C412_QUERY_EVIDENCE_DIR");
            if (!string.IsNullOrEmpty(evidenceDirectory))
            {
                var evidence = new List<string>();
                foreach (var statement in statements)
                {
                    evidence.Add(statement.Sql);
                    var plan = await _fixture.Database.Db.Ado.GetDataTableAsync("EXPLAIN " + statement.Sql, statement.Parameters);
                    evidence.AddRange(plan.Rows.Cast<global::System.Data.DataRow>().Select(row => row[0].ToString()!));
                }

                await File.WriteAllLinesAsync(Path.Combine(evidenceDirectory, "C412-query-page-plans.txt"), evidence);
            }
        }
    }

    [SkippableTheory]
    [InlineData("select")]
    [InlineData("selectString")]
    public async Task Selectors_OnlyReturnTargetApplication(string action)
    {
        using (var client = _fixture.CreateClient())
        {
            using (var response = await _fixture.SendAsync(client, Category + action, AuthorizationPipelineDatabase.Member, new { PageSize = 20 }, applicationId: _fixture.ApplicationA))
            {
                var data = await Data(response);
                Assert.Equal(new[] { "A-one", "A-two" }, data.EnumerateArray().Select(row => row.GetProperty(nameof(BaseSelectPageResponse.Value)).GetString()).Order().ToArray());
            }
        }
    }

    [SkippableFact]
    public async Task Detail_ActualGetAuthorizes_AndUnknownAndCrossApplicationReturnSameData()
    {
        using (var client = _fixture.CreateClient())
        {
            var own = await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().Where(row => row.ApplicationId == _fixture.ApplicationA).FirstAsync();
            var other = await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().Where(row => row.ApplicationId == _fixture.ApplicationB).FirstAsync();
            using (var response = await _fixture.SendAsync(client, HttpMethod.Get, Category + "detail?id=" + own.Id, AuthorizationPipelineDatabase.Member, applicationId: _fixture.ApplicationA))
            {
                Assert.Equal(own.Id, (await Data(response)).GetProperty(nameof(GameMailTemplateCategoryResponse.Id)).GetInt64());
                using (var hidden = await _fixture.SendAsync(client, HttpMethod.Get, Category + "detail?id=" + other.Id, AuthorizationPipelineDatabase.Member, applicationId: _fixture.ApplicationA))
                {
                    using (var missing = await _fixture.SendAsync(client, HttpMethod.Get, Category + "detail?id=9223372036854775806", AuthorizationPipelineDatabase.Member, applicationId: _fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                        Assert.Equal(hidden.StatusCode, missing.StatusCode);
                        var hiddenError = await Json(hidden);
                        var missingError = await Json(missing);
                        Assert.Equal(hiddenError.GetProperty("code").GetInt32(), missingError.GetProperty("code").GetInt32());
                        Assert.Equal(hiddenError.GetProperty("message").GetString(), missingError.GetProperty("message").GetString());
                    }
                }
            }
        }
    }

    [SkippableTheory]
    [InlineData("page", false)]
    [InlineData("select", false)]
    [InlineData("selectString", false)]
    [InlineData("detail", true)]
    public async Task VisibleApplicationWithoutAction_IsForbidden_AndNoMembershipIsNotFound(string action, bool get)
    {
        using (var client = _fixture.CreateClient())
        {
            var method = get ? HttpMethod.Get : HttpMethod.Post;
            var route = Category + action + (get ? "?id=1" : "");
            using (var forbidden = await _fixture.SendAsync(client, method, route, AuthorizationPipelineDatabase.Member, applicationId: _fixture.ApplicationB))
            {
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
                using (var hidden = await _fixture.SendAsync(client, method, route, AuthorizationPipelineDatabase.Outsider, applicationId: _fixture.ApplicationA))
                {
                    using (var absent = await _fixture.SendAsync(client, method, route, AuthorizationPipelineDatabase.Outsider, applicationId: long.MaxValue))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
                        Assert.Equal(hidden.StatusCode, absent.StatusCode);
                        Assert.Equal((await Json(hidden)).GetProperty("code").GetInt32(), (await Json(absent)).GetProperty("code").GetInt32());
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task ClearedFilterProjection_PageAndExcelHaveSameApplicationRows_ExportRequiresOwnAction()
    {
        using (var client = _fixture.CreateClient())
        {
            using (var page = await _fixture.SendAsync(client, Channel + "page", AuthorizationPipelineDatabase.Member, new { Page = 1, PageSize = 20 }, applicationId: _fixture.ApplicationA))
            {
                var names = (await Data(page)).GetProperty(nameof(SqlSugarPagedList<object>.Items)).EnumerateArray().Select(row => row.GetProperty(nameof(GameMailTemplateCategoryResponse.Name)).GetString()).Order().ToArray();
                Assert.Equal(new[] { "A-one", "A-two" }, names);
                var body = new { Query = new { Page = 1, PageSize = 20 }, Columns = new[] { new { Field = "Name", Header = "Name" } }, Range = 0 };
                using (var denied = await _fixture.SendAsync(client, Channel + "export", AuthorizationPipelineDatabase.Member, body, applicationId: _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                    using (var exported = await _fixture.SendAsync(client, Channel + "export", AuthorizationPipelineDatabase.OperatorA, body, applicationId: _fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
                        await using (var stream = new MemoryStream(await exported.Content.ReadAsByteArrayAsync()))
                        {
                            var rows = MiniExcel.Query(stream, true).Cast<IDictionary<string, object>>().Select(row => row["Name"].ToString()).Order().ToArray();
                            Assert.Equal(names, rows);
                            var currentPage = new { Query = new { Page = 1, PageSize = 1, OrderBy = "Name", IsDescending = false }, Columns = new[] { new { Field = "Name", Header = "Name" } }, Range = 1 };
                            using (var currentExport = await _fixture.SendAsync(client, Channel + "export", AuthorizationPipelineDatabase.OperatorA, currentPage, applicationId: _fixture.ApplicationA))
                            {
                                Assert.Equal(HttpStatusCode.OK, currentExport.StatusCode);
                                await using (var currentStream = new MemoryStream(await currentExport.Content.ReadAsByteArrayAsync()))
                                {
                                    Assert.Equal("A-one", Assert.Single(MiniExcel.Query(currentStream, true).Cast<IDictionary<string, object>>())["Name"].ToString());
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task Revocation_IsEffectiveOnNextRead_AndSuperAdministratorNeedsMembership()
    {
        using (var client = _fixture.CreateClient())
        {
            const long userId = 412001;
            await _fixture.Database.SeedBusinessUserAsync(userId, "read-revoked");
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, userId, _fixture.MailRole);
            using (var before = await _fixture.SendAsync(client, Category + "page", userId, applicationId: _fixture.ApplicationA))
            {
                Assert.Equal(2, (await Data(before)).GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                await _fixture.Database.RevokeMembershipAsync(_fixture.ApplicationA, userId);
                using (var after = await _fixture.SendAsync(client, Category + "page", userId, applicationId: _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
                    using (var root = await _fixture.SendAsync(client, Category + "page", AuthorizationPipelineDatabase.SuperAdministrator, superAdministrator: true, applicationId: _fixture.ApplicationA))
                    {
                        Assert.Equal(HttpStatusCode.NotFound, root.StatusCode);
                    }
                }
            }
        }
    }


    [SkippableFact]
    public async Task ActualReadActions_RequireTheirOwnGrant_ForGetAndPost()
    {
        using (var client = _fixture.CreateClient())
        {
            const long userId = 412002, pageId = 412101;
            var detailId = StableSeedId.Menu("gameMailTemplateCategoryEntity:detail");
            await _fixture.Database.SeedBusinessUserAsync(userId, "page-only-reader");
            await _fixture.Database.SeedButtonAsync(pageId, "readProof:page");
            var pageRole = await _fixture.Database.SeedRoleAsync("PAGE_ONLY_READ", RoleUsageEnum.ApplicationTemplate, false, pageId);
            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, userId, pageRole);
            await _fixture.Database.BindEndpointAsync("POST", (Category + "page").ToLowerInvariant(), pageId);
            await _fixture.Database.BindEndpointAsync("GET", (Category + "detail").ToLowerInvariant(), detailId);
            await _fixture.ReloadEndpointCatalogAsync();
            using (var page = await _fixture.SendAsync(client, Category + "page", userId, applicationId: _fixture.ApplicationA))
            {
                Assert.Equal(2, (await Data(page)).GetProperty(nameof(SqlSugarPagedList<object>.Total)).GetInt32());
                var row = await _fixture.Database.Db.Queryable<GameMailTemplateCategoryEntity>().Where(item => item.ApplicationId == _fixture.ApplicationA).FirstAsync();
                using (var denied = await _fixture.SendAsync(client, HttpMethod.Get, Category + "detail?id=" + row.Id, userId, applicationId: _fixture.ApplicationA))
                {
                    Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                    var detailRole = await _fixture.Database.SeedRoleAsync("EXPLICIT_DETAIL_READ", RoleUsageEnum.ApplicationTemplate, false, detailId);
                    await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, userId, detailRole);
                    using (var allowed = await _fixture.SendAsync(client, HttpMethod.Get, Category + "detail?id=" + row.Id, userId, applicationId: _fixture.ApplicationA))
                    {
                        Assert.Equal(row.Id, (await Data(allowed)).GetProperty(nameof(GameMailTemplateCategoryResponse.Id)).GetInt64());
                        const long selectorId = 412103;
                        await _fixture.Database.Db.Insertable(new Entity.Global.GlobalMenuEntity
                        {
                            Id = selectorId, Pid = pageId, Type = MenuTypeEnum.Button, Key = "readProof:selector",
                            Permission = MenuSeedRouteName.Of<GameMailTemplateCategoryController>(nameof(GameMailTemplateCategoryController.SelectStringAsync)),
                            Title = "只读选择器独立动作", IsHide = true, IsEnabled = true, IsDeleted = false
                        }).ExecuteCommandAsync();
                        await _fixture.Database.BindEndpointAsync("POST", (Category + "selectString").ToLowerInvariant(), selectorId);
                        await _fixture.ReloadEndpointCatalogAsync();
                        using (var selectorDenied = await _fixture.SendAsync(client, Category + "selectString", userId, applicationId: _fixture.ApplicationA))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, selectorDenied.StatusCode);
                            var selectorRole = await _fixture.Database.SeedRoleAsync("EXPLICIT_SELECTOR_READ", RoleUsageEnum.ApplicationTemplate, false, selectorId);
                            await _fixture.Database.SeedMembershipAsync(_fixture.ApplicationA, userId, selectorRole);
                            using (var selectorAllowed = await _fixture.SendAsync(client, Category + "selectString", userId, applicationId: _fixture.ApplicationA))
                            {
                                Assert.Equal(2, (await Data(selectorAllowed)).GetArrayLength());
                            }
                        }
                    }
                }
            }
        }
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        return JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(0, json.GetProperty("code").GetInt32());
        return json.GetProperty("data");
    }
}