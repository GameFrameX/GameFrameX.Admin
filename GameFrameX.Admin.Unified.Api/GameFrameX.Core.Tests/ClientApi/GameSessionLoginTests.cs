using System.Net;
using System.Net.Http.Headers;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class GameSessionLoginTests
{
    private sealed class Provider : IWeChatMiniGameIdentityClient
    {
        private readonly HashSet<string> consumed = new();

        public Task<WeChatMiniGameIdentityResult> CodeToSessionAsync(WeChatMiniGameOptions options, string code, CancellationToken cancellationToken)
        {
            return Task.FromResult(new WeChatMiniGameIdentityResult
            {
                Success = code != "invalid" && consumed.Add(code),
                OpenId = code == "new" ? "new-player" : "existing-player", SessionKey = "private-session"
            });
        }
    }

    private sealed class Keys : IGameLoginTicketKeyResolver
    {
        public GameLoginTicketSigningKey SigningKey { get; }
        public Keys(RSA rsa)
        {
            SigningKey = GameLoginTicketSigningKey.CreateRsa("fixture", rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
        }
        public Task<GameLoginTicketSigningKey> ResolveSigningKeyAsync() => Task.FromResult(SigningKey);
        public Task<IReadOnlyCollection<GameLoginTicketPublicKey>> GetPublicKeysAsync() => throw new NotSupportedException();
    }

    // 联调模式转发到本地游戏服。第一次返回后模拟超时，确保 Admin 没有收到 PlayerId 也能安全重试。
    private sealed class RegistrationTransport : HttpMessageHandler
    {
        public readonly ConcurrentBag<string> Observed = new();
        private int loseResponse = 1;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var ticket = (await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("Ticket").GetString();
            var token = new JsonWebToken(ticket);
            var account = token.GetClaim("userId").Value;
            Assert.Equal("game_player_register", token.GetClaim("tokenUse").Value);
            Assert.DoesNotContain(token.Claims, claim => claim.Type == "playerId");
            HttpResponseMessage result;
            if (request.RequestUri!.IsLoopback)
            {
                using (var client = new HttpClient())
                {
                    result = await client.PostAsJsonAsync(request.RequestUri, new Dictionary<string, string> { ["Ticket"] = ticket! }, cancellationToken);
                }
            }
            else
            {
                result = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { AccountId = account, AreaId = "901",
                        PlayerId = account == "891" ? "501" : token.GetClaim("loginScope").Value.Contains("device") ? "502" : "503",
                        RequestId = token.Id }))
                };
            }
            var response = JsonSerializer.Deserialize<JsonElement>(await result.Content.ReadAsStringAsync(cancellationToken));
            Observed.Add(response.GetProperty("PlayerId").GetString()!);
            if (Interlocked.Exchange(ref loseResponse, 0) == 1)
            {
                result.Dispose();
                throw new TaskCanceledException();
            }
            return result;
        }
    }

    [Fact]
    public async Task VerifiedLoginAndResume()
    {
        using (var database = new ClientApiTestDb())
        using (var signing = RSA.Create(2048))
        {
            database.InitBusinessTables(typeof(GameUserEntity), typeof(GameLoginIdentityEntity), typeof(GameAppPlayerProfileEntity),
                typeof(GamePenaltyEntity), typeof(GamePurchaseWeChatBindingEntity), typeof(GameRoleEntity));
            var fixture = Environment.GetEnvironmentVariable("GAME_SESSION_TEST_OUTPUT");
            var application = database.SeedApplication(12001, "game").Id;
            database.SeedAreaClassify(801, application);
            database.SeedArea(901, 801);
            if (!string.IsNullOrEmpty(fixture))
            {
                var address = File.ReadAllText(fixture + ".ready");
                Assert.True(new Uri(address).IsLoopback);
                await database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == address)
                    .Where(row => row.Id == 901).ExecuteCommandAsync();
                File.WriteAllText(fixture + ".public", signing.ExportSubjectPublicKeyInfoPem());
            }
            database.SeedPackage(701, "game-session", application);
            database.SeedPackage(702, "other-session", database.SeedApplication(12002, "other").Id);

            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Configuration["GameSessionLogin:701:wechatminigame"] = application.ToString();
            builder.Configuration["GameSessionLogin:701:device"] = application.ToString();
            builder.Configuration["GameSessionLogin:702:device"] = "12002";
            builder.Services.AddSingleton<GameFrameX.Core.SqlSugar.SqlSugarRepository<GameUserEntity>>(database.Repository<GameUserEntity>());
            builder.Services.AddSingleton(new ApplicationPlayerProfileService(database.MainDb));
            builder.Services.AddSingleton(new GameUserPasswordService());
            builder.Services.AddSingleton<IGameLoginTicketKeyResolver>(new Keys(signing));
            builder.Services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy(Guid.NewGuid().ToString("N"), 60)));
            builder.Services.AddSingleton<IWeChatMiniGameIdentityClient>(new Provider());
            builder.Services.AddSingleton<IWeChatMiniGameOptionsProvider>(new WeChatMiniGameDeliveryTests.StubOptionsProvider(
                new WeChatMiniGameOptions { ApplicationId = application, PackageId = 701, AppId = "fixture-app", AppSecret = "fixture-only" }));
            builder.Configuration["GameSessionLogin:701:AreaId"] = "901";
            var transport = new RegistrationTransport();
            builder.Services.AddHttpClient(nameof(GamePlayerService)).ConfigurePrimaryHttpMessageHandler(() => transport);
            builder.Services.AddSingleton<global::SqlSugar.ISqlSugarClient>(database.MainDb);
            builder.Services.AddScoped<GamePlayerService>();
            builder.Services.AddScoped<GameSessionLogin>();
            await using (var host = builder.Build())
            {
                GameSessionLogin.Map(host);
                await host.StartAsync();
                using (var client = host.GetTestClient())
                {
                    async Task<GameSessionLogin.LoginResponse?> Login(string? code = null, string? access = null,
                        string channel = "wechatminigame", string? device = null, long package = 701, bool rejected = false)
                    {
                        using (var response = await client.PostAsJsonAsync("/api/GameAccount/Login", new
                        {
                            PackageId = package.ToString(), Channel = channel, Code = code, AccessToken = access, DeviceSecret = device
                        }))
                        {
                            Assert.Equal(rejected ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, response.StatusCode);
                            if (rejected) { return null; }
                            var body = await response.Content.ReadAsStringAsync();
                            Assert.DoesNotContain("private-session", body);
                            Assert.DoesNotContain("existing-player", body);
                            return JsonSerializer.Deserialize<GameSessionLogin.LoginResponse>(body);
                        }
                    }
                    await Login("invalid", rejected: true);
                    Assert.Equal(0, database.MainDb.Queryable<GameUserEntity>().Count());
                    var existing = database.SeedUser(891, "verified");
                    var payer = WeChatMiniGameSignature.PayerDigest("fixture-app", "existing-player");
                    await database.MainDb.Insertable(new GamePurchaseWeChatBindingEntity
                    {
                        UserId = existing.Id, ApplicationId = application, PayerDigest = payer,
                        WeChatApplicationId = "fixture-app", VerificationSource = "fixture", IsEnabled = true, IsDeleted = false
                    }).ExecuteCommandAsync();
                    var old = (await Login("first"))!;
                    Assert.Equal(existing.Id.ToString(), old.AccountId);
                    await Login("first", rejected: true);
                    var repeat = (await Login("second"))!;
                    var resume = (await Login(access: old.AccessToken))!;
                    var fresh = (await Login("new"))!;
                    Assert.Equal(old.AccountId, repeat.AccountId);
                    Assert.Equal(old.AccountId, resume.AccountId);
                    Assert.NotEqual(old.AccessToken, resume.AccessToken);
                    Assert.NotEqual(old.AccountId, fresh.AccountId);
                    await Login(access: "invalid", rejected: true);
                    await Login(access: old.AccessToken, channel: "device", rejected: true);
                    await Login(access: old.AccessToken, channel: "device", package: 702, rejected: true);
                    var device = (await Login(channel: "device", device: new string('a', 48)))!;
                    Assert.Equal(device.AccountId, (await Login(channel: "device", access: device.AccessToken))!.AccountId);
                    Assert.Equal(3, database.MainDb.Queryable<GameUserEntity>().Count());
                    async Task<JsonElement> Player(GameSessionLogin.LoginResponse identity, string operation, string? player = null,
                        HttpStatusCode expected = HttpStatusCode.OK)
                    {
                        using (var message = new HttpRequestMessage(HttpMethod.Post, "/api/GamePlayer/" + operation))
                        {
                            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", identity.AccessToken);
                            message.Content = JsonContent.Create(new { PackageId = "701", Channel = identity == device ? "device" : "wechatminigame", PlayerId = player });
                            using (var response = await client.SendAsync(message))
                            {
                                Assert.Equal(expected, response.StatusCode);
                                if (!response.IsSuccessStatusCode) { return default; }
                                var body = await response.Content.ReadFromJsonAsync<JsonElement>();
                                Assert.Equal(identity.AccountId, body.GetProperty("AccountId").GetString());
                                return body;
                            }
                        }
                    }
                    Assert.Equal(0, database.MainDb.Queryable<GameRoleEntity>().Count());
                    Assert.Empty((await Player(fresh, "List")).GetProperty("PlayerIds").EnumerateArray());
                    await Player(fresh, "Register", expected: HttpStatusCode.ServiceUnavailable);
                    Assert.Single(transport.Observed);
                    Assert.Equal(0, database.MainDb.Queryable<GameRoleEntity>().Count());
                    // 游戏服已完成，模拟主库登记时约束失败。重试仍须复用第一个 PlayerId。
                    var table = database.MainDb.EntityMaintenance.GetTableName<GameRoleEntity>();
                    database.MainDb.Ado.ExecuteCommand($"CREATE TRIGGER reject_role BEFORE INSERT ON {table} BEGIN SELECT RAISE(ABORT, 'fixture'); END");
                    try
                    {
                        await Player(fresh, "Register", expected: HttpStatusCode.Conflict);
                        Assert.Equal(0, database.MainDb.Queryable<GameRoleEntity>().Count());
                    }
                    finally { database.MainDb.Ado.ExecuteCommand("DROP TRIGGER reject_role"); }
                    var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Player(fresh, "Register")));
                    var playerId = results[0].GetProperty("PlayerId").GetString()!;
                    Assert.NotEqual(fresh.AccountId, playerId);
                    Assert.All(results, result => Assert.Equal(playerId, result.GetProperty("PlayerId").GetString()));
                    Assert.All(transport.Observed, value => Assert.Equal(playerId, value));
                    Assert.Equal(1, database.MainDb.Queryable<GameRoleEntity>().Count());
                    var calls = transport.Observed.Count;
                    await Player(fresh, "Register");
                    Assert.Equal(calls, transport.Observed.Count);
                    await Player(old, "Login", playerId, HttpStatusCode.Forbidden);
                    var freshTicket = (await Player(fresh, "Login", playerId)).GetProperty("Token").GetString();
                    var original = (await Player(old, "Register")).GetProperty("PlayerId").GetString();
                    Assert.Equal("501", original);
                    Assert.Equal("502", (await Player(device, "Register")).GetProperty("PlayerId").GetString());
                    var deviceTicket = (await Player(device, "Login", "502")).GetProperty("Token").GetString();
                    var oldTicket = (await Player(old, "Login", original)).GetProperty("Token").GetString();
                    var repeatTicket = (await Player(repeat, "Login", original)).GetProperty("Token").GetString();
                    var resumeTicket = (await Player(resume, "Login", original)).GetProperty("Token").GetString();
                    database.SeedRole(750, existing.Id, 901);
                    calls = transport.Observed.Count;
                    Assert.Equal(new[] { "501", "750" }, (await Player(old, "List")).GetProperty("PlayerIds").Deserialize<string[]>());
                    Assert.Equal("501", (await Player(old, "Register")).GetProperty("PlayerId").GetString());
                    Assert.Equal(calls, transport.Observed.Count);
                    await database.MainDb.Updateable<GameRoleEntity>().SetColumns(row => row.IsEnabled == false)
                        .Where(row => row.UserId == existing.Id).ExecuteCommandAsync();
                    await Player(old, "List", expected: HttpStatusCode.Conflict);
                    await Player(old, "Register", expected: HttpStatusCode.Conflict);
                    Assert.Equal(calls, transport.Observed.Count);
                    var owner = long.Parse(fresh.AccountId);
                    await database.MainDb.Updateable<GamePurchaseWeChatBindingEntity>()
                        .SetColumns(row => row.UserId == owner).Where(row => row.PayerDigest == payer).ExecuteCommandAsync();
                    await Login(access: old.AccessToken, rejected: true);
                    await Login("conflict", rejected: true);
                    if (!string.IsNullOrEmpty(fixture))
                    {
                        using (var output = File.Open(fixture, FileMode.CreateNew))
                        {
                            JsonSerializer.Serialize(output, new { ApplicationId = application, PublicKey = signing.ExportSubjectPublicKeyInfoPem(),
                                Old = oldTicket, Repeat = repeatTicket, Resume = resumeTicket, Fresh = freshTicket, Device = deviceTicket });
                        }
                    }
                }
            }
        }
    }
}
