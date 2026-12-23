using GameFrameX.Core.Bootstrap;
using System.Net;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GameUser;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Filter;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.Tests.GameApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>通过真实 HMAC、MVC 过滤器及 SQLite 验证公开标识不能替代本人会话。</summary>
public sealed class DeviceLoginHttpTests
{
    private static long _nonce;

    public static IEnumerable<object[]> RejectedLogins()
    {
        foreach (var endpoint in new[] { new[] { "DeviceLogin", "deviceId" }, new[] { "WeChatLogin", "weChatId" },
                     new[] { "QQLogin", "qqId" }, new[] { "FacebookLogin", "facebookId" }, new[] { "GoogleLogin", "googleId" }, new[] { "AppleLogin", "appleId" } })
        {
            foreach (var value in new[] { "known", "unknown", "", " " })
                { foreach (var session in new[] { false, true })
                    { if (value != "known" || !session) { yield return new object[] { endpoint[0], endpoint[1], value, session }; } } }
        }
    }

    [Theory]
    [MemberData(nameof(RejectedLogins))]
    public async Task PublicIdentifier_RejectsWithoutWrites(string action, string field, string value, bool session)
    {
        using (var db = new ClientApiTestDb())
        {
            using (var server = CreateServer(db))
            {
                using (var client = server.CreateClient())
                {
                    if (value.Length == 0)
                        { await db.MainDb.Updateable<GameUserEntity>().SetColumns(x => new GameUserEntity
                        { DeviceId = "", WeChatId = "", QqId = "", FacebookId = "", GoogleId = "", AppleId = "" })
                            .Where(x => x.Id == 3001).ExecuteCommandAsync(); }
                    var user = await db.MainDb.Queryable<GameUserEntity>().InSingleAsync(3001);
                    var bearer = session ? "Bearer " + (await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, user)).Token : "";
                    var before = await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db);
                    using (var response = await Send(client, db.TestApplication.Id, action, field, value, bearer))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                        Assert.Equal(before, await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db));
                    }
                }
            }
        }
    }

    [Fact]
    public async Task DeviceBinding_ValidSelfSessionRelogs_AndForeignOrInvalidSessionCannot()
    {
        using (var db = new ClientApiTestDb())
        {
            using (var server = CreateServer(db))
            {
                using (var client = server.CreateClient())
                {
                    var foreign = db.SeedUser(3002, "foreign");
                    var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
                    var owner = await db.MainDb.Queryable<GameUserEntity>().InSingleAsync(3001);
                    var bearer = "Bearer " + (await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, owner)).Token;
                    var foreignToken = await ClientApiGameUserDeviceLoginEndpointTests.IssueActiveSourceAsync(db, foreign);
                    Assert.Equal(2, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
                    var before = await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db);
                    foreach (var rejected in new[] { "Bearer " + foreignToken.Token, "Bearer invalid" })
                    {
                        using (var response = await Send(client, db.TestApplication.Id, "DeviceLogin", "deviceId", "known", rejected))
                        {
                            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                            Assert.Equal(before, await ClientApiGameUserDeviceLoginEndpointTests.Snapshot(db));
                        }
                    }
                    using (var success = await Send(client, db.TestApplication.Id, "DeviceLogin", "deviceId", "known", bearer))
                    {
                        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
                        using (var document = JsonDocument.Parse(await success.Content.ReadAsStringAsync()))
                        {
                            Assert.Equal(0, document.RootElement.GetProperty("code").GetInt32());
                            var data = document.RootElement.GetProperty("data");
                            Assert.Equal("3001", data.GetProperty("Id").GetString());
                            Assert.Equal("Device", data.GetProperty("Provider").GetString());
                            Assert.False(data.GetProperty("IsNewRegister").GetBoolean());
                            Assert.True((await issuer.ValidateAsync(data.GetProperty("AccessToken").GetString()!)).IsValid);
                            Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("SessionKeyId").GetString()));
                            Assert.Matches("^[0-9a-f]{64}$", data.GetProperty("SessionKeySecret").GetString());
                            Assert.Equal(2, await db.MainDb.Queryable<GameUserEntity>().CountAsync());
                            Assert.Equal(1, await db.MainDb.Queryable<GameAppPlayerProfileEntity>().CountAsync());
                            Assert.Equal(3, await db.MainDb.Queryable<SessionKeyEntity>().CountAsync());
                        }
                    }
                }
            }
        }
    }

    private static TestServer CreateServer(ClientApiTestDb db)
    {
        db.InitBusinessTables(typeof(GameUserEmailEntity), typeof(SessionKeyEntity));
        db.InitBusinessTables(typeof(GameAppPackageEntity));
        if (!db.MainDb.Queryable<GameAppPackageEntity>().Any(x => x.Id == CommerceTestContext.PackageId))
            { db.SeedPackage(CommerceTestContext.PackageId, "identity.fixture"); }
        db.SeedUser(3001, "existing", deviceId: "known");
        var controller = new GameUserController(db.Repository<GameUserEntity>(),
            new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)),
            new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()), db.Repository<GameUserEmailEntity>(), new GameUserPasswordService());
        PlayerBusinessTestContext.Attach(controller, db, 3001);
        db.MainDb.Updateable<GameUserEntity>().SetColumns(x => new GameUserEntity
        { WeChatId = "known", QqId = "known", FacebookId = "known", GoogleId = "known", AppleId = "known" })
            .Where(x => x.Id == 3001).ExecuteCommand();
        var cache = new MemoryCacheService();
        var server = new TestServer(new WebHostBuilder().ConfigureServices(services =>
        {
            services.AddLogging();
            services.AddHostControllers(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                options.Filters.Add<ApplicationRuntimeRejectionFilter>();
            }).AddApplicationPart(typeof(GameUserController).Assembly);
            services.AddSingleton<GameFrameX.Core.SqlSugar.SqlSugarRepository<GameUserEntity>>(db.Repository<GameUserEntity>());
            services.AddSingleton(db.Repository<GameUserEmailEntity>());
            services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60)));
            services.AddSingleton(new ClientApiSessionKeyIssuer(db.Repository<SessionKeyEntity>()));
            services.AddSingleton(new GameUserPasswordService());
        }).Configure(app =>
        {
            app.UseRouting();
            app.Use(next => context => new SignatureValidationMiddleware(next).InvokeAsync(context,
                Options.Create(new SignatureValidationOptions { IsEnabled = true, TimestampToleranceSeconds = 300 }),
                cache, new SignatureKeyResolver(db.MainDb), NullLogger<SignatureValidationMiddleware>.Instance));
            app.UseEndpoints(endpoints => endpoints.MapControllers());
        }));
        return server;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, long applicationId, string action, string field, string value, string bearer)
    {
        var path = "/api/GameUser/" + action;
        var body = JsonSerializer.Serialize(new Dictionary<string, object> { [field] = value, ["PackageId"] = CommerceTestContext.PackageId });
        var kid = "player-test-" + applicationId;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = Interlocked.Increment(ref _nonce).ToString(global::System.Globalization.CultureInfo.InvariantCulture);
        var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", kid, timestamp, nonce, Encoding.UTF8.GetBytes(body));
        var signature = CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes("player-business-test"), message);
        using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
        {
            request.Headers.TryAddWithoutValidation("Signature", $"v2;{kid};{timestamp};{nonce};{signature}");
            if (bearer.Length > 0) { request.Headers.TryAddWithoutValidation("Authorization", bearer); }
            return await client.SendAsync(request);
        }
    }
}
