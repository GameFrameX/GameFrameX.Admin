using GameFrameX.Core.Bootstrap;
using GameFrameX.Client.Api.Services.Email;
using GameFrameX.Client.Api.Services.GameLoginTicket;
using GameFrameX.Entity.Business.Game.ServerConfig;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Entity.Business.ClientApiConfig;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Application.PlayerCenter.GamePenalty;
using GameFrameX.Application.PlayerCenter.GameUser;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Client.Api.GameAccount;
using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.SignatureAuth;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Orm.Entity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

[Collection("MenuSeedCatalog")]
public sealed class ClientIdentityAttributionPostgresTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;
    private long _packageA;
    private long _packageB;

    public ClientIdentityAttributionPostgresTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
    }

    [SkippableFact]
    public async Task RegisteredIdentity_DirectorySnapshotsAndSessionAdmission()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (postgres!)
        {
            var config = postgres!.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var database = new SqlSugarScope(new List<ConnectionConfig> { config }))
            {
                SqlSugarSetup.InitDatabase(database, config, new[]
                {
                    typeof(ApplicationEntity), typeof(GameUserEntity), typeof(GameLoginIdentityEntity),
                    typeof(AppSignatureKeyEntity), typeof(SessionKeyEntity), typeof(GameUserEmailEntity),
                    typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity), typeof(GameAppPackageEntity), typeof(GameAreaEntity), typeof(ClientApiPolicyEntity),
                    typeof(GameUserArchiveEntity), typeof(GamePlayerOrderEntity), typeof(GameAppServerConfigEntity), typeof(GameLoginTicketKeyEntity)
                });
                var a = new ApplicationEntity { Name = "identity-a", Code = "identity-a", IsEnabled = true };
                var b = new ApplicationEntity { Name = "identity-b", Code = "identity-b", IsEnabled = true };
                await database.Insertable(new[] { a, b }).ExecuteCommandAsync();
                // 登录分包：每个应用一个启用分包，分包随请求体提交。
                _packageA = await SeedPackageAsync(database, a.Id, "identity-a-package");
                _packageB = await SeedPackageAsync(database, b.Id, "identity-b-package");
                await database.Insertable(new[]
                {
                    Fill(new ClientApiPolicyEntity { ApplicationId = a.Id, SigningKey = "identity-token-a", LifetimeMinutes = 60, IsEnabled = true }),
                    Fill(new ClientApiPolicyEntity { ApplicationId = b.Id, SigningKey = "identity-token-b", LifetimeMinutes = 60, IsEnabled = true })
                }).ExecuteCommandAsync();
                await database.Insertable(new[]
                {
                    Fill(new AppSignatureKeyEntity { ApplicationId = a.Id, Kid = "identity-a", Secret = "test-signature-a", IsEnabled = true }),
                    Fill(new AppSignatureKeyEntity { ApplicationId = b.Id, Kid = "identity-b", Secret = "test-signature-b", IsEnabled = true })
                }).ExecuteCommandAsync();
                // 真实内部登记步骤，尚未执行 Register 的第二步认证、建档和签发。
                var credentials = new GameFrameX.Client.Api.GameAccount.Dto.GameAccountGuestRegisterRequest { UserName = "identity-registration", Password = "local-test-password", PackageId = _packageA };
                var passwords = new GameUserPasswordService();
                var user = await GameAccountController.RegisterIdentityAsync(new SqlSugarRepository<GameUserEntity>(database), credentials, passwords);
                var emailPassword = passwords.Hash(credentials.Password);
                await database.Updateable<GameUserEntity>().SetColumns(row => new GameUserEntity
                {
                    DeviceId = "device", WeChatId = "wechat", QqId = "qq", FacebookId = "facebook", GoogleId = "google", AppleId = "apple",
                    Email = "registered@example.test", EmailPassword = emailPassword
                }).Where(row => row.Id == user.Id).ExecuteCommandAsync();
                const string route = "api/gameUser/page";
                const long operatorId = 712002;
                using (var auth = new ReadServiceTestAuthorization(database, a.Id, operatorId, route))
                {
                    ReadServiceTestAuthorization.Insert(database, new ApplicationMemberEntity
                        { Id = 712006, ApplicationId = b.Id, RoleId = 712003, UserId = operatorId });
                    using (var host = await Host(database))
                    {
                        using (var client = host.GetTestClient())
                        {
                            int expectedArchivesA = 0, expectedArchivesB = 0;

                            async Task FirstArchive(string application, string bearer)
                            {
                                using (var uploaded = await Send(client, "GameUserArchive/Upload", new
                                       {
                                           userId = user.Id, syncTime = 0,
                                           syncList = new[] { "Energy" }, energy = new[] { "archive-" + application }
                                       }, application, bearer))
                                {
                                    Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
                                    using (var body = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync()))
                                    {
                                        var response = Data(body);
                                        Assert.Equal(0, response.GetProperty("Rcode").GetInt32());
                                        Assert.True(response.GetProperty("NewSyncTime").GetInt64() > 0);
                                    }
                                }
                            }

                            async Task Snapshot(string phase, int directoryA, int directoryB, int profileCount, int sessionsA, int sessionsB)
                            {
                                async Task<int> Directory(long app)
                                {
                                    ReadServiceTestAuthorization.Enter(route, operatorId, app);
                                    var page = await new GameUserService(new SqlSugarRepository<GameUserEntity>(database)).PageAsync(new PageGameUserEntityRequest { Page = 1, PageSize = 10, Id = user.Id });
                                    return page.Items.Count(row => row.Id == user.Id);
                                }

                                var rowsA = await Directory(a.Id);
                                var rowsB = await Directory(b.Id);
                                var profiles = await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().Where(row => row.UserId == user.Id).ToListAsync();
                                var sa = await database.Queryable<SessionKeyEntity>().ClearFilter().CountAsync(row => row.ApplicationId == a.Id);
                                var sb = await database.Queryable<SessionKeyEntity>().ClearFilter().CountAsync(row => row.ApplicationId == b.Id);
                                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                                var active = database.Queryable<SessionKeyEntity>().ClearFilter().Where(row => row.IsEnabled == true && row.IsDeleted == false
                                                                                                                                     && (row.NotBeforeTime == null || row.NotBeforeTime <= now) && (row.ExpireTime == null || row.ExpireTime > now));
                                var activeA = await active.Clone().CountAsync(row => row.ApplicationId == a.Id);
                                var activeB = await active.Clone().CountAsync(row => row.ApplicationId == b.Id);
                                var archives = await database.Queryable<GameUserArchiveEntity>().Where(row => row.UserId == user.Id).ToListAsync();
                                var archivesA = archives.Count(row => row.ApplicationId == a.Id);
                                var archivesB = archives.Count(row => row.ApplicationId == b.Id);
                                Assert.Equal(expectedArchivesA, archivesA);
                                Assert.Equal(expectedArchivesB, archivesB);
                                foreach (var archive in archives)
                                {
                                    var marker = archive.ApplicationId == a.Id ? "archive-a" : "archive-b";
                                    using (var json = JsonDocument.Parse(archive.BranchesJson))
                                    {
                                        Assert.Equal(marker, Assert.Single(json.RootElement.GetProperty("Energy").EnumerateArray()).GetString());
                                    }
                                }

                                Assert.Equal(1, await database.Queryable<GameUserEntity>().CountAsync());
                                Assert.Equal(sessionsA - (phase == "源会话撤销" ? 1 : 0), activeA);
                                Assert.Equal(sessionsB, activeB);
                                Assert.Equal(directoryA, rowsA);
                                Assert.Equal(directoryB, rowsB);
                                Assert.Equal(profileCount, profiles.Count);
                                Assert.Equal(sessionsA, sa);
                                Assert.Equal(sessionsB, sb);
                                _output.WriteLine(JsonSerializer.Serialize(new
                                {
                                    phase, directoryA = rowsA, directoryB = rowsB,
                                    profilesA = profiles.Count(row => row.ApplicationId == a.Id), profilesB = profiles.Count(row => row.ApplicationId == b.Id), sessionsA = sa, sessionsB = sb, activeA, activeB, archivesA, archivesB
                                }));
                            }

                            await Snapshot("登记共享身份", 0, 0, 0, 0, 0);
                            using (var first = await Send(client, "Login", credentials, "a"))
                            {
                                Assert.Equal(HttpStatusCode.OK, first.StatusCode);
                                var token = await Token(first);
                                var session = await database.Queryable<SessionKeyEntity>().SingleAsync();
                                await Snapshot("仅 A 认证", 1, 0, 1, 1, 0);
                                await FirstArchive("a", token);
                                expectedArchivesA = 1;
                                await Snapshot("A 首次业务", 1, 0, 1, 1, 0);
                                var actor = new
                                {
                                    deviceId = "device", weChatId = "wechat", qqId = "qq", facebookId = "facebook", appleId = "apple", googleId = "google",
                                    weChatName = "test", qqName = "test", facebookName = "test", appleName = "test", googleName = "test", googleEmail = "test@example.test", appleEmail = "test@example.test"
                                };

                                async Task Relogins(string app, HttpStatusCode status)
                                {
                                    foreach (var action in new[] { "DeviceLogin", "WeChatLogin", "QQLogin", "FacebookLogin", "AppleLogin", "GoogleLogin" })
                                    {
                                        var count = await database.Queryable<SessionKeyEntity>().ClearFilter().CountAsync();
                                        using (var response = await Send(client, action, actor, app, token))
                                        {
                                            Assert.True(response.StatusCode == status, $"{action} {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
                                            Assert.Equal(count + (status == HttpStatusCode.OK ? 1 : 0), await database.Queryable<SessionKeyEntity>().ClearFilter().CountAsync());
                                        }
                                    }
                                }

                                await Relogins("b", HttpStatusCode.Forbidden);
                                await Snapshot("B 重登拒绝", 1, 0, 1, 1, 0);
                                await Relogins("a", HttpStatusCode.OK);
                                using (var allowed = await Send(client, "GameUserSession/Login", new { userId = user.Id }, "a", token))
                                {
                                    Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
                                    using (var denied = await Send(client, "GameUserSession/Login", new { userId = user.Id }, "b", token))
                                    {
                                        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                                        using (var independent = await Send(client, "Login", new { userName = "registered@example.test", password = credentials.Password }, "b"))
                                        {
                                            Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
                                            var tokenB = await Token(independent);
                                            await FirstArchive("b", tokenB);
                                            expectedArchivesB = 1;
                                            using (var firstB = await Send(client, "GameUserSession/Login", new { userId = user.Id }, "b", tokenB))
                                            {
                                                Assert.Equal(HttpStatusCode.OK, firstB.StatusCode);
                                                await Snapshot("B 独立认证", 1, 1, 2, 7, 1);
                                                var profile = await database.Queryable<GameAppPlayerProfileEntity>().SingleAsync(row => row.ApplicationId == a.Id);
                                                await database.Updateable<GameAppPlayerProfileEntity>().SetColumns(row => row.IsDeleted == true).Where(row => row.Id == profile.Id).ExecuteCommandAsync();
                                                await Relogins("a", HttpStatusCode.Forbidden);
                                                Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "Login", credentials, "a")).StatusCode);
                                                Assert.Equal(HttpStatusCode.OK, (await Send(client, "Login", credentials, "b")).StatusCode);
                                                await Snapshot("A 停用", 0, 1, 2, 7, 2);
                                                await database.Updateable<GameAppPlayerProfileEntity>().SetColumns(row => row.IsDeleted == false).Where(row => row.Id == profile.Id).ExecuteCommandAsync();
                                                var penalty = Fill(new GamePenaltyEntity
                                                {
                                                    ApplicationId = a.Id, TargetType = PenaltyTargetTypeEnum.Account,
                                                    TargetId = user.Id.ToString(), Status = PenaltyStatusEnum.Active, ActionType = PenaltyActionTypeEnum.Ban
                                                });
                                                await database.Insertable(penalty).ExecuteCommandAsync();
                                                await Relogins("a", HttpStatusCode.Forbidden);
                                                Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "Login", credentials, "a")).StatusCode);
                                                Assert.Equal(HttpStatusCode.OK, (await Send(client, "Login", credentials, "b")).StatusCode);
                                                await Snapshot("A 封禁", 1, 1, 2, 7, 3);
                                                await database.Deleteable<GamePenaltyEntity>().Where(row => row.Id == penalty.Id).ExecuteCommandAsync();
                                                Assert.Equal(HttpStatusCode.OK, (await Send(client, "Login", credentials, "a")).StatusCode);
                                                Assert.Equal(HttpStatusCode.OK, (await Send(client, "Login", credentials, "b")).StatusCode);
                                                await Snapshot("A 解封", 1, 1, 2, 8, 4);
                                                await database.Updateable<SessionKeyEntity>().SetColumns(row => row.IsEnabled == false).Where(row => row.Id == session.Id).ExecuteCommandAsync();
                                                await Relogins("a", HttpStatusCode.Forbidden);
                                                await Snapshot("源会话撤销", 1, 1, 2, 8, 4);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task RealHttp_SharedLegacyIdentity_ConcurrentProfiles_DisabledApplicationAndSelfBoundary()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (postgres!)
        {
            var config = postgres!.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var database = new SqlSugarScope(new List<ConnectionConfig> { config }))
            {
                SqlSugarSetup.InitDatabase(database, config, new[]
                {
                    typeof(ApplicationEntity), typeof(GameUserEntity), typeof(GameLoginIdentityEntity),
                    typeof(AppSignatureKeyEntity), typeof(SessionKeyEntity), typeof(GameUserEmailEntity),
                    typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity), typeof(GameAppPackageEntity), typeof(GameAreaEntity), typeof(ClientApiPolicyEntity),
                    typeof(GameUserArchiveEntity), typeof(GamePlayerOrderEntity), typeof(GameAppServerConfigEntity), typeof(GameLoginTicketKeyEntity)
                });
                var a = new ApplicationEntity { Name = "identity-a", Code = "identity-a", IsEnabled = true };
                var b = new ApplicationEntity { Name = "identity-b", Code = "identity-b", IsEnabled = true };
                await database.Insertable(new[] { a, b }).ExecuteCommandAsync();
                // 登录分包：每个应用一个启用分包，分包随请求体提交。
                _packageA = await SeedPackageAsync(database, a.Id, "identity-a-package");
                _packageB = await SeedPackageAsync(database, b.Id, "identity-b-package");
                await database.Insertable(new[]
                {
                    Fill(new ClientApiPolicyEntity { ApplicationId = a.Id, SigningKey = "identity-token-a", LifetimeMinutes = 60, IsEnabled = true }),
                    Fill(new ClientApiPolicyEntity { ApplicationId = b.Id, SigningKey = "identity-token-b", LifetimeMinutes = 60, IsEnabled = true })
                }).ExecuteCommandAsync();
                var passwordService = new GameUserPasswordService();
                var user = Fill(new GameUserEntity
                {
                    UserName = "pre-migration-account", Name = "legacy",
                    Email = "legacy@example.test", EmailPassword = passwordService.Hash("test-password"),
                    Status = GameUserStatus.Active, Password = passwordService.Hash("test-password")
                });
                await database.Insertable(user).ExecuteCommandAsync();
                await database.Insertable(new[]
                {
                    Fill(new AppSignatureKeyEntity { ApplicationId = a.Id, Kid = "identity-a", Secret = "test-signature-a", IsEnabled = true }),
                    Fill(new AppSignatureKeyEntity { ApplicationId = b.Id, Kid = "identity-b", Secret = "test-signature-b", IsEnabled = true })
                }).ExecuteCommandAsync();
                var before = JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().InSingleAsync(user.Id));
                var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unused-test-policy", 60), database);
                using (var host = await Host(database))
                {
                    using (var client = host.GetTestClient())
                    {
                        var payload = new { userName = user.UserName, password = "test-password" };
                        var loginA = await Send(client, "Login", payload, "a");
                        Assert.Equal(HttpStatusCode.OK, loginA.StatusCode);
                        var tokenA = await Token(loginA);
                        var identityA = await issuer.ValidateAsync(tokenA);
                        Assert.Equal(user.Id, identityA.UserId);
                        Assert.Equal(a.Id, identityA.ApplicationId);
                        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Send(client, "Login", payload, "b")));
                        foreach (var response in concurrent)
                        {
                            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                        }

                        var tokenB = await Token(concurrent[0]);
                        Assert.Equal(user.Id, (await issuer.ValidateAsync(tokenB)).UserId);
                        Assert.Equal(b.Id, (await issuer.ValidateAsync(tokenB)).ApplicationId);
                        foreach (var application in new[] { "a", "b" })
                        {
                            using (var emailLogin = await Send(client, "Login", new { userName = user.Email, password = "test-password" }, application))
                            {
                                Assert.Equal(HttpStatusCode.OK, emailLogin.StatusCode);
                                var emailIdentity = await issuer.ValidateAsync(await Token(emailLogin));
                                Assert.Equal(user.Id, emailIdentity.UserId);
                                Assert.Equal(application == "a" ? a.Id : b.Id, emailIdentity.ApplicationId);
                            }
                        }

                        Assert.Equal(2, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync(x => x.UserId == user.Id));
                        Assert.Equal(1, await database.Queryable<GameUserEntity>().CountAsync());
                        await database.Insertable(new[]
                        {
                            Fill(new GameUserArchiveEntity { ApplicationId = a.Id, UserId = user.Id, SyncTime = 111 }),
                            Fill(new GameUserArchiveEntity { ApplicationId = b.Id, UserId = user.Id, SyncTime = 222 })
                        }).ExecuteCommandAsync();
                        await database.Insertable(new[]
                        {
                            Fill(new GamePlayerOrderEntity { ApplicationId = a.Id, SourcePackageId = _packageA, EffectivePackageId = _packageA, AccountId = user.Id.ToString(), Status = GamePlayerOrderStatusEnum.Shipped, Amount = 500 }),
                            Fill(new GamePlayerOrderEntity { ApplicationId = b.Id, SourcePackageId = _packageB, EffectivePackageId = _packageB, AccountId = user.Id.ToString(), Status = GamePlayerOrderStatusEnum.Shipped, Amount = 700 })
                        }).ExecuteCommandAsync();
                        await database.Insertable(new[]
                        {
                            Fill(new GameAppServerConfigEntity { ApplicationId = a.Id, Key = "same-key", Config = "[1]", Md5 = "a", Enabled = true }),
                            Fill(new GameAppServerConfigEntity { ApplicationId = b.Id, Key = "same-key", Config = "[2]", Md5 = "b", Enabled = true })
                        }).ExecuteCommandAsync();
                        using (var sessionA = await Send(client, "GameUserSession/Login", new { userId = user.Id }, "a", tokenA))
                        {
                            using (var sessionB = await Send(client, "GameUserSession/Login", new { userId = user.Id }, "b", tokenB))
                            {
                                Assert.Equal(HttpStatusCode.OK, sessionA.StatusCode);
                                Assert.Equal(HttpStatusCode.OK, sessionB.StatusCode);
                                using (var sessionJsonA = JsonDocument.Parse(await sessionA.Content.ReadAsStringAsync()))
                                {
                                    using (var sessionJsonB = JsonDocument.Parse(await sessionB.Content.ReadAsStringAsync()))
                                    {
                                        var dataA = Data(sessionJsonA);
                                        var dataB = Data(sessionJsonB);
                                        Assert.Equal(111, dataA.GetProperty("LastSyncTime").GetInt64());
                                        Assert.Equal(222, dataB.GetProperty("LastSyncTime").GetInt64());
                                        Assert.Equal(500, dataA.GetProperty("TotalPay").GetInt64());
                                        Assert.Equal(700, dataB.GetProperty("TotalPay").GetInt64());
                                        Assert.Contains("[1]", dataA.GetProperty("Config").GetString());
                                        Assert.Contains("[2]", dataB.GetProperty("Config").GetString());
                                        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "GameUserSession/Login", new { userId = user.Id }, "b", tokenA)).StatusCode);
                                        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "GameUserSession/Login", new { userId = user.Id }, "b")).StatusCode);
                                        var profile = await database.Queryable<GameAppPlayerProfileEntity>().FirstAsync(x => x.ApplicationId == a.Id && x.UserId == user.Id);
                                        await database.Updateable<GameAppPlayerProfileEntity>().SetColumns(x => new GameAppPlayerProfileEntity
                                        {
                                            IsDeleted = true, Status = (int)GameUserStatus.Banned, DeleteTime = 12345, DeletedId = 777, DeletedName = "operator"
                                        }).Where(x => x.Id == profile.Id).ExecuteCommandAsync();
                                        var stopped = JsonSerializer.Serialize(await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().InSingleAsync(profile.Id));
                                        foreach (var response in await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Send(client, "Login", payload, "a"))))
                                        {
                                            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                                        }

                                        Assert.Equal(HttpStatusCode.OK, (await Send(client, "Login", payload, "b")).StatusCode);
                                        Assert.Equal(stopped, JsonSerializer.Serialize(await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().InSingleAsync(profile.Id)));
                                        Assert.Equal(before, JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().InSingleAsync(user.Id)));

                                        var sessions = await database.Queryable<SessionKeyEntity>().CountAsync();
                                        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, "Login", payload, null)).StatusCode);
                                        var unauthorized = await Send(client, "ReActive", new { id = user.Id }, "b");
                                        Assert.Equal(HttpStatusCode.Forbidden, unauthorized.StatusCode);
                                        var foreign = Fill(new GameUserEntity { UserName = "other", Email = "foreign@example.test", Name = "other", Status = GameUserStatus.Active });
                                        await database.Insertable(foreign).ExecuteCommandAsync();
                                        var foreignBefore = JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().InSingleAsync(foreign.Id));
                                        var impersonation = new
                                        {
                                            id = foreign.Id, userId = foreign.Id, accessToken = tokenB,
                                            userName = foreign.Email, password = "test-password", code = "123456", email = foreign.Email,
                                            appleId = "foreign-apple", facebookId = "foreign-facebook", googleId = "foreign-google", qqId = "foreign-qq",
                                            weChatId = "foreign-wechat", phone = "13800138000", type = "phone"
                                        };
                                        foreach (var action in new[]
                                                 {
                                                     "BindAppleGameUser", "BindEmail", "BindFacebook", "BindGoogleGameUser", "BindPhone",
                                                     "BindQQ", "BindWeChat", "EmailReset", "Get", "LogOff", "ReActive", "Unbind", "UnbindAppleGameUser",
                                                     "UnbindFacebookGameUser", "UnbindGoogleGameUser", "UnbindQQGameUser", "UnbindWeChatGameUser"
                                                 })
                                        {
                                            using (var denied = await Send(client, action, impersonation, "b", tokenB))
                                            {
                                                Assert.True(denied.StatusCode == HttpStatusCode.Forbidden, action + ": " + await denied.Content.ReadAsStringAsync());
                                            }
                                        }

                                        Assert.Equal(foreignBefore, JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().InSingleAsync(foreign.Id)));
                                        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "BindWeChat", new { userId = foreign.Id, weChatId = "attacker" }, "b", tokenB)).StatusCode);
                                        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "BindWeChat", new { userId = user.Id, weChatId = "same-global-account" }, "b", tokenA)).StatusCode);
                                        Assert.Equal(HttpStatusCode.OK, (await Send(client, "BindWeChat", new { userId = user.Id, weChatId = "same-global-account" }, "b", tokenB)).StatusCode);
                                        Assert.Equal("same-global-account", (await database.Queryable<GameUserEntity>().InSingleAsync(user.Id)).WeChatId);
                                        Assert.NotEqual("attacker", (await database.Queryable<GameUserEntity>().InSingleAsync(foreign.Id)).WeChatId);
                                        Assert.Equal(sessions, await database.Queryable<SessionKeyEntity>().CountAsync());
                                        Assert.Equal(HttpStatusCode.Forbidden, (await Send(client, "WeChatLogin", new { weChatId = "same-global-account" }, "b")).StatusCode);
                                        Assert.Equal(HttpStatusCode.OK, (await Send(client, "WeChatLogin", new { weChatId = "same-global-account" }, "b", tokenB)).StatusCode);

                                        var context = new DefaultHttpContext();
                                        context.Request.Headers["ApplicationId"] = a.Id.ToString();
                                        var resolver = new ApplicationRuntimeResolver(database);
                                        await Assert.ThrowsAsync<BadHttpRequestException>(() => resolver.RequireAsync(context));
                                        var credential = await database.Queryable<AppSignatureKeyEntity>().FirstAsync(x => x.Kid == "identity-a");
                                        context.Items[ApplicationRuntimeResolver.VerifiedSignatureKeyItem] = new VerifiedSignatureKey(credential.Id, credential.ApplicationId, credential.Kid);
                                        var package = Fill(new GameAppPackageEntity { ApplicationId = b.Id, Name = "foreign", PackageName = "identity.foreign", IsEnabled = true });
                                        await database.Insertable(package).ExecuteCommandAsync();
                                        await Assert.ThrowsAsync<BadHttpRequestException>(() => resolver.RequireAsync(context, package.Id));
                                        await database.Updateable<AppSignatureKeyEntity>().SetColumns(x => x.IsEnabled == false).Where(x => x.Kid == "identity-a").ExecuteCommandAsync();
                                        await Assert.ThrowsAsync<BadHttpRequestException>(() => resolver.RequireAsync(context));
                                        _output.WriteLine(JsonSerializer.Serialize(new
                                        {
                                            provider = "PostgreSQL", userId = user.Id, applicationA = a.Id, applicationB = b.Id,
                                            sameIdentityAcrossApplications = true, concurrentFirstLogins = 8, retainedProfiles = 2, stoppedAttempts = 4,
                                            stoppedEvidenceUnchanged = true, globalSnapshotBeforeSelfMutationUnchanged = true, otherApplicationLogin = "OK",
                                            forgedHeader = "403", missingAttribution = "403", foreignSelfMutation = "403", crossPackage = "404", revokedKey = "403"
                                        }));
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [SkippableFact]
    public async Task RealHttp_Register_RollBackFailedIssuance_ThenRetrySameIdentity()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (postgres!)
        {
            var config = postgres!.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var database = new SqlSugarScope(new List<ConnectionConfig> { config }))
            {
                SqlSugarSetup.InitDatabase(database, config, new[]
                {
                    typeof(ApplicationEntity), typeof(GameUserEntity), typeof(GameLoginIdentityEntity),
                    typeof(AppSignatureKeyEntity), typeof(SessionKeyEntity), typeof(GameUserEmailEntity),
                    typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity), typeof(ClientApiPolicyEntity),
                    typeof(GameUserArchiveEntity), typeof(GamePlayerOrderEntity), typeof(GameAppServerConfigEntity), typeof(GameAppPackageEntity)
                });
                var application = new ApplicationEntity { Name = "atomic-identity", Code = "atomic-identity", IsEnabled = true };
                await database.Insertable(application).ExecuteCommandAsync();
                _packageA = await SeedPackageAsync(database, application.Id, "atomic-identity-package");
                await database.Insertable(Fill(new AppSignatureKeyEntity
                {
                    ApplicationId = application.Id,
                    Kid = "identity-a", Secret = "test-signature-a", IsEnabled = true
                })).ExecuteCommandAsync();
                using (var host = await Host(database))
                {
                    using (var client = host.GetTestClient())
                    {
                        var register = new { userName = "retry-account", password = "retry-password" };
                        {
                            using (var failed = await Send(client, "Register", register, "a"))
                            {
                                Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
                                Assert.Equal(0, await database.Queryable<GameUserEntity>().CountAsync());
                                Assert.Equal(0, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                                Assert.Equal(0, await database.Queryable<SessionKeyEntity>().CountAsync());
                            }
                        }
                        await database.Insertable(Fill(new ClientApiPolicyEntity
                        {
                            ApplicationId = application.Id,
                            SigningKey = "atomic-token-key", LifetimeMinutes = 60, IsEnabled = true
                        })).ExecuteCommandAsync();
                        // 用真实数据库约束令最后的会话写入失败，验证前面的账号和档案一起回滚。
                        var table = database.EntityMaintenance.GetTableName<SessionKeyEntity>();
                        await database.Ado.ExecuteCommandAsync($"ALTER TABLE \"{table}\" ADD CONSTRAINT reject_identity_session CHECK (false)");
                        {
                            using (var failed = await Send(client, "Register", register, "a"))
                            {
                                Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
                                Assert.Equal(0, await database.Queryable<GameUserEntity>().CountAsync());
                                Assert.Equal(0, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                                Assert.Equal(0, await database.Queryable<SessionKeyEntity>().CountAsync());
                            }
                        }
                        var email = new { Email = "registration@example.test", Password = "test-password", Code = "789123" };
                        var verification = Fill(new GameUserEmailEntity
                        {
                            ApplicationId = application.Id, Email = email.Email, UserName = email.Email, Language = "en",
                            TemplateId = "145226", Code = email.Code, ExpirationTime = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
                            IsEnabled = true
                        });
                        await database.Insertable(verification).ExecuteCommandAsync();
                        using (var failed = await Send(client, "RegisterByEmail", email, "a"))
                        {
                            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
                            Assert.Equal(0, await database.Queryable<GameUserEntity>().CountAsync());
                            Assert.Equal(verification.ExpirationTime, (await database.Queryable<GameUserEmailEntity>().SingleAsync()).ExpirationTime);
                        }

                        await database.Ado.ExecuteCommandAsync($"ALTER TABLE \"{table}\" DROP CONSTRAINT reject_identity_session");
                        using (var registered = await Send(client, "Register", register, "a"))
                        {
                            Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
                            var token = await Token(registered);
                            var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("unused", 60), database);
                            var identity = await issuer.ValidateAsync(token);
                            Assert.True(identity.IsValid);
                            Assert.Equal((await database.Queryable<GameUserEntity>().SingleAsync()).Id, identity.UserId);
                            Assert.Equal(application.Id, identity.ApplicationId);
                            Assert.Equal(1, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                            Assert.Equal(1, await database.Queryable<SessionKeyEntity>().CountAsync());
                            var snapshot = JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().ToListAsync());
                            await database.Ado.ExecuteCommandAsync($"ALTER TABLE \"{table}\" ADD CONSTRAINT reject_identity_session CHECK (false) NOT VALID");
                            using (var failedLogin = await Send(client, "Login", register, "a"))
                            {
                                Assert.Equal(HttpStatusCode.ServiceUnavailable, failedLogin.StatusCode);
                                Assert.Equal(snapshot, JsonSerializer.Serialize(await database.Queryable<GameUserEntity>().ToListAsync()));
                                Assert.Equal(1, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                                Assert.Equal(1, await database.Queryable<SessionKeyEntity>().CountAsync());
                                await database.Ado.ExecuteCommandAsync($"ALTER TABLE \"{table}\" DROP CONSTRAINT reject_identity_session");
                                using (var retriedLogin = await Send(client, "Login", register, "a"))
                                {
                                    Assert.Equal(HttpStatusCode.OK, retriedLogin.StatusCode);
                                    // 模拟控制面后半段配置读取故障：前面的建档和存档会话更新必须一起撤销。
                                    await database.Deleteable<GameAppPlayerProfileEntity>().Where(x => x.UserId == identity.UserId).ExecuteCommandAsync();
                                    var archive = Fill(new GameUserArchiveEntity
                                    {
                                        ApplicationId = application.Id, UserId = identity.UserId,
                                        SyncTime = 123, SessionId = 456, SessionDeviceModel = "before"
                                    });
                                    await database.Insertable(archive).ExecuteCommandAsync();
                                    var archiveBefore = JsonSerializer.Serialize(await database.Queryable<GameUserArchiveEntity>().InSingleAsync(archive.Id));
                                    var configTable = database.EntityMaintenance.GetTableName<GameAppServerConfigEntity>();
                                    await database.Ado.ExecuteCommandAsync($"ALTER TABLE \"{configTable}\" RENAME TO identity_config_fault");
                                    using (var failedSession = await Send(client, "GameUserSession/Login", new { userId = identity.UserId, version = "1.0.0", deviceModel = "after" }, "a", token))
                                    {
                                        Assert.Equal(HttpStatusCode.InternalServerError, failedSession.StatusCode);
                                        Assert.Equal(0, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                                        Assert.Equal(archiveBefore, JsonSerializer.Serialize(await database.Queryable<GameUserArchiveEntity>().InSingleAsync(archive.Id)));
                                        await database.Ado.ExecuteCommandAsync($"ALTER TABLE identity_config_fault RENAME TO \"{configTable}\"");
                                        using (var retriedSession = await Send(client, "GameUserSession/Login", new { userId = identity.UserId, version = "1.0.0", deviceModel = "after" }, "a", token))
                                        {
                                            Assert.Equal(HttpStatusCode.OK, retriedSession.StatusCode);
                                            Assert.Equal(1, await database.Queryable<GameAppPlayerProfileEntity>().ClearFilter().CountAsync());
                                            Assert.Equal("after", (await database.Queryable<GameUserArchiveEntity>().InSingleAsync(archive.Id)).SessionDeviceModel);
                                            _output.WriteLine("PostgreSQL + real HMAC/MVC: missing policy and session INSERT failures leave no account/profile/key; same account retry succeeds with validated player token; existing identity survives failed login.");
                                        }
                                    }
                                }
                            }
                        }

                        async Task AssertSingleRegistration(string action, object request)
                        {
                            var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Send(client, action, request, "a")));
                            var successes = 0;
                            foreach (var response in responses)
                            {
                                using (response)
                                {
                                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                                    using (var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
                                    {
                                        if (document.RootElement.GetProperty("code").GetInt32() == 0)
                                        {
                                            successes++;
                                        }
                                    }
                                }
                            }

                            Assert.Equal(1, successes);
                        }

                        await AssertSingleRegistration("RegisterByEmail", email);
                        Assert.Equal(1, await database.Queryable<GameUserEntity>().CountAsync(row => row.Email == email.Email));
                        Assert.Equal(0, (await database.Queryable<GameUserEmailEntity>().SingleAsync()).ExpirationTime);
                        // 在最后一次写入后拉长并发窗口，覆盖提交阶段才报告的序列化冲突。
                        await database.Ado.ExecuteCommandAsync($@"
                            CREATE FUNCTION delay_registration_commit() RETURNS trigger LANGUAGE plpgsql AS $$
                            BEGIN
                                PERFORM pg_sleep(0.5);
                                RETURN NEW;
                            END;
                            $$;
                            CREATE TRIGGER delay_registration_commit AFTER INSERT ON ""{table}""
                            FOR EACH ROW EXECUTE FUNCTION delay_registration_commit();
                            ");
                        var duplicate = new { userName = "concurrent-registration", password = "test-password" };
                        await AssertSingleRegistration("Register", duplicate);
                        Assert.Equal(1, await database.Queryable<GameUserEntity>().CountAsync(row => row.UserName == duplicate.userName));
                    }
                }
            }
        }
    }

    private async Task<IHost> Host(ISqlSugarClient database)
    {
        var host = new HostBuilder().ConfigureWebHost(web => web.UseTestServer().ConfigureServices(services =>
        {
            services.AddLogging();
            services.AddMainDatabase(database);
            var configuration = new Microsoft.Extensions.Configuration.ConfigurationManager();
            foreach (var package in database.Queryable<GameAppPackageEntity>().ToList())
            {
                LoginSettingsFixture.Configure(database, package.ApplicationId, package.Id, "store:password,store:binding,store:session");
            }

            services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration);
            services.AddScoped<GameSessionLogin>();
            services.AddScoped<IGameLoginProvider, PasswordLoginProvider>();
            services.AddScoped<IGameLoginProvider, BindingLoginProvider>();
            services.AddScoped<IGameLoginProvider, SessionLoginProvider>();
            services.AddHttpContextAccessor();
            services.AddScoped<ApplicationRuntimeResolver>();
            services.AddScoped<ApplicationPlayerProfileService>();
            services.AddScoped<IClientApiOptionsProvider, ClientApiOptionsProvider>();
            services.AddScoped<ClientApiTokenIssuer>();
            services.AddScoped<ClientApiSessionKeyIssuer>();
            services.AddScoped<GameUserPasswordService>();
            services.AddScoped<IGamePenaltyEnforcementService, GamePenaltyEnforcementService>();
            services.AddSingleton<ICache>(new MemoryCacheService());
            services.AddSingleton<ISignatureKeyResolver, SignatureKeyResolver>();
            services.AddSingleton<IGameAppRiskEnforcementModeResolver, ClosedMode>();
            services.Configure<SignatureValidationOptions>(options => { options.IsEnabled = true; });
            services.AddHostControllers().AddApplicationPart(typeof(GameAccountController).Assembly);
        }).Configure(app =>
        {
            app.UseExceptionHandler(error => error.Run(context =>
            {
                context.Response.StatusCode = 500;
                return Task.CompletedTask;
            }));
            app.UseRouting();
            app.UseMiddleware<SignatureValidationMiddleware>();
            app.UseEndpoints(endpoints => { endpoints.MapControllers(); });
        })).Build();
        await host.StartAsync();
        return host;
    }

    private static long _nonce;

    /// <summary>为应用写入一个启用分包，返回分包主键（登录请求体按此提交）。</summary>
    private static async Task<long> SeedPackageAsync(ISqlSugarClient database, long applicationId, string packageName)
    {
        var package = new GameAppPackageEntity
        {
            ApplicationId = applicationId,
            Name = packageName,
            PackageName = packageName,
            PlatformCode = "ios",
            PlatformName = "iOS",
            ChannelCode = "official",
            ChannelName = "Official",
            IsEnabled = true,
            IsDeleted = false
        };
        await database.Insertable(package).ExecuteCommandAsync();
        return package.Id;
    }

    private async Task<HttpResponseMessage> Send(HttpClient client, string action, object input, string? application, string? token = null)
    {
        var external = !action.Contains('/') && action != "Login" && action.EndsWith("Login", StringComparison.Ordinal);
        var path = action.Contains('/') ? "/api/" + action : "/api/GameAccount/" + (external ? "Login" : action);
        // 登录分包随请求体提交：按签名应用取对应分包。
        var payload = JsonSerializer.SerializeToNode(input) as JsonObject ?? new JsonObject();
        payload["PackageId"] = application switch { "a" => _packageA, "b" => _packageB, _ => _packageA };
        if (external || action == "Login")
        {
            var kind = action[..^5].ToLowerInvariant();
            var credential = external
                ? (object)new { Kind = kind, Identifier = payload.First(pair => pair.Key.Equals(kind + "Id", StringComparison.OrdinalIgnoreCase)).Value, AccessToken = token }
                : new { Identifier = payload["userName"] ?? payload["UserName"], Password = payload["password"] ?? payload["Password"] };
            payload = JsonSerializer.SerializeToNode(new
            {
                PackageId = payload["PackageId"], Channel = "store", Provider = external ? "binding" : "password", Credential = credential
            })!.AsObject();
        }

        var body = JsonSerializer.SerializeToUtf8Bytes(payload);
        using (var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(body) })
        {
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var nonce = Interlocked.Increment(ref _nonce).ToString();
            var kid = "identity-" + (application ?? "b");
            var message = CanonicalRequestBuilder.BuildV2Message("POST", path, "", kid, ts, nonce, body);
            var signature = CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes("test-signature-" + (application ?? "b")), message);
            // 退役签名不能建立应用归属。
            var header = $"v2;{kid};{ts};{nonce};{Convert.ToBase64String(signature)}";
            if (application == null)
            {
                header = $"v1;{ts};{nonce};{Convert.ToBase64String(signature)}";
            }

            request.Headers.Add("Signature", header);
            if (application == null)
            {
                request.Headers.Add("ApplicationId", "1");
            }

            if (token != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return await client.SendAsync(request);
        }
    }

    private static JsonElement Data(JsonDocument json)
    {
        return json.RootElement.TryGetProperty("data", out var data) ? data : json.RootElement.GetProperty("Data");
    }

    private static async Task<string> Token(HttpResponseMessage response)
    {
        using (var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            var data = json.RootElement.TryGetProperty("data", out var camel) ? camel : json.RootElement.GetProperty("Data");
            return data.TryGetProperty("AccessToken", out var pascal) ? pascal.GetString()! : data.GetProperty("accessToken").GetString()!;
        }
    }

    private static T Fill<T>(T entity) where T : EntityBase
    {
        foreach (var property in typeof(T).GetProperties().Where(x => x.PropertyType == typeof(string) && x.CanWrite && !OrderPackageFixture.IsNullableString(x)))
        {
            if (property.GetValue(entity) == null)
            {
                property.SetValue(entity, string.Empty);
            }
        }

        foreach (var entry in new[] { new { Name = "IsDeleted", Initial = false }, new { Name = "IsEnabled", Initial = true } })
        {
            var name = entry.Name;
            var initial = entry.Initial;
            var flag = typeof(T).GetProperty(name);
            if (flag?.CanWrite == true && flag.GetValue(entity) == null)
            {
                flag.SetValue(entity, initial);
            }
        }

        return entity;
    }

    private sealed class ClosedMode : IGameAppRiskEnforcementModeResolver
    {
        public RiskEnforcementModeEnum Resolve()
        {
            return RiskEnforcementModeEnum.FailClosed;
        }
    }
}