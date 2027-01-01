using GameFrameX.Core.Bootstrap;
using System.Net;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GameUserArchive;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameFrameX.Core.Tests.GameApi;

/// <summary>经真实 MVC、HMAC、JWT 和临时 PostgreSQL 验证存档 HTTP 归属，不依赖已运行宿主。</summary>
public sealed class PlayerApplicationHttpTests
{
    private static long _nonce;

    [Fact]
    public async Task SignedHttpArchiveRoundtrip_IsolatesApplications_AndRejectsForgeryAndDisabledProfile()
    {
        using (var db = new ClientApiTestDb())
        {
            db.SeedApplication(99002, "http-player-b");
            db.InitBusinessTables(typeof(GameUserArchiveEntity));
            var controller = new GameUserArchiveController(db.Repository<GameUserArchiveEntity>());
            PlayerBusinessTestContext.Attach(controller, db, 99001);
            var bearerA = controller.HttpContext.Request.Headers.Authorization.ToString();
            PlayerBusinessTestContext.Attach(controller, db, 99001, 99002);
            var bearerB = controller.HttpContext.Request.Headers.Authorization.ToString();
            var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unit-test-signing-key", 60));
            var cache = new MemoryCacheService();
            using (var server = new TestServer(new WebHostBuilder().ConfigureServices(services =>
                   {
                       services.AddRouting();
                       services.AddHostControllers()
                           .AddApplicationPart(typeof(GameUserArchiveController).Assembly);
                       services.AddSingleton(db.Repository<GameUserArchiveEntity>());
                       services.AddSingleton(issuer);
                       services.AddSingleton(new ApplicationRuntimeResolver(db.MainDb));
                       services.AddSingleton(new ApplicationPlayerProfileService(db.MainDb));
                   }).Configure(app =>
                   {
                       app.UseRouting();
                       app.Use(next => context => new SignatureValidationMiddleware(next).InvokeAsync(context,
                           Options.Create(new SignatureValidationOptions { IsEnabled = true, TimestampToleranceSeconds = 300 }),
                           cache, new SignatureKeyResolver(db.MainDb), NullLogger<SignatureValidationMiddleware>.Instance));
                       app.UseEndpoints(endpoints => endpoints.MapControllers());
                   })))
            {
                using (var client = server.CreateClient())
                {
                    var applicationA = db.TestApplication.Id;
                    await Upload(client, applicationA, bearerA, "甲原字节");
                    await Upload(client, 99002, bearerB, "乙原字节");
                    Assert.Equal("甲原字节", await Download(client, applicationA, bearerA));
                    Assert.Equal("乙原字节", await Download(client, 99002, bearerB));
                    using (var mismatch = await Send(client, 99002, bearerA, "Download", "{\"userId\":99001}"))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, mismatch.StatusCode);
                        using (var error = JsonDocument.Parse(await mismatch.Content.ReadAsStringAsync()))
                        {
                            Assert.Equal(20100004, error.RootElement.GetProperty("code").GetInt32());
                        }
                    }

                    using (var missingIdentity = await Send(client, applicationA, "", "Download", "{\"userId\":99001}"))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, missingIdentity.StatusCode);
                    }

                    var profile = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().SingleAsync(x => x.ApplicationId == applicationA);
                    profile.IsDeleted = true;
                    profile.Status = 1;
                    profile.DeleteTime = 123;
                    await db.MainDb.Updateable(profile).ExecuteCommandAsync();
                    using (var blocked = await Send(client, applicationA, bearerA, "Download", "{\"userId\":99001}"))
                    {
                        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
                    }

                    Assert.Equal("乙原字节", await Download(client, 99002, bearerB));
                    var saved = await db.MainDb.Queryable<GameAppPlayerProfileEntity>().ClearFilter().SingleAsync(x => x.ApplicationId == applicationA);
                    Assert.Equal(profile.Id, saved.Id);
                    Assert.True(saved.IsDeleted);
                    Assert.Equal(1, saved.Status);
                    Assert.Equal(123, saved.DeleteTime);
                    Assert.Equal(2, await db.MainDb.Queryable<GameUserArchiveEntity>().CountAsync());
                }
            }
        }
    }

    private static async Task Upload(HttpClient client, long applicationId, string bearer, string content)
    {
        var body = JsonSerializer.Serialize(new { userId = 99001, syncList = new[] { "item" }, item = new[] { content } });
        using (var response = await Send(client, applicationId, bearer, "Upload", body))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using (var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            {
                Assert.Equal(0, result.RootElement.GetProperty("code").GetInt32());
                Assert.Equal(0, result.RootElement.GetProperty("data").GetProperty("Rcode").GetInt32());
            }
        }
    }

    private static async Task<string?> Download(HttpClient client, long applicationId, string bearer)
    {
        using (var response = await Send(client, applicationId, bearer, "Download", "{\"userId\":99001}"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using (var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            {
                return result.RootElement.GetProperty("data").GetProperty("Item")[0].GetString();
            }
        }
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, long applicationId, string bearer, string action, string body)
    {
        var path = "/api/GameUserArchive/" + action;
        var kid = "player-test-" + applicationId;
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nonce = Interlocked.Increment(ref _nonce).ToString(global::System.Globalization.CultureInfo.InvariantCulture);
        var bytes = Encoding.UTF8.GetBytes(body);
        var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", kid, timestamp, nonce, bytes);
        var signature = CanonicalRequestBuilder.HmacSha256Base64(Encoding.UTF8.GetBytes("player-business-test"), message);
        using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") })
        {
            request.Headers.TryAddWithoutValidation("Signature", $"v2;{kid};{timestamp};{nonce};{signature}");
            if (bearer.Length > 0)
            {
                request.Headers.TryAddWithoutValidation("Authorization", bearer);
            }

            return await client.SendAsync(request);
        }
    }
}