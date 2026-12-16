using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Global;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace GameFrameX.Core.Tests.Authorization;

public class JwtCatalogFailureTests
{
    [SkippableFact]
    public async Task CatalogReadInterruption_LogsEndpointAndPropagatesOriginalFailure_ThenRecovers()
    {
        Skip.If(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(PostgresTestDatabase.ConnectionStringEnvironmentVariable)),
            "需要专属 PostgreSQL 测试库");
        const string route = "gameAppPackage/list";
        using var database = new LegacyAdminTestDatabase(route);
        var cache = new InterruptibleCatalogCache();
        var logger = new RecordingLogger();
        var accessor = new HttpContextAccessor();
        var collection = new ServiceCollection();
        collection.AddOptions();
        collection.AddLogging();
        collection.AddSingleton<ILogger<JwtHandler>>(logger);
        collection.AddSingleton<IHttpContextAccessor>(accessor);
        collection.AddSingleton<ICache>(cache);
        collection.AddSingleton<ISqlSugarClient>(database.MainDb);
        collection.AddSingleton<SqlSugarRepository<GlobalMenuEntity>>(database.Repository<GlobalMenuEntity>());
        collection.AddSingleton<SqlSugarRepository<GlobalApiEndpointEntity>>(database.Repository<GlobalApiEndpointEntity>());
        collection.AddSingleton<SqlSugarRepository<GlobalMenuEndpointEntity>>(database.Repository<GlobalMenuEndpointEntity>());
        collection.AddScoped<CurrentUserContext>();
        collection.AddScoped<GlobalMenuService>();
        collection.AddScoped<SystemCacheService>();
        collection.AddScoped<ApplicationAuthorizationService>();
        using var provider = collection.BuildServiceProvider();
        using var scope = provider.CreateScope();

        DefaultHttpContext NewRequest()
        {
            database.Enter(route);
            var context = Assert.IsType<DefaultHttpContext>(accessor.HttpContext);
            context.RequestServices = scope.ServiceProvider;
            return context;
        }

        Assert.True(await JwtHandler.CheckAuthorizeAsync(NewRequest()));
        cache.Remove(CacheConst.KeyEndpointByRoute);
        var failure = new IOException("fixture-private-detail");
        cache.Failure = failure;
        var interrupted = NewRequest();
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => JwtHandler.CheckAuthorizeAsync(interrupted)));
        Assert.False(interrupted.Items.ContainsKey("AuthorizedApplicationId"));
        Assert.False(cache.ContainsKey(CacheConst.KeyEndpointByRoute));
        var diagnostic = Assert.Single(logger.Errors);
        Assert.Contains("GET api/gameapppackage/list", diagnostic, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(nameof(IOException), diagnostic);
        Assert.DoesNotContain(failure.Message, diagnostic);

        cache.Failure = null;
        Assert.True(await JwtHandler.CheckAuthorizeAsync(NewRequest()));
    }

    private sealed class InterruptibleCatalogCache : MemoryCacheService, ICache
    {
        public IOException? Failure { get; set; }

        T ICache.Get<T>(string key)
        {
            if (key == CacheConst.KeyEndpointByRoute && Failure != null) throw Failure;
            return base.Get<T>(key);
        }
    }

    private sealed class RecordingLogger : ILogger<JwtHandler>
    {
        public List<string> Errors { get; } = new();
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (level == LogLevel.Error) Errors.Add(formatter(state, exception) + exception?.ToString());
        }
    }
}
