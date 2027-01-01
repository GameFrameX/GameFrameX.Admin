using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Client.Api.GamePlayer.Services;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Client.Api.GameLoginTicketKey;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Enum.Errors;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service.Business;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// GamePlayer 会话体系的角色详情（Get）与改名（ChangeName）端点，以及旧 `/api/GameRole/*` 八条路由的移除钉测试。
/// 游戏服是模拟对端（测试 HttpMessageHandler），只证明 Admin 侧行为；激战罗马真实对端没有 req_player_change_name 命令。
/// 改名回执判据、同角色串行化与行版本前置条件的回归见各 <c>ChangeName_*</c> 用例注释（独验 independent-http.log / independent-probe.log 复现）。
/// </summary>
[Collection("MenuSeedCatalog")]
public sealed class GamePlayerSessionEndpointTests : IDisposable
{
    private readonly string? originalSecretKey = Environment.GetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable);

    public GamePlayerSessionEndpointTests()
    {
        // 主库公钥验签用例走真实 GameLoginTicketKeyResolver，私钥落库经 SecretCrypto 加密，需要进程级密钥环境变量。
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, "game-player-player-test-secret");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(SecretCrypto.KeyEnvironmentVariable, originalSecretKey);
    }

    private const long Application = 13001;
    private const long Package = 801;
    private const long Area = 903;
    private const long OtherArea = 904;
    private const string SigningKey = "game-player-player-test-signing-key";
    private const string DeviceSecret = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string OtherDeviceSecret = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string ChangeNamePath = "/game/api/req_player_change_name";

    private static readonly string[] RetiredActions =
    {
        "ChangePlayerName", "Add", "Delete", "Update", "GetList", "Login", "Get", "GetById"
    };

    /// <summary>模拟游戏服：记录全部请求，改名命令按设定回执，其余路径一律 404。</summary>
    public sealed class GameServer : HttpMessageHandler
    {
        public enum Reply
        {
            Accepted,
            AcceptedObjectData,
            RejectedCode,
            NotFound,
            Timeout,
            ConnectionFailure,
            EmptyBody,
            NullData,

            /// <summary>HTTP 200 零字节正文。</summary>
            ZeroBytes,

            /// <summary>HTTP 200，正文取 <see cref="GameServer.RawChangeNameReply"/>，逐种回执形态使用。</summary>
            Raw
        }

        public Reply ChangeNameReply { get; set; } = Reply.Accepted;

        /// <summary>改名回执的原始正文，仅 <see cref="Reply.Raw"/> 使用。</summary>
        public string? RawChangeNameReply { get; set; }

        /// <summary>收到改名请求后、回执前执行的钩子（参数为请求正文），用来模拟远端处理顺序与本地并发写入。</summary>
        public Func<string, Task>? BeforeReply { get; set; }

        /// <summary>全部请求（方法、路径、正文）；同角色并发用例下多条请求同时在途，写入加锁。</summary>
        public List<string> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var path = request.RequestUri!.AbsolutePath;
            lock (Requests)
            {
                Requests.Add(request.Method + " " + path + " " + body);
            }

            if (!string.Equals(path, ChangeNamePath, StringComparison.OrdinalIgnoreCase))
            {
                return Json(HttpStatusCode.NotFound, "{}");
            }

            if (BeforeReply != null)
            {
                await BeforeReply(body);
            }

            switch (ChangeNameReply)
            {
                case Reply.Timeout:
                {
                    throw new TaskCanceledException("模拟游戏服超时");
                }

                case Reply.ConnectionFailure:
                {
                    throw new HttpRequestException("模拟连接失败");
                }

                case Reply.NotFound:
                {
                    return Json(HttpStatusCode.NotFound, "{}");
                }

                case Reply.RejectedCode:
                {
                    return Json(HttpStatusCode.OK, HttpJsonResultData<string>.Error(GamePlayerErrorCode.PlayerNotFound, "角色不存在").ToString());
                }

                case Reply.EmptyBody:
                {
                    return Json(HttpStatusCode.OK, "{}");
                }

                case Reply.NullData:
                {
                    return Json(HttpStatusCode.OK, HttpJsonResultData<string>.Success().ToString());
                }

                case Reply.ZeroBytes:
                {
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty, Encoding.UTF8, "application/json") };
                }

                case Reply.Raw:
                {
                    return Json(HttpStatusCode.OK, RawChangeNameReply ?? string.Empty);
                }

                case Reply.AcceptedObjectData:
                {
                    // 对象形态：回执 Name 回显请求名（判据要求与请求名相符）。
                    return Json(HttpStatusCode.OK, HttpJsonResultData<JsonElement>.Success(
                        JsonSerializer.Deserialize<JsonElement>(JsonHelper.Serialize(new { Name = RequestName(body), CurrentTimes = 1 }))).ToString());
                }

                default:
                {
                    // 旧版 2.8.x 信封：data 是回执 JSON 字符串，回执 Name 回显请求名。
                    return Json(HttpStatusCode.OK, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new { Name = RequestName(body), CurrentTimes = 1 })).ToString());
                }
            }
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string payload)
        {
            return new HttpResponseMessage(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        }

        /// <summary>从改名请求正文（PascalCase <c>{PlayerId, Name}</c>）取请求名，供回执回显与钩子分流。</summary>
        public static string RequestName(string body)
        {
            using (var document = JsonDocument.Parse(body))
            {
                return document.RootElement.GetProperty("Name").GetString()!;
            }
        }
    }

    private sealed class SigningKeys : IGameLoginTicketKeyResolver
    {
        public GameLoginTicketSigningKey SigningKey { get; }

        public SigningKeys(RSA rsa)
        {
            SigningKey = GameLoginTicketSigningKey.CreateRsa("game-player-player-test", rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
        }

        public Task<GameLoginTicketSigningKey> ResolveSigningKeyAsync()
        {
            return Task.FromResult(SigningKey);
        }

        public Task<IReadOnlyCollection<GameLoginTicketPublicKey>> GetPublicKeysAsync()
        {
            throw new NotSupportedException();
        }
    }

    private sealed record Reply(HttpStatusCode Status, JsonElement Root)
    {
        public int Code => Root.ValueKind == JsonValueKind.Undefined ? 0 : Root.GetProperty("code").GetInt32();

        public JsonElement Data => Root.GetProperty("data");
    }

    [Fact]
    public async Task RetiredRoutes_StayRemoved_WithOrWithoutBearer()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var endpoints = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
                var routes = endpoints.Select(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/')).ToArray();
                foreach (var action in RetiredActions)
                {
                    var legacy = "api/GameRole/" + action;
                    Assert.DoesNotContain(routes, route => string.Equals(route, legacy, StringComparison.OrdinalIgnoreCase));
                    foreach (var authorization in new string?[] { null, login.AccessToken })
                    {
                        var response = await PostAsync(client, "/" + legacy,
                            new { Id = 7001, PlayerId = "7001", UserId = 1, AreaId = Area, Name = "x", AccessToken = login.AccessToken }, authorization);
                        Assert.Equal(HttpStatusCode.NotFound, response.Status);
                    }
                }

                foreach (var operation in new[] { "List", "Register", "Login", "Get", "ChangeName" })
                {
                    Assert.Contains("api/GamePlayer/" + operation, routes);
                }

                Assert.DoesNotContain(endpoints, endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.Name == "GameRoleController");
                Assert.Contains("GameLoginTicketKey.PublicKeys", ControllerActions(endpoints));
                Assert.Empty(server.Requests);
            }
        }
    }

    [Fact]
    public async Task Get_WithoutPlayerId_ReturnsOnlyOwnAvailablePlayersInTheFixedArea()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var account = login.AccountId;
                var other = (await LoginAsync(client, OtherDeviceSecret)).AccountId;
                database.SeedPlayer(7001, account, Area, "甲角色");
                database.SeedPlayer(7002, account, Area, "停用");
                database.SeedPlayer(7003, account, Area, "已删");
                database.SeedPlayer(7004, account, OtherArea, "别的区");
                database.SeedPlayer(7101, other, Area, "他人");
                await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 7002).ExecuteCommandAsync();
                await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == 7003).ExecuteCommandAsync();
                await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => new GamePlayerEntity
                {
                    Level = 7, State = 1, Avatar = 3, AvatarFrame = 4, Gender = true, CurrentLevelConfigId = 9, CurrentExp = 1234567890123,
                    IsSandbox = true, LastLoginTime = 1700000000, OnlineTime = 42
                }).Where(row => row.Id == 7001).ExecuteCommandAsync();

                var response = await PostAsync(client, "/api/GamePlayer/Get", Session(), login.AccessToken);

                AssertOk(response);
                Assert.Equal(0, response.Code);
                Assert.Equal(account.ToString(), response.Data.GetProperty("AccountId").GetString());
                Assert.Equal(Area.ToString(), response.Data.GetProperty("AreaId").GetString());
                var players = response.Data.GetProperty("Players").EnumerateArray().ToArray();
                var player = Assert.Single(players);
                Assert.Equal("7001", player.GetProperty("PlayerId").GetString());
                Assert.Equal("甲角色", player.GetProperty("Name").GetString());
                Assert.Equal(7, player.GetProperty("Level").GetInt32());
                Assert.Equal(1, player.GetProperty("State").GetInt32());
                Assert.Equal(3u, player.GetProperty("Avatar").GetUInt32());
                Assert.Equal(4u, player.GetProperty("AvatarFrame").GetUInt32());
                Assert.True(player.GetProperty("Gender").GetBoolean());
                Assert.Equal(9, player.GetProperty("CurrentLevelConfigId").GetInt32());
                Assert.Equal("1234567890123", player.GetProperty("CurrentExp").GetString());
                Assert.True(player.GetProperty("IsSandbox").GetBoolean());
                Assert.Equal("1700000000", player.GetProperty("LastLoginTime").GetString());
                Assert.Equal("42", player.GetProperty("OnlineTime").GetString());
                Assert.Empty(server.Requests);
            }
        }
    }

    [Fact]
    public async Task Get_WithPlayerId_ReturnsOnlyThatPlayer_AndHidesEverythingOutsideTheAvailableSet()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            await using (var host = await StartHostAsync(database, new GameServer(), new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var account = login.AccountId;
                var other = (await LoginAsync(client, OtherDeviceSecret)).AccountId;
                database.SeedPlayer(7001, account, Area, "甲角色");
                database.SeedPlayer(7002, account, Area, "停用");
                database.SeedPlayer(7004, account, OtherArea, "别的区");
                database.SeedPlayer(7101, other, Area, "他人");
                await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == 7002).ExecuteCommandAsync();

                var own = await PostAsync(client, "/api/GamePlayer/Get", Session(7001), login.AccessToken);
                Assert.Equal(HttpStatusCode.OK, own.Status);
                Assert.Equal("甲角色", Assert.Single(own.Data.GetProperty("Players").EnumerateArray()).GetProperty("Name").GetString());

                foreach (var hidden in new long[] { 7002, 7004, 7101, 9999 })
                {
                    var rejected = await PostAsync(client, "/api/GamePlayer/Get", Session(hidden), login.AccessToken);
                    Assert.Equal(HttpStatusCode.Forbidden, rejected.Status);
                    Assert.Equal((int)AuthErrorCode.AuthorizeInvalid, rejected.Code);
                }

                foreach (var invalid in new long[] { 0, -1 })
                {
                    var malformed = await PostAsync(client, "/api/GamePlayer/Get", Session(invalid), login.AccessToken);
                    Assert.Equal(HttpStatusCode.BadRequest, malformed.Status);
                    Assert.Equal((int)CommonErrorCode.ParameterValidationFailed, malformed.Code);
                }
            }
        }
    }

    [Fact]
    public async Task PlayerRequestBinding_PreservesTransportErrorsBeforeAuthorization()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            await using (var host = await StartHostAsync(database, new GameServer(), new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                const string path = "/api/GamePlayer/Get";
                foreach (var body in new[] { "", "null", "{", "{\"PlayerId\":true}" })
                {
                    using (var response = await client.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json")))
                    {
                        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
                    }
                }

                foreach (var mediaType in new[] { "text/plain", "text/json" })
                {
                    using (var response = await client.PostAsync(path, new StringContent("{}", Encoding.UTF8, mediaType)))
                    {
                        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
                        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
                    }
                }

                foreach (var body in new[] { "{}", "{\"playerId\":\"7001\"}" })
                {
                    using (var response = await client.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json")))
                    {
                        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                    }
                }
            }
        }
    }

    [Fact]
    public async Task Get_RequiresLiveSession()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            await using (var host = await StartHostAsync(database, new GameServer(), new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                database.SeedPlayer(7001, 1, Area);
                var anonymous = await PostAsync(client, "/api/GamePlayer/Get", Session(7001));
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.Status);
                Assert.Equal((int)AuthErrorCode.Unauthorized, anonymous.Code);
                var forged = await PostAsync(client, "/api/GamePlayer/Get", Session(7001), "not-a-token");
                Assert.Equal(HttpStatusCode.Unauthorized, forged.Status);

                var login = await LoginAsync(client);
                var expired = await PostAsync(client, "/api/GamePlayer/Get", Session(7001), ExpiredToken(login.AccessToken));
                Assert.Equal(HttpStatusCode.Unauthorized, expired.Status);
                Assert.Equal((int)AuthErrorCode.TokenExpired, expired.Code);
            }
        }
    }

    [Theory]
    [InlineData("ftp://game.example.test")]
    [InlineData("http://user@game.example.test")]
    [InlineData("http://game.example.test?query=1")]
    [InlineData("https://game.example.test#fragment")]
    public void PlayerEndpoint_RejectsInvalidAddress(string address)
    {
        var area = new GameAreaEntity { HttpManageUrl = address };
        Assert.Throws<InvalidOperationException>(() => GamePlayerSessionService.BuildPlayerEndpoint(area, "game_player_register"));
    }

    [Theory]
    [InlineData("http://game.example.test:28080")]
    [InlineData("https://game.example.test")]
    public async Task ChangeName_UpdatesLocalNameOnlyAfterGameServerAccepts(string address)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            await database.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == address)
                .Where(row => row.Id == Area).ExecuteCommandAsync();
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var account = login.AccountId;
                database.SeedPlayer(7001, account, Area, "Old");
                var before = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "  新名字  "), login.AccessToken);

                AssertOk(response);
                Assert.Equal(0, response.Code);
                Assert.Equal(account.ToString(), response.Data.GetProperty("AccountId").GetString());
                var player = Assert.Single(response.Data.GetProperty("Players").EnumerateArray());
                Assert.Equal("7001", player.GetProperty("PlayerId").GetString());
                Assert.Equal("新名字", player.GetProperty("Name").GetString());
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                Assert.Equal("新名字", saved.Name);
                Assert.Equal((before.RowVersion ?? 0) + 1, saved.RowVersion);
                Assert.True(saved.UpdateTime > 0);
                Assert.Equal(account, saved.UserId);
                Assert.Equal(Area, saved.AreaId);

                // 线格式沿用旧版 {PlayerId, Name}（PascalCase），目标为 ClientDispatch 的 req_player_change_name。
                var recorded = Assert.Single(server.Requests);
                var parts = recorded.Split(' ', 3);
                Assert.Equal("POST", parts[0]);
                Assert.Equal(ChangeNamePath, parts[1]);
                using (var document = JsonDocument.Parse(parts[2]))
                {
                    Assert.Equal(2, document.RootElement.EnumerateObject().Count());
                    Assert.Equal(7001, document.RootElement.GetProperty("PlayerId").GetInt64());
                    Assert.Equal("新名字", document.RootElement.GetProperty("Name").GetString());
                }
            }
        }
    }

    [Fact]
    public async Task ChangeName_AcceptsObjectShapedReceipt()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer { ChangeNameReply = GameServer.Reply.AcceptedObjectData };
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);

                AssertOk(response);
                Assert.Equal(0, response.Code);
                Assert.Equal("New", (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001)).Name);
            }
        }
    }

    [Theory]
    [InlineData(GameServer.Reply.RejectedCode)]
    [InlineData(GameServer.Reply.NotFound)]
    [InlineData(GameServer.Reply.Timeout)]
    [InlineData(GameServer.Reply.ConnectionFailure)]
    [InlineData(GameServer.Reply.EmptyBody)]
    [InlineData(GameServer.Reply.NullData)]
    public async Task ChangeName_GameServerDoesNotAccept_ReturnsExplicitErrorAndKeepsLocalName(GameServer.Reply reply)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer { ChangeNameReply = reply };
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                var before = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);

                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.Status);
                Assert.Equal((int)SystemErrorCode.InnerError, response.Code);
                Assert.Equal(JsonValueKind.Null, response.Data.ValueKind);
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                Assert.Equal("Old", saved.Name);
                Assert.Equal(before.RowVersion, saved.RowVersion);
                Assert.Single(server.Requests);
            }
        }
    }

    [Fact]
    public async Task ChangeName_ValidatesNameLengthAgainstColumn()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                // 实测列长度：PG information_schema 中 game_player_entity.name 的 character_maximum_length。
                var columnLength = await database.MainDb.Ado.GetIntAsync(
                    "SELECT character_maximum_length FROM information_schema.columns WHERE table_name = 'game_player_entity' AND column_name = 'name'");
                Assert.Equal(256, columnLength);
                foreach (var invalid in new[] { "", "   ", new string('名', (int)columnLength + 1) })
                {
                    var rejected = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, invalid), login.AccessToken);
                    Assert.Equal(HttpStatusCode.BadRequest, rejected.Status);
                    Assert.Equal((int)CommonErrorCode.ParameterValidationFailed, rejected.Code);
                }

                Assert.Empty(server.Requests);
                var exact = new string('名', (int)columnLength);
                var accepted = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, exact), login.AccessToken);
                Assert.Equal(HttpStatusCode.OK, accepted.Status);
                Assert.Equal(0, accepted.Code);
                Assert.Equal(exact, (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001)).Name);
            }
        }
    }

    [Theory]
    [InlineData(PenaltyActionTypeEnum.Ban)]
    [InlineData(PenaltyActionTypeEnum.RestrictLogin)]
    public async Task ChangeName_BannedPlayer_Returns403AndNeverCallsGameServer(PenaltyActionTypeEnum action)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                var penalty = await database.MainDb.Insertable(new GamePenaltyEntity
                {
                    ApplicationId = Application, TargetType = PenaltyTargetTypeEnum.Player, TargetId = "7001", ActionType = action,
                    Status = PenaltyStatusEnum.Active, Reason = "改名阻断", RevokeReason = string.Empty, AreaId = Area
                }).ExecuteReturnEntityAsync();

                var rejected = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);
                Assert.Equal(HttpStatusCode.Forbidden, rejected.Status);
                Assert.Equal((int)GamePlayerErrorCode.PlayerBanned, rejected.Code);
                Assert.Empty(server.Requests);
                Assert.Equal("Old", (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001)).Name);

                // 已过期或限定别的区服的处罚不阻断改名。
                await database.MainDb.Updateable<GamePenaltyEntity>().SetColumns(row => row.ExpireTime == 1).Where(row => row.Id == penalty.Id).ExecuteCommandAsync();
                var expired = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);
                Assert.Equal(HttpStatusCode.OK, expired.Status);
                await database.MainDb.Updateable<GamePenaltyEntity>().SetColumns(row => row.ExpireTime == null).Where(row => row.Id == penalty.Id).ExecuteCommandAsync();
                await database.MainDb.Updateable<GamePenaltyEntity>().SetColumns(row => row.AreaId == OtherArea).Where(row => row.Id == penalty.Id).ExecuteCommandAsync();
                var otherArea = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "Again"), login.AccessToken);
                Assert.Equal(HttpStatusCode.OK, otherArea.Status);
                Assert.Equal(2, server.Requests.Count);
            }
        }
    }

    [Fact]
    public async Task ChangeName_OtherUsersPlayer_Returns403WithoutGameServerCall()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var other = (await LoginAsync(client, OtherDeviceSecret)).AccountId;
                database.SeedPlayer(7101, other, Area, "他人");

                var rejected = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7101, "New"), login.AccessToken);

                Assert.Equal(HttpStatusCode.Forbidden, rejected.Status);
                Assert.Equal((int)AuthErrorCode.AuthorizeInvalid, rejected.Code);
                Assert.Empty(server.Requests);
                Assert.Equal("他人", (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7101)).Name);
            }
        }
    }

    [Fact]
    public async Task ChangeName_RequiresLiveSessionAndPlayerId()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                var anonymous = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"));
                Assert.Equal(HttpStatusCode.Unauthorized, anonymous.Status);
                Assert.Equal((int)AuthErrorCode.Unauthorized, anonymous.Code);
                var missing = await PostAsync(client, "/api/GamePlayer/ChangeName", new { PackageId = Package.ToString(), Channel = "device", Name = "New" }, login.AccessToken);
                Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
                Assert.Equal((int)CommonErrorCode.ParameterValidationFailed, missing.Code);
                Assert.Empty(server.Requests);
            }
        }
    }

    [Fact]
    public async Task ChangeName_IgnoresBodyIdentityFields()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                var account = login.AccountId;
                var other = (await LoginAsync(client, OtherDeviceSecret)).AccountId;
                database.SeedPlayer(7001, account, Area, "Old");
                database.SeedPlayer(7101, other, Area, "他人");

                // 正文的 UserId / AccountId / AreaId 不是身份来源：仍只改本人角色，响应对应 Bearer 账号。
                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", new
                {
                    PackageId = Package.ToString(), Channel = "device", PlayerId = 7001, Name = "New",
                    UserId = other, AccountId = other.ToString(), AreaId = OtherArea
                }, login.AccessToken);

                AssertOk(response);
                Assert.Equal(account.ToString(), response.Data.GetProperty("AccountId").GetString());
                Assert.Equal("New", (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001)).Name);
                Assert.Equal("他人", (await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7101)).Name);
            }
        }
    }

    /// <summary>
    /// 独验复现（independent-http.log:102–182）：HTTP 200 但回执不满足契约成功形态时，修前被当作成功并按请求名落库
    /// （Candidate3–Candidate8）。判据：HTTP 2xx 且信封显式 <c>code</c>=0 且 <c>data</c> 为「非空字符串内含对象」或「对象」，
    /// 且对象 <c>Name</c> 非空并与请求名相符；其余一律 503 InnerError、本地 Name / RowVersion 不变。
    /// </summary>
    [Theory]
    [InlineData(GameServer.Reply.ZeroBytes, null, false)]
    [InlineData(GameServer.Reply.EmptyBody, null, false)]
    [InlineData(GameServer.Reply.Raw, "{\"data\":{\"Name\":\"x\"}}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":\"\"}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":false}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":\"bad\"}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":{}}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":{\"Name\":\"Different\"}}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":null,\"data\":{\"Name\":\"New\"}}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":\"0\",\"data\":{\"Name\":\"New\"}}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":null}", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0}", false)]
    [InlineData(GameServer.Reply.Raw, "not json", false)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":\"{\\\"Name\\\":\\\"New\\\",\\\"CurrentTimes\\\":1}\"}", true)]
    [InlineData(GameServer.Reply.Raw, "{\"code\":0,\"data\":{\"Name\":\"New\",\"CurrentTimes\":1}}", true)]
    public async Task ChangeName_OnlyExplicitContractSuccessReceipt_WritesLocalName(GameServer.Reply reply, string? raw, bool accepted)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer { ChangeNameReply = reply, RawChangeNameReply = raw };
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                var before = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);

                Assert.Single(server.Requests);
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                var evidence = $"receipt={reply} {raw} HTTP={(int)response.Status} code={response.Code} stored={saved.Name} version={saved.RowVersion}";
                if (accepted)
                {
                    Assert.True(response.Status == HttpStatusCode.OK && response.Code == 0, evidence);
                    Assert.True(saved.Name == "New" && saved.RowVersion == (before.RowVersion ?? 0) + 1, evidence);
                    return;
                }

                Assert.True(response.Status == HttpStatusCode.ServiceUnavailable && response.Code == (int)SystemErrorCode.InnerError, evidence);
                Assert.Equal(JsonValueKind.Null, response.Data.ValueKind);
                Assert.True(saved.Name == "Old" && saved.RowVersion == before.RowVersion, evidence);
            }
        }
    }

    /// <summary>
    /// 独验复现（independent-probe.log:106）：同角色两次改名，对端处理 First 后挂起其回执，Second 先返回并先落库，
    /// 再释放 First 的成功回执 → 修前两次都 200、库最终为 First（与远端最后接受的 Second 相反）。
    /// 修后同角色改名在进程内按角色串行：Second 到达对端时 First 已完成本地登记（读到 First / 版本 1），最终库为 Second / 版本 2。
    /// 进程内串行化只是缩小窗口，多实例一致性仍由行版本前置条件（下一用例）保证。
    /// </summary>
    [Fact]
    public async Task ChangeName_SamePlayerOverlappingRequests_AreSerializedSoTheLastRemoteAcceptanceWins()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var firstArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var secondArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            string? nameWhenSecondArrived = null;
            long? versionWhenSecondArrived = null;
            var server = new GameServer
            {
                BeforeReply = async body =>
                {
                    if (GameServer.RequestName(body) == "First")
                    {
                        firstArrived.TrySetResult();
                        await releaseFirst.Task;
                        return;
                    }

                    // Second 到达对端时读库：串行化生效则 First 已登记（First / 1），否则仍是 Old / 0（修前复现值）。
                    var row = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(item => item.Id == 7001);
                    nameWhenSecondArrived = row.Name;
                    versionWhenSecondArrived = row.RowVersion;
                    secondArrived.TrySetResult();
                }
            };
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                var first = PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "First"), login.AccessToken);
                await firstArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var second = PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "Second"), login.AccessToken);
                // 修前 Second 立即到达对端；修后 Second 被串行化挡在对端之前。等待上限只为固定修前复现的时序。
                await Task.WhenAny(secondArrived.Task, Task.Delay(TimeSpan.FromSeconds(1)));
                releaseFirst.TrySetResult();
                var replies = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                // 失败消息汇总全部观测值（修前复现：whenSecondArrived=Old/0 first=200 second=200 stored=First/2）。
                var evidence = $"whenSecondArrived={nameWhenSecondArrived}/{versionWhenSecondArrived} first={(int)replies[0].Status} second={(int)replies[1].Status} stored={saved.Name}/{saved.RowVersion}";
                Assert.True(nameWhenSecondArrived == "First" && versionWhenSecondArrived == 1, evidence);
                Assert.All(replies, reply => Assert.True(reply.Status == HttpStatusCode.OK && reply.Code == 0, evidence));
                Assert.True(saved.Name == "Second" && saved.RowVersion == 2, evidence);
                var order = server.Requests.Select(item => GameServer.RequestName(item.Split(' ', 3)[2])).ToArray();
                Assert.True(order.SequenceEqual(new[] { "First", "Second" }), evidence + " order=" + string.Join(",", order));
            }
        }
    }

    /// <summary>
    /// 行版本前置条件：以调用游戏服之前读到的行版本做条件更新。远端改名期间本地行被连续两次抢写
    /// （模拟另一实例先后完成 Second、Third 的登记），成功回执回来后版本已不匹配 → 影响 0 行 → 409，
    /// 不重读后盲写、不虚报成功，库保留最后一次抢写的值。修前重读版本后盲写成功（200，库为请求名）。
    /// </summary>
    [Fact]
    public async Task ChangeName_RowVersionMovedTwiceDuringRemoteRename_Returns409WithoutBlindWrite()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                server.BeforeReply = async _ =>
                {
                    await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => new GamePlayerEntity { Name = "Second", RowVersion = 1 })
                        .Where(row => row.Id == 7001).ExecuteCommandAsync();
                    await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => new GamePlayerEntity { Name = "Third", RowVersion = 2 })
                        .Where(row => row.Id == 7001).ExecuteCommandAsync();
                };

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "First"), login.AccessToken);

                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                var evidence = $"HTTP={(int)response.Status} code={response.Code} stored={saved.Name}/{saved.RowVersion}";
                Assert.True(response.Status == HttpStatusCode.Conflict && response.Code == (int)CommonErrorCode.ConcurrencyConflict, evidence);
                Assert.True(saved.Name == "Third" && saved.RowVersion == 2, evidence);
                Assert.Single(server.Requests);
            }
        }
    }

    [Fact]
    public async Task ChangeName_LocalRowRemovedAfterRemoteRename_Returns409AndKeepsOldName()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                // 远端已改名的同时本地角色被软删：条件更新含 IsDeleted=0，影响 0 行，必须回 409 而不是成功。
                server.BeforeReply = _ => database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsDeleted == true)
                    .Where(row => row.Id == 7001).ExecuteCommandAsync();

                var response = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "New"), login.AccessToken);

                Assert.Equal(HttpStatusCode.Conflict, response.Status);
                Assert.Equal((int)CommonErrorCode.ConcurrencyConflict, response.Code);
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().ClearFilter().SingleAsync(row => row.Id == 7001);
                Assert.True(saved.IsDeleted);
                Assert.Equal("Old", saved.Name);
                Assert.Single(server.Requests);
            }
        }
    }

    /// <summary>同角色串行的第二次改名被游戏服拒绝：第一次已登记的名称与版本保持不变。</summary>
    [Fact]
    public async Task ChangeName_SecondRemoteRejection_KeepsFirstRenamedState()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                var first = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "First"), login.AccessToken);
                server.ChangeNameReply = GameServer.Reply.RejectedCode;
                var second = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "Second"), login.AccessToken);

                AssertOk(first);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, second.Status);
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().SingleAsync(row => row.Id == 7001);
                Assert.True(saved.Name == "First" && saved.RowVersion == 1, $"stored={saved.Name}/{saved.RowVersion}");
                Assert.Equal(2, server.Requests.Count);
            }
        }
    }

    /// <summary>
    /// 串行化只按角色：同账号另一角色的改名在首个角色的回执仍挂起时即可完成，互不阻塞、互不覆盖
    /// （7001 / 7002 落在不同的串行槽）。
    /// </summary>
    [Fact]
    public async Task ChangeName_DifferentPlayers_DoNotBlockEachOther_AndKeepTheirOwnNames()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var server = new GameServer
            {
                BeforeReply = async body =>
                {
                    if (GameServer.RequestName(body) == "Hold")
                    {
                        arrived.TrySetResult();
                        await release.Task;
                    }
                }
            };
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");
                database.SeedPlayer(7002, login.AccountId, Area, "Old");

                var held = PostAsync(client, "/api/GamePlayer/ChangeName", Session(7001, "Hold"), login.AccessToken);
                await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
                // 7001 的回执仍挂起时，7002 必须能独立完成（10 秒内），否则串行化范围过大。
                var other = await PostAsync(client, "/api/GamePlayer/ChangeName", Session(7002, "Other"), login.AccessToken).WaitAsync(TimeSpan.FromSeconds(10));
                release.TrySetResult();
                var heldReply = await held.WaitAsync(TimeSpan.FromSeconds(10));

                AssertOk(other);
                AssertOk(heldReply);
                var rows = await database.MainDb.Queryable<GamePlayerEntity>().Where(row => row.Id == 7001 || row.Id == 7002).ToListAsync();
                var first = Assert.Single(rows, row => row.Id == 7001);
                var second = Assert.Single(rows, row => row.Id == 7002);
                Assert.True(first.Name == "Hold" && first.RowVersion == 1, $"7001={first.Name}/{first.RowVersion}");
                Assert.True(second.Name == "Other" && second.RowVersion == 1, $"7002={second.Name}/{second.RowVersion}");
                Assert.Equal(2, server.Requests.Count);
            }
        }
    }

    /// <summary>
    /// 回执判据的纯函数钉断言（不经数据库与 HTTP）：零字节及各种不满足契约的形态全部显式判为非 Accepted，
    /// 只有两种合法形态（data 为回执 JSON 字符串 / 对象）且 Name 与请求名序数相符才 Accepted。零字节不再靠 ArgumentException 冒泡。
    /// </summary>
    [Theory]
    [InlineData(null, "EmptyBody")]
    [InlineData("", "EmptyBody")]
    [InlineData("   ", "EmptyBody")]
    [InlineData("not json", "Unparsable")]
    [InlineData("{\"code\":0,\"data\":", "Unparsable")]
    [InlineData("[]", "EnvelopeInvalid")]
    [InlineData("\"ok\"", "EnvelopeInvalid")]
    [InlineData("{}", "EnvelopeInvalid")]
    [InlineData("{\"data\":{\"Name\":\"New\"}}", "EnvelopeInvalid")]
    [InlineData("{\"code\":null,\"data\":{\"Name\":\"New\"}}", "EnvelopeInvalid")]
    [InlineData("{\"code\":\"0\",\"data\":{\"Name\":\"New\"}}", "EnvelopeInvalid")]
    [InlineData("{\"code\":0.5,\"data\":{\"Name\":\"New\"}}", "EnvelopeInvalid")]
    [InlineData("{\"code\":true,\"data\":{\"Name\":\"New\"}}", "EnvelopeInvalid")]
    [InlineData("{\"code\":1,\"data\":{\"Name\":\"New\"}}", "CodeNotSuccess")]
    [InlineData("{\"code\":-1,\"data\":{\"Name\":\"New\"}}", "CodeNotSuccess")]
    [InlineData("{\"code\":0}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":null}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":false}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":true}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":0}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":[]}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":[{\"Name\":\"New\"}]}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{}}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"bad\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"{}\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"\\\"New\\\"\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"[]\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":\"\"}}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":null}}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":123}}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{\"CurrentTimes\":1}}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":\"{\\\"CurrentTimes\\\":1}\"}", "DataInvalid")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":\"Different\"}}", "NameMismatch")]
    [InlineData("{\"code\":0,\"data\":\"{\\\"Name\\\":\\\"Different\\\"}\"}", "NameMismatch")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":\"new\"}}", "NameMismatch")]
    [InlineData("{\"code\":0,\"data\":\"{\\\"Name\\\":\\\"New\\\"}\"}", "Accepted")]
    [InlineData("{\"code\":0,\"message\":\"\",\"data\":\"{\\\"Name\\\":\\\"New\\\",\\\"CurrentTimes\\\":1}\"}", "Accepted")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":\"New\"}}", "Accepted")]
    [InlineData("{\"code\":0,\"data\":{\"Name\":\"New\",\"CurrentTimes\":1}}", "Accepted")]
    [InlineData("{\"code\":0,\"data\":{\"CurrentTimes\":1,\"Name\":\"New\",\"Extra\":true}}", "Accepted")]
    public void JudgeRenameReceipt_OnlyExplicitContractSuccessIsAccepted(string? body, string expected)
    {
        // 判定枚举为 internal（经 InternalsVisibleTo 可调用），公开测试方法签名用枚举名比较。
        Assert.Equal(expected, GamePlayerSessionService.JudgeRenameReceipt(body, "New").ToString());
    }

    [Fact]
    public async Task Login_TicketCarriesSessionClaims_AndVerifiesWithPublishedMainDatabasePublicKey()
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        {
            await SeedAsync(database);
            database.InitBusinessTables(typeof(GameLoginTicketKeyEntity));
            // 与 Program.cs 同形：Scoped 的 GameLoginTicketKeyResolver 从当前请求的可信应用上下文取 key，首次签发自动建 RSA key。
            await using (var host = await StartHostAsync(database, new GameServer(), null))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "Old");

                var response = await PostAsync(client, "/api/GamePlayer/Login", Session(7001), login.AccessToken);

                AssertOk(response);
                var token = response.Data.GetProperty("Token").GetString()!;
                var jwt = new JsonWebToken(token);
                Assert.Equal(ClientApiPlatformDefaults.GameLoginTicketIssuer, jwt.Issuer);
                Assert.Equal(ClientApiPlatformDefaults.GameLoginTicketAudience, jwt.Audiences.Single());
                Assert.Equal("game_player_login", jwt.GetClaim("tokenUse").Value);
                Assert.Equal(login.AccountId.ToString(), jwt.GetClaim("userId").Value);
                Assert.Equal("7001", jwt.GetClaim("playerId").Value);
                Assert.Equal(Area.ToString(), jwt.GetClaim("areaId").Value);
                Assert.StartsWith(Application + ":" + Package + ":device:", jwt.GetClaim("loginScope").Value);
                Assert.True(Guid.TryParseExact(jwt.GetClaim(JwtRegisteredClaimNames.Jti).Value, "N", out _));
                // 票据 ≤120 秒：AdminPlayerTicket 只接受 2 分钟内的 game_player_login / game_player_register。
                var issuedAt = long.Parse(jwt.GetClaim(JwtRegisteredClaimNames.Iat).Value);
                var expires = long.Parse(jwt.GetClaim(JwtRegisteredClaimNames.Exp).Value);
                Assert.InRange(expires - issuedAt, 1, 120);
                Assert.DoesNotContain(jwt.Claims, claim => claim.Type is "tenantId" or "appId"); // c406-keep

                // 公钥发布面与签名同源：同一应用的 GetPublicKeysAsync 只给出公钥，落库私钥为密文。
                var readerContext = new DefaultHttpContext();
                ClientIdentityTestContext.ApplyCredential(database, readerContext, Application);
                var reader = new GameLoginTicketKeyResolver(database.MainDb, FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120),
                    new HttpContextAccessor { HttpContext = readerContext });
                var publishedKey = Assert.Single(await reader.GetPublicKeysAsync());
                Assert.Equal(jwt.Kid, publishedKey.Kid);
                var storedKey = await database.MainDb.Queryable<GameLoginTicketKeyEntity>().SingleAsync(row => row.ApplicationId == Application);
                Assert.DoesNotContain("PRIVATE KEY", storedKey.PrivateKeyPem);
                using (var rsa = RSA.Create())
                {
                    rsa.ImportFromPem(publishedKey.PublicKeyPem);
                    var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
                    {
                        ValidIssuer = ClientApiPlatformDefaults.GameLoginTicketIssuer,
                        ValidAudience = ClientApiPlatformDefaults.GameLoginTicketAudience,
                        IssuerSigningKey = new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = publishedKey.Kid },
                        ValidateLifetime = true
                    });
                    Assert.True(validation.IsValid, validation.Exception?.ToString());
                }
            }
        }
    }

    [Fact]
    public async Task Register_AfterLegacySoftDelete_Returns409WithoutCallingGameServer()
    {
        // Delete 阻塞项的 PG 复现：旧 Delete 只软删 Admin 副本，游戏服角色仍在；此后该账号在该区服 List 为空、Register 409，且不会外呼。
        using (var database = ClientApiTestDb.CreatePostgres())
        using (var rsa = RSA.Create(2048))
        {
            await SeedAsync(database);
            var server = new GameServer();
            await using (var host = await StartHostAsync(database, server, new SigningKeys(rsa)))
            using (var client = host.GetTestClient())
            {
                var login = await LoginAsync(client);
                database.SeedPlayer(7001, login.AccountId, Area, "被软删");
                await database.MainDb.Updateable<GamePlayerEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == 7001).ExecuteCommandAsync();

                var list = await PostAsync(client, "/api/GamePlayer/List", Session(), login.AccessToken);
                var register = await PostAsync(client, "/api/GamePlayer/Register", Session(), login.AccessToken);

                // 该账号在本应用已有（被软删的）角色记录，ExecuteAsync 把「有角色但无一可用」判为 PlayerBanned 409：既列不出也建不了，且不会外呼游戏服。
                Assert.Equal(HttpStatusCode.Conflict, list.Status);
                Assert.Equal((int)GamePlayerErrorCode.PlayerBanned, list.Code);
                Assert.Equal(HttpStatusCode.Conflict, register.Status);
                Assert.Equal((int)GamePlayerErrorCode.PlayerBanned, register.Code);
                Assert.Empty(server.Requests);
                var saved = await database.MainDb.Queryable<GamePlayerEntity>().ClearFilter().SingleAsync(row => row.Id == 7001);
                Assert.True(saved.IsDeleted);
                Assert.Equal(1, await database.MainDb.Queryable<GamePlayerEntity>().ClearFilter().CountAsync());
            }
        }
    }

    private static object Session(long? playerId = null, string? name = null)
    {
        return new { PackageId = Package.ToString(), Channel = "device", PlayerId = playerId, Name = name };
    }

    private static async Task SeedAsync(ClientApiTestDb database)
    {
        database.InitBusinessTables(typeof(GameUserEntity), typeof(GameLoginIdentityEntity), typeof(SessionKeyEntity), typeof(GameAppPlayerProfileEntity),
            typeof(GamePenaltyEntity), typeof(GameWeChatMiniGameBindingEntity), typeof(GamePlayerEntity));
        database.SeedApplication(Application, "game-player");
        database.SeedAreaClassify(803, Application);
        database.SeedArea(Area, 803);
        database.SeedArea(OtherArea, 803);
        database.SeedPackage(Package, "game-player", Application);
        await Task.CompletedTask;
    }

    /// <summary>keys 为 null 时与 Program.cs 同形：注册 Scoped 的主库 key 解析器，按当前请求的可信应用上下文取 key。</summary>
    private static async Task<WebApplication> StartHostAsync(ClientApiTestDb database, GameServer server, IGameLoginTicketKeyResolver? keys)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        LoginSettingsFixture.Configure(database.MainDb, Application, Package, "device:device,device:session", Area);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(new ApplicationPlayerProfileService(database.MainDb));
        builder.Services.AddSingleton(new GameUserPasswordService());
        if (keys != null)
        {
            builder.Services.AddSingleton(keys);
        }
        else
        {
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddSingleton<IClientApiOptionsProvider>(FakeOptionsProvider.WithTicketPolicy(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120));
            builder.Services.AddScoped<IGameLoginTicketKeyResolver, GameLoginTicketKeyResolver>();
        }

        builder.Services.AddSingleton(new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy(SigningKey, 60)));
        builder.Services.AddScoped<IGameLoginProvider, DeviceLoginProvider>();
        builder.Services.AddScoped<IGameLoginProvider, SessionLoginProvider>();
        builder.Services.AddHttpClient(nameof(GamePlayerSessionService)).ConfigurePrimaryHttpMessageHandler(() => server);
        builder.Services.AddMainDatabase(database.MainDb);
        builder.Services.AddScoped<GamePlayerSessionService>();
        builder.Services.AddScoped<GameSessionLogin>();
        builder.Services.AddHostControllers().AddApplicationPart(typeof(GameLoginTicketKeyController).Assembly);
        builder.Services.AddScoped(_ => new ClientApiSessionKeyIssuer(database.Repository<SessionKeyEntity>()));
        var host = builder.Build();
        host.MapControllers();
        await host.StartAsync();
        return host;
    }

    private sealed record Login(long AccountId, string AccessToken);

    private static async Task<Login> LoginAsync(HttpClient client, string secret = DeviceSecret)
    {
        var response = await PostAsync(client, "/api/GameAccount/Login", new
        {
            PackageId = Package.ToString(), Channel = "device", Provider = "device", Credential = new { DeviceSecret = secret }
        });
        AssertOk(response);
        return new Login(long.Parse(response.Data.GetProperty("AccountId").GetString()!), response.Data.GetProperty("AccessToken").GetString()!);
    }

    /// <summary>断言成功信封，失败时附带状态码与原始正文，便于定位会话链路拒绝原因。</summary>
    private static void AssertOk(Reply response)
    {
        Assert.True(response.Status == HttpStatusCode.OK && response.Code == 0, response.Status + " " + response.Root.GetRawText());
    }

    private static async Task<Reply> PostAsync(HttpClient client, string path, object body, string? bearer = null)
    {
        using (var request = new HttpRequestMessage(HttpMethod.Post, path))
        {
            request.Content = JsonContent.Create(body, options: new JsonSerializerOptions());
            if (bearer != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            using (var response = await client.SendAsync(request))
            {
                var text = await response.Content.ReadAsStringAsync();
                return new Reply(response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
            }
        }
    }

    private static string ExpiredToken(string token)
    {
        var original = new JsonWebToken(token);
        var claims = original.Claims.Where(claim => claim.Type is not ("exp" or "nbf" or "iat"))
            .ToDictionary(claim => claim.Type, claim => (object)claim.Value);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims, NotBefore = DateTime.UtcNow.AddMinutes(-10), IssuedAt = DateTime.UtcNow.AddMinutes(-10),
            Expires = DateTime.UtcNow.AddMinutes(-2),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(SigningKey))), SecurityAlgorithms.HmacSha256)
        });
    }

    private static string[] ControllerActions(IEnumerable<Endpoint> endpoints)
    {
        return endpoints.Select(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()).OfType<ControllerActionDescriptor>()
            .Select(action => action.ControllerName + "." + action.MethodInfo.Name).ToArray();
    }
}