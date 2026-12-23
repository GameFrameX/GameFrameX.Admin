using System.Text;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

[Collection("MenuSeedCatalog")]
public sealed class RuntimeCredentialAttributionTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OptionalAndStartupCredentials_SwitchApplications_WithoutTrustingFailures(bool postgres)
    {
        using (var fixture = new Database(postgres))
        {
            var db = fixture.Db;
            Seed(db, new ApplicationEntity { Id = 101, Code = "a", Name = "a" }, new ApplicationEntity { Id = 202, Code = "b", Name = "b" });
            Seed(db, Key(11, 101, "a", "secret-a"), Key(22, 202, "b", "secret-b"));
            var resolver = new ApplicationRuntimeResolver(db);
            foreach (var startup in new[] { false, true })
            {
                var a = await Validate(db, "a", "secret-a", enabled: startup, startup: startup);
                var b = await Validate(db, "b", "secret-b", enabled: startup, startup: startup);
                Assert.Equal(101, await resolver.RequireAsync(a));
                Assert.Equal(202, await resolver.RequireAsync(b));
                Assert.Equal(101, await resolver.RequireAsync(a));
                var bad = await Validate(db, "a", "wrong", enabled: startup, startup: startup);
                Assert.False(bad.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem));
                await Reject(resolver, bad, 403);
                var unsigned = await Validate(db, null, null, enabled: startup, startup: startup);
                Assert.Equal(200, unsigned.Response.StatusCode);
                await Reject(resolver, unsigned, 403);
            }
            var machine = new DefaultHttpContext();
            machine.Items[ApplicationRuntimeResolver.VerifiedMachineApplicationItem] = 202L;
            machine.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new PublicStartupEndpointAttribute()), "startup"));
            await Invoke(db, machine, enabled: true);
            Assert.Equal(202, await resolver.RequireAsync(machine));
            var audit = await Validate(db, "a", "wrong", enabled: true, mode: RiskEnforcementModeEnum.AuditOnly);
            await Reject(resolver, audit, 403);
            var open = await Validate(db, "a", "wrong", enabled: true, mode: RiskEnforcementModeEnum.FailOpen);
            await Reject(resolver, open, 403);
            var closed = await Validate(db, "a", "wrong", enabled: true);
            Assert.Equal(401, closed.Response.StatusCode);
            Assert.Contains("60101", ReadResponse(closed));
            var unknown = await Validate(db, "missing", "secret-a", enabled: true);
            Assert.Contains("60102", ReadResponse(unknown));
            await db.Updateable<AppSignatureKeyEntity>().SetColumns(x => x.IsEnabled == false).Where(x => x.Id == 11).ExecuteCommandAsync();
            var disabled = await Validate(db, "a", "secret-a", enabled: true);
            Assert.Contains("60103", ReadResponse(disabled));
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LegacyGlobalWire_RequiresMigrationAndNoOtherApplicationHistory(bool postgres)
    {
        using (var fixture = new Database(postgres))
        {
            var db = fixture.Db;
            Seed(db, new ApplicationEntity { Id = 101, Code = "old", Name = "old" });
            Seed(db, new GameAppPackageEntity { Id = 301, ApplicationId = 101, Name = "old-package", PackageName = "old.package" });
            Seed(db, new GameAreaEntity { Id = 401, ApplicationId = 101, Name = "old-area" });
            var resolver = new ApplicationRuntimeResolver(db);
            if (OwnershipMigrationDatabaseGate.Tables(db).Contains(OwnershipMigrationDatabaseGate.CheckpointTable))
                { await db.Deleteable<OwnershipMigrationDatabaseGate.MigrationCheckpoint>().ExecuteCommandAsync(); }
            var context = await Validate(db, null, "legacy-global");
            Assert.True(context.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedLegacySignatureItem));
            await Reject(resolver, context, 403);
            OwnershipMigrationDatabaseGate.MarkCompleted(db, 0, "fresh-install");
            await Reject(resolver, context, 403);
            await db.Deleteable<OwnershipMigrationDatabaseGate.MigrationCheckpoint>().ExecuteCommandAsync();
            OwnershipMigrationDatabaseGate.MarkCompleted(db, 999, "wrong-old-application");
            await Reject(resolver, context, 403);
            await db.Deleteable<OwnershipMigrationDatabaseGate.MigrationCheckpoint>().ExecuteCommandAsync();
            OwnershipMigrationDatabaseGate.MarkCompleted(db, 101, "verified-old-backup");
            Assert.Equal(101, await resolver.RequireAsync(context, 301, 401));
            Seed(db, Key(11, 101, "old-ring", "ring-secret"));
            Assert.Equal(101, await resolver.RequireAsync(await Validate(db, null, "ring-secret")));
            await Reject(resolver, context, 404, packageId: 999);
            await Reject(resolver, context, 404, areaId: 999);
            var invalid = await Validate(db, null, "wrong");
            Assert.False(invalid.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedLegacySignatureItem));
            await Reject(resolver, invalid, 403);
            var original = await Validate(db, null, "legacy-global", cache: fixture.Cache);
            var duplicate = new DefaultHttpContext();
            duplicate.Request.Method = original.Request.Method;
            duplicate.Request.Path = original.Request.Path;
            duplicate.Request.Headers["Signature"] = original.Request.Headers["Signature"];
            await Invoke(db, duplicate, cache: fixture.Cache);
            await Reject(resolver, duplicate, 403);
            Seed(db, new ApplicationEntity { Id = 202, Code = "other", Name = "other" });
            Seed(db, new GameAppPackageEntity { Id = 302, ApplicationId = 202, Name = "foreign", PackageName = "foreign.package" });
            Seed(db, new GameAreaEntity { Id = 402, ApplicationId = 202, Name = "foreign" });
            var signed = await Validate(db, "old-ring", "ring-secret");
            Assert.Equal(101, await resolver.RequireAsync(signed, 301, 401));
            await Reject(resolver, signed, 404, packageId: 302);
            await Reject(resolver, signed, 404, areaId: 402);
            await Reject(resolver, context, 403);
            await db.Updateable<ApplicationEntity>().SetColumns(x => x.IsEnabled == false).Where(x => x.Id == 202).ExecuteCommandAsync();
            await Reject(resolver, context, 403);
            await db.Updateable<ApplicationEntity>().SetColumns(x => x.IsDeleted == true).Where(x => x.Id == 202).ExecuteCommandAsync();
            await Reject(resolver, context, 403);
            // 上一场景刻意保留的软删除历史须物理移出夹具，才能独立验证唯一旧应用被停用。
            await db.Deleteable<GameAppPackageEntity>().Where(x => x.Id == 302).ExecuteCommandAsync();
            await db.Deleteable<GameAreaEntity>().Where(x => x.Id == 402).ExecuteCommandAsync();
            await db.Ado.ExecuteCommandAsync("DELETE FROM application_entity WHERE id=202");
            await db.Updateable<ApplicationEntity>().SetColumns(x => x.IsEnabled == false).Where(x => x.Id == 101).ExecuteCommandAsync();
            await Reject(resolver, context, 404);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VerifiedRecord_RechecksPrimaryKeyOriginalApplicationKidAndLease(bool postgres)
    {
        using (var fixture = new Database(postgres))
        {
            var db = fixture.Db;
            Seed(db, new ApplicationEntity { Id = 101, Code = "a", Name = "a" }, new ApplicationEntity { Id = 202, Code = "b", Name = "b" });
            var resolver = new ApplicationRuntimeResolver(db);
            foreach (var change in new[] { "rename", "move", "disable", "delete", "expire", "future", "duplicate", "replace" })
            {
                // 每种生命周期变化从相同的物理记录开始，包括清理上一场景中已软删除的凭证。
                db.DbMaintenance.TruncateTable<AppSignatureKeyEntity>();
                Seed(db, Key(11, 101, "a", "secret-a"));
                var context = await Validate(db, "a", "secret-a");
                Assert.Equal(new VerifiedSignatureKey(11, 101, "a"), context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem]);
                Assert.Equal(101, await resolver.RequireAsync(context));
                var key = await db.Queryable<AppSignatureKeyEntity>().InSingleAsync(11);
                switch (change)
                {
                    case "rename": key.Kid = "renamed"; break;
                    case "move": key.ApplicationId = 202; break;
                    case "disable": key.IsEnabled = false; break;
                    case "delete": key.IsDeleted = true; break;
                    case "expire": key.ExpireTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); break;
                    case "future": key.NotBeforeTime = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(); break;
                    case "duplicate": Seed(db, Key(22, 202, "a", "other-secret")); break;
                    case "replace":
                        await db.Deleteable<AppSignatureKeyEntity>().Where(x => x.Id == 11).ExecuteCommandAsync();
                        Seed(db, Key(22, 202, "a", "secret-a"));
                        break;
                }
                if (change != "replace") { await db.Updateable(key).ExecuteCommandAsync(); }
                await Reject(resolver, context, 403);
                if (change == "rename")
                    { Assert.Equal(101, await resolver.RequireAsync(await Validate(db, "renamed", "secret-a"))); }
                if (change == "duplicate")
                {
                    Assert.Equal(SignatureKeyLookupResult.NotFound, (await new SignatureKeyResolver(db).ResolveAsync("a")).Result);
                    await Reject(resolver, await Validate(db, "a", "secret-a"), 403);
                    await Reject(resolver, await Validate(db, null, "secret-a"), 403);
                }
            }
            Seed(db, Key(33, 101, "same-secret", "secret-a"));
            var ambiguous = await Validate(db, null, "secret-a");
            Assert.False(ambiguous.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedSignatureKeyItem));
            Assert.False(ambiguous.Items.ContainsKey(ApplicationRuntimeResolver.VerifiedLegacySignatureItem));
            await Reject(resolver, ambiguous, 403);
        }
    }

    private static async Task Reject(ApplicationRuntimeResolver resolver, HttpContext context, int status, long? packageId = null, long? areaId = null)
    {
        var error = await Assert.ThrowsAsync<BadHttpRequestException>(() => resolver.RequireAsync(context, packageId, areaId));
        Assert.Equal(status, error.StatusCode);
    }

    private static long nonce;
    private static async Task<DefaultHttpContext> Validate(ISqlSugarClient db, string? kid, string? secret, bool enabled = false,
        bool startup = false, RiskEnforcementModeEnum mode = RiskEnforcementModeEnum.FailClosed, ICache? cache = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/runtime-proof";
        if (startup) { context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new PublicStartupEndpointAttribute()), "startup")); }
        if (secret != null)
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var mid = (ulong)Interlocked.Increment(ref nonce);
            // 旧客户端线格式独立拼接，不复用服务端验签串生成器。
            var message = kid == null ? $"v1\nPOST\n/runtime-proof\n\n{ts}\n{mid}\ne3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
                : CanonicalRequestBuilder.BuildV2Message("POST", "/runtime-proof", "", kid, ts, mid.ToString(), Array.Empty<byte>());
            var mac = Convert.ToBase64String(CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(secret), message));
            context.Request.Headers["Signature"] = kid == null ? $"v1;{ts};{mid};{mac}" : $"v2;{kid};{ts};{mid};{mac}";
        }
        await Invoke(db, context, enabled, mode, cache);
        return context;
    }

    private static async Task Invoke(ISqlSugarClient db, DefaultHttpContext context, bool enabled = false,
        RiskEnforcementModeEnum mode = RiskEnforcementModeEnum.FailClosed, ICache? cache = null)
    {
        using (var services = new ServiceCollection().AddSingleton<IGameAppRiskEnforcementModeResolver>(new Mode(mode)).BuildServiceProvider())
        {
            context.RequestServices = services;
            context.Response.Body = new MemoryStream();
            await new SignatureValidationMiddleware(_ => Task.CompletedTask).InvokeAsync(context,
                Options.Create(new SignatureValidationOptions { IsEnabled = enabled, Secret = "legacy-global" }),
                cache ?? new MemoryCacheService(), new SignatureKeyResolver(db), NullLogger<SignatureValidationMiddleware>.Instance);
        }
    }

    private static string ReadResponse(HttpContext context) => Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
    private sealed class Mode : IGameAppRiskEnforcementModeResolver
    {
        private readonly RiskEnforcementModeEnum mode;
        public Mode(RiskEnforcementModeEnum mode) => this.mode = mode;
        public RiskEnforcementModeEnum Resolve() => mode;
    }
    private static AppSignatureKeyEntity Key(long id, long app, string kid, string secret) => new() { Id = id, ApplicationId = app, Kid = kid, Secret = secret };
    private static void Seed<T>(ISqlSugarClient db, params T[] rows) where T : EntityBase, new()
    {
        foreach (var row in rows)
        {
            foreach (var property in typeof(T).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(string)))
                { if (property.GetValue(row) == null) { property.SetValue(row, ""); } }
            typeof(T).GetProperty(nameof(GameFrameX.Entity.Base.EntityBasic.IsEnabled))?.SetValue(row, true);
            typeof(T).GetProperty(nameof(GameFrameX.Entity.Base.EntityBasic.IsDeleted))?.SetValue(row, false);
        }
        db.Insertable(rows).ExecuteCommand();
    }

    private sealed class Database : IDisposable
    {
        private readonly PostgresTestDatabase? postgres;
        private readonly ClientApiTestDb? sqlite;
        public ISqlSugarClient Db { get; }
        public ICache Cache { get; } = new MemoryCacheService();
        public Database(bool usePostgres)
        {
            if (usePostgres)
            {
                Skip.IfNot(PostgresTestDatabase.TryCreate(out postgres, out var reason), reason);
                var config = postgres!.BuildDbConfig("main", false);
                Db = new SqlSugarScope(new List<ConnectionConfig> { config });
                SqlSugarSetup.InitDatabase((SqlSugarScope)Db, config, new[] { typeof(ApplicationEntity), typeof(AppSignatureKeyEntity), typeof(GameAppPackageEntity), typeof(GameAreaEntity) });
            }
            else
            {
                sqlite = new ClientApiTestDb();
                sqlite.InitBusinessTables(typeof(ApplicationEntity), typeof(AppSignatureKeyEntity), typeof(GameAppPackageEntity), typeof(GameAreaEntity));
                Db = sqlite.MainDb;
            }
        }
        public void Dispose()
        {
            if (sqlite != null) { sqlite.Dispose(); }
            else { Db.Dispose(); postgres?.Dispose(); }
        }
    }
}
