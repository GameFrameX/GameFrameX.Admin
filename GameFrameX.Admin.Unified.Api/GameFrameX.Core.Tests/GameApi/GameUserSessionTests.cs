using GameFrameX.Client.Api.Services.Auth;
using GameFrameX.Core.Middleware;
using GameFrameX.Entity.Business;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Client.Api.GameUserSession.Dto;
using GameFrameX.Client.Api.GameUserSession;
using System.Reflection;
using System.Text.Json;
using GameFrameX.Core.Enum;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.ServerConfig;
using GameFrameX.Client.Api.Services;
using GameFrameX.Entity.Enum;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.GameApi;

/// <summary>
///  ：登录控制面契约（正常/首启无档/换端顶号/累计充值/注销 rcode=2/版本纯函数/路由守护）
/// <para>契约来源： change.md 28 字段四态去向 + config 差异下发（数据源切独立库
/// game_app_server_config 表，含基线/应用行合并与 Enabled 过滤语义）+ P0-2 存档行会话列。</para>
/// </summary>
public sealed class GameUserSessionTests
{
    [Fact]
    public async Task Login_WithArchive_EchoesSyncFields_WritesSessionColumns()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameUserArchiveEntity>(db);
            await repository.InsertAsync(MakeArchive(8001, "uuid-a", "iPhone13", 123456));
            var controller = CreateController(db, 8001);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8001))));
            Assert.Equal(0, data.GetProperty("Rcode").GetInt64());
            // 存档三回显：SyncTime/InstallationId/DeviceModel 原样下发
            Assert.Equal(123456, data.GetProperty("LastSyncTime").GetInt64());
            Assert.Equal("uuid-a", data.GetProperty("InstallationId").GetString());
            Assert.Equal("iPhone13", data.GetProperty("UpdateDeviceModel").GetString());
            // P0-2：会话列成对写回存档行（SessionId == 下发 Session）
            var row = db.MainDb.Queryable<GameUserArchiveEntity>().Single(x => x.UserId == 8001);
            Assert.Equal(data.GetProperty("Session").GetInt64(), row.SessionId);
            Assert.Equal("SM-G991B", row.SessionDeviceModel);
            // 常量回显与请求回显
            Assert.Equal(60, data.GetProperty("HeartBeatInterval").GetInt64());
            Assert.Equal(300, data.GetProperty("HeartBeatIntervalIdle").GetInt64());
            Assert.Equal(1724115000, data.GetProperty("RequestId").GetInt64());
            Assert.True(data.GetProperty("ServerTime").GetInt64() > 0);
        }
    }

    [Fact]
    public async Task Login_FirstLogin_NoArchive_DoesNotCreateRow()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, 8002);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8002))));
            Assert.Equal(0, data.GetProperty("Rcode").GetInt64());
            // 首启无档：lastSyncTime=0 / 换端两键空串（客户端走本地存档兜底）
            Assert.Equal(0, data.GetProperty("LastSyncTime").GetInt64());
            Assert.Equal(string.Empty, data.GetProperty("InstallationId").GetString());
            Assert.Equal(string.Empty, data.GetProperty("UpdateDeviceModel").GetString());
            Assert.True(data.GetProperty("Session").GetInt64() > 0);
            // 存档行由 存档链路负责建行，登录不代建
            Assert.Equal(0, db.MainDb.Queryable<GameUserArchiveEntity>().Count(x => x.UserId == 8002));
        }
    }

    [Fact]
    public async Task Login_SecondDevice_SessionOverwritten()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameUserArchiveEntity>(db);
            await repository.InsertAsync(MakeArchive(8003));
            var controller = CreateController(db, 8003);

            var first = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8003, "device-A"))));
            var second = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8003, "device-B"))));
            Assert.NotEqual(first.GetProperty("Session").GetInt64(), second.GetProperty("Session").GetInt64());

            // ponytail: 单副本起步——后登录覆盖（顶号），不保留历史会话
            var row = db.MainDb.Queryable<GameUserArchiveEntity>().Single(x => x.UserId == 8003);
            Assert.Equal(second.GetProperty("Session").GetInt64(), row.SessionId);
            Assert.Equal("device-B", row.SessionDeviceModel);
        }
    }

    [Fact]
    public async Task Login_TotalPay_SumsShippedOrdersOnly()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GamePlayerOrderEntity>(db);
            db.SeedPackage(6001, "session-package", FixtureApplicationId);
            db.SeedAreaClassify(6010, FixtureApplicationId);
            db.SeedArea(6011, 6010);
            await repository.InsertAsync(MakeOrder(8004, "pay_t1", (int)GamePlayerOrderStatusEnum.Shipped, 660));
            await repository.InsertAsync(MakeOrder(8004, "pay_t2", (int)GamePlayerOrderStatusEnum.Unpaid, 990));
            await repository.InsertAsync(MakeOrder(8005, "pay_t3", (int)GamePlayerOrderStatusEnum.Shipped, 500));
            var controller = CreateController(db, 8004);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8004))));
            // 已到账（Shipped 及以后）计入，未付款不计入；他人订单不串
            Assert.Equal(660, data.GetProperty("TotalPay").GetInt64());
        }
    }

    [Fact]
    public async Task Login_DeletedUser_ReturnsRcode2_WithLogoutTime()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameUserEntity>(db);
            await repository.InsertAsync(MakeUser(8006, GameUserStatus.Deleted, 888));
            var controller = CreateController(db, 8006);

            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(MakeLogin(8006))));
            Assert.Equal(2, data.GetProperty("Rcode").GetInt64());
            Assert.Equal(888, data.GetProperty("LogoutTime").GetInt64());
        }
    }

    [Fact]
    public async Task Login_UserRowMissing_RejectsWithoutCreatingProfile()
    {
        using (var db = new ClientApiTestDb())
        {
            var controller = CreateController(db, 8007, seedIdentity: false);
            await Assert.ThrowsAsync<BadHttpRequestException>(() => controller.Login(MakeLogin(8007)));
            Assert.Equal(0, db.MainDb.Queryable<GameAppPlayerProfileEntity>().Count());
        }
    }

    [Fact]
    public async Task Login_UnknownConfigKeys_NotEchoed_ServesDbRows()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameAppServerConfigEntity>(db);
            await repository.InsertAsync(MakeServerConfig(319200000000101, "frame", "[1,2,3]", Md5Frame));
            await repository.InsertAsync(MakeServerConfig(319200000000102, "badge", "[4,5]", Md5Badge));
            var controller = CreateController(db, 8008);

            var request = MakeLogin(8008);
            request.ConfigEntries = new List<GameUserSessionConfigEntryRequest>
            {
                new() { ConfigKey = "ServerConfigKey1", ConfigMd5 = "md5-a", },
                new() { ConfigKey = "ActivityType2", ConfigMd5 = "md5-b", },
            };
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(request)));
            var config = JsonDocument.Parse(data.GetProperty("Config").GetString()!).RootElement;
            // ：库里没有的键不回显（客户端删除本地该键，与原厂「无内容不下发」一致）
            Assert.False(config.TryGetProperty("ServerConfigKey1", out _));
            Assert.False(config.TryGetProperty("ActivityType2", out _));
            // 库内键上行 md5 不等 → 下发内容（数据源为库内行，不再依赖嵌入种子）
            Assert.Equal(3, config.GetProperty("frame").GetProperty("config").GetArrayLength());
            Assert.True(config.GetProperty("badge").TryGetProperty("config", out _));
            Assert.Equal(Md5Frame, config.GetProperty("frame").GetProperty("md5").GetString());
        }
    }

    [Fact]
    public async Task Login_MatchingMd5_ServesMd5Only()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameAppServerConfigEntity>(db);
            await repository.InsertAsync(MakeServerConfig(319200000000101, "frame", "[1,2,3]", Md5Frame));
            await repository.InsertAsync(MakeServerConfig(319200000000102, "badge", "[4,5]", Md5Badge));
            var controller = CreateController(db, 8009);

            var request = MakeLogin(8009);
            request.ConfigEntries = new List<GameUserSessionConfigEntryRequest>
            {
                new() { ConfigKey = "frame", ConfigMd5 = Md5Frame, },
            };
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(request)));
            var config = JsonDocument.Parse(data.GetProperty("Config").GetString()!).RootElement;
            // md5 相等 → 只回 {md5} 不带 config（客户端不写不删不重启，省流量增量形态）
            var frame = config.GetProperty("frame");
            Assert.Equal(Md5Frame, frame.GetProperty("md5").GetString());
            Assert.False(frame.TryGetProperty("config", out _));
            // 其余库内键上行缺失 → 照常下发内容
            Assert.True(config.GetProperty("badge").TryGetProperty("config", out _));
        }
    }

    [Fact]
    public async Task Login_NoConfigEntries_ServesAllEnabledRows()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameAppServerConfigEntity>(db);
            await repository.InsertAsync(MakeServerConfig(319200000000101, "frame", "[1,2,3]", Md5Frame));
            await repository.InsertAsync(MakeServerConfig(319200000000102, "badge", "[4,5]", Md5Badge));
            await repository.InsertAsync(MakeServerConfig(319200000000103, "notify", "{}", Md5Badge, enabled: false));
            var controller = CreateController(db, 8010);

            var request = MakeLogin(8010);
            request.ConfigEntries = new List<GameUserSessionConfigEntryRequest>();
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Login(request)));
            var config = JsonDocument.Parse(data.GetProperty("Config").GetString()!).RootElement;
            // 首登无上行条目 = 全部生效键视为 md5 不等 → 全量下发；Enabled=false 键不下发（客户端删本地该键保持空态）
            Assert.Equal(2, config.GetPropertyCount());
            Assert.True(config.GetProperty("frame").TryGetProperty("config", out _));
            Assert.True(config.GetProperty("badge").TryGetProperty("config", out _));
            Assert.False(config.TryGetProperty("notify", out _));
        }
    }

    [Fact]
    public async Task GameServerConfigProvider_SelectsLatestEnabledRowPerKey()
    {
        using (var db = new ClientApiTestDb())
        {
            var repository = CreateRepository<GameAppServerConfigEntity>(db);
            await repository.InsertAsync(MakeServerConfig(319200000000101, "frame", "[1,2,3]", Md5Frame));
            await repository.InsertAsync(MakeServerConfig(319200000000102, "badge", "[4,5]", Md5Badge));
            await repository.InsertAsync(MakeServerConfig(319200000000103, "notify", "{}", Md5Badge, enabled: false));
            await repository.InsertAsync(MakeServerConfig(319200000000201, "frame", "[9]", Md5FrameApp));

            // 同键启用记录主键较大者生效，禁用键不下发。
            var appView = await GameServerConfigProvider.LoadEffectiveAsync(repository, FixtureApplicationId);
            Assert.Equal(2, appView.Count);
            Assert.Equal(Md5FrameApp, appView["frame"].Md5);
            Assert.Equal("[9]", appView["frame"].Config);
            Assert.Equal(Md5Badge, appView["badge"].Md5);
            Assert.False(appView.ContainsKey("notify"));

        }
    }

    [Fact]
    public void IsClientVersionTooLow_SemanticCompare_LenientFallback()
    {
        Assert.True(GameUserSessionController.IsClientVersionTooLow("0.9.0", "1.0.0"));
        Assert.False(GameUserSessionController.IsClientVersionTooLow("1.0.0", "1.0.0"));
        Assert.False(GameUserSessionController.IsClientVersionTooLow("1.47.1", "1.47.0"));
        // 解析失败放行：异形版本号不拦游客 / 非法 min 同放行
        Assert.False(GameUserSessionController.IsClientVersionTooLow("abc", "1.0.0"));
        Assert.False(GameUserSessionController.IsClientVersionTooLow("1.0.0", "not-a-version"));
        // 起步常量恒放行（管理面配置化留 P1）
        Assert.False(GameUserSessionController.IsClientVersionTooLow("0.0.0", GameUserSessionController.MinClientVersion));
    }

    [Fact]
    public void Controller_HasExplicitRouteAndHttpPostVerbs()
    {
        Assert.Equal("api/[controller]/[action]",
                     typeof(GameUserSessionController).GetCustomAttribute<RouteAttribute>()?.Template);
        Assert.NotNull(typeof(GameUserSessionController).GetMethod(nameof(GameUserSessionController.Login))!.GetCustomAttribute<HttpPostAttribute>());
    }

    private const long FixtureApplicationId = 310001;

    private static GameUserSessionController CreateController(ClientApiTestDb db, long userId, bool seedIdentity = true)
    {
        var controller = new GameUserSessionController(
            CreateRepository<GameUserArchiveEntity>(db), CreateRepository<GameUserEntity>(db),
            CreateRepository<GamePlayerOrderEntity>(db), CreateRepository<GameAppServerConfigEntity>(db));
        db.InitBusinessTables(typeof(GameAppPlayerProfileEntity), typeof(GamePenaltyEntity));
        var user = db.MainDb.Queryable<GameUserEntity>().InSingle(userId);
        if (user == null && seedIdentity) { user = db.SeedUser(userId, "session-player-" + userId); }
        var issuer = new ClientApiTokenIssuer(FakeOptionsProvider.WithTokenPolicy("session-fixture-policy", 60));
        var token = issuer.IssueAsync(user ?? MakeUser(userId, GameUserStatus.Active, 0), "Fixture", FixtureApplicationId).GetAwaiter().GetResult();
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer " + token.Token;
        ClientIdentityTestContext.ApplyCredential(db, context, FixtureApplicationId);
        context.RequestServices = new ServiceCollection().AddSingleton(issuer).BuildServiceProvider();
        controller.ControllerContext = new ControllerContext { HttpContext = context };
        return controller;
    }

    private static SqlSugarRepository<T> CreateRepository<T>(ClientApiTestDb db) where T : GameFrameX.Foundation.Orm.Entity.EntityBase, new()
    {
        db.InitBusinessTables(typeof(T));
        db.InitBusinessTables(typeof(ApplicationEntity));
        if (!db.MainDb.Queryable<ApplicationEntity>().Any(x => x.Id == FixtureApplicationId))
            { db.SeedApplication(FixtureApplicationId, "session-fixture"); }
        return new SqlSugarRepository<T>(db.MainDb);
    }

    private static GameUserSessionLoginRequest MakeLogin(long userId, string deviceModel = "SM-G991B")
    {
        return new GameUserSessionLoginRequest
        {
            UserId = userId,
            Version = "1.47.1",
            Channel = 60,
            RequestId = 1724115000,
            InstallId = "install-uuid-1",
            DeviceModel = deviceModel,
        };
    }

    /// <summary>
    /// 测试用 md5 版本号（登录链路只比较相等性，不校验格式；值任意但区分行）
    /// </summary>
    private const string Md5Frame = "a67d42b17043bc244f73d8557a871b0a";
    private const string Md5Badge = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private const string Md5FrameApp = "1a2b3c4d5e6f708192a3b4c5d6e7f809";

    private static GameAppServerConfigEntity MakeServerConfig(long id, string key, string config, string md5, bool enabled = true)
    {
        return new GameAppServerConfigEntity
        {
            Id = id,
            ApplicationId = FixtureApplicationId,
            Key = key,
            Config = config,
            Md5 = md5,
            Enabled = enabled,
        };
    }

    private static GameUserArchiveEntity MakeArchive(long userId, string installationId = "uuid-a", string deviceModel = "iPhone13", long syncTime = 123456)
    {
        return new GameUserArchiveEntity
        {
            Name = "archive-" + userId,
            ApplicationId = FixtureApplicationId,
            UserId = userId,
            SyncTime = syncTime,
            BranchesJson = "{}",
            InstallationId = installationId,
            DeviceModel = deviceModel,
            ClientVersion = "1.47.0",
        };
    }

    private static GameUserEntity MakeUser(long id, GameUserStatus status, long deletedTime)
    {
        return new GameUserEntity
        {
            Id = id,
            Name = "user-" + id,
            UserName = "u" + id,
            Password = "p",
            Email = string.Empty,
            EmailPassword = string.Empty,
            GoogleId = string.Empty,
            AppleId = string.Empty,
            FacebookId = string.Empty,
            TwitterId = string.Empty,
            DiscordId = string.Empty,
            QqId = string.Empty,
            WeChatId = string.Empty,
            DeviceId = string.Empty,
            Phone = string.Empty,
            Avatar = string.Empty,
            Status = status,
            DeletedTime = deletedTime,
        };
    }

    private static GamePlayerOrderEntity MakeOrder(long userId, string orderId, int status, long amount)
    {
        return new GamePlayerOrderEntity
        {
            ApplicationId = FixtureApplicationId,
            AccountId = userId.ToString(),
            PlayerId = userId.ToString(),
            AreaId = 6011,
            SourcePackageId = 6001,
            EffectivePackageId = 6001,
            OrderId = orderId,
            ProductId = "gold.premium",
            Status = (GamePlayerOrderStatusEnum)status,
            Amount = (uint)amount,
            PayChannel = "100",
            Platform = "1",
            Channel = string.Empty,
            SubChannel = string.Empty,
            Country = "US",
            Content = string.Empty,
            AdventureSuffix = string.Empty,
        };
    }
}
