using GameFrameX.Advertisement.Pangle;
using GameFrameX.Client.Api.Integrations.Advertisement.Dto;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using GameFrameX.Core.SignatureAuth;
using System.Text;
using GameFrameX.Advertisement.Abstract;
using GameFrameX.Advertisement.AdMob;
using GameFrameX.Advertisement.TopOn;
using GameFrameX.Advertisement.UnityAds;
using GameFrameX.Client.Api.Integrations.Advertisement;
using GameFrameX.Client.Api.Services.ClientApiOptions;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Http.Normalization;
using GameFrameX.Foundation.Json;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// <see cref="GameAdvertisementRewardService"/> 单测。
/// <para>覆盖三 Provider（TopOn / AdMob / UnityAds）验签 fail-closed、幂等重放、schema 驱动参数改名、发放失败→重试→成功。</para>
/// </summary>
public sealed class GameAdvertisementRewardServiceTests
{
    private const long PlayerId = 7001;
    private const long UserId = 7002;
    private const long AreaId = 8001;
    private const long ClassifyId = 9001;
    private const string DispatchPath = "/game/api/req_player_send_advertisement_item";

    [Fact]
    public async Task TopOn_ValidSignature_DispatchesOnce_And_WritesSuccessLedger()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret", };
            var query = BuildTopOnQuery(option, "TX-1001", PlayerId, null);
            SignTopOn(option, query);
            var service = CreateService(db, option, handler, query);

            var result = await service.ReceiveTopOnAsync();

            Assert.True(result.IsValid);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, result.Status);
            Assert.Equal("adreward:6001:topon:TX-1001", result.IdempotencyKey);
            Assert.Equal(1, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rows);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, rows[0].Status);
        }
    }

    [Fact]
    public async Task UpgradedLedger_ReplaysWithoutDispatchingTwice()
    {
        using (var database = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret" };
            var query = BuildTopOnQuery(option, "TX:1001", PlayerId, null);
            SignTopOn(option, query);
            var service = CreateService(database, option, handler, query);
            Assert.True((await service.ReceiveTopOnAsync()).IsValid);
            // 构造安装分包约束之前的账本。
            database.MainDb.Ado.ExecuteCommand("ALTER TABLE game_advertisement_reward_entity DROP CONSTRAINT ck_own_game_advertisement_reward_entity_package_key");
            await database.MainDb.Updateable<GameAdvertisementRewardEntity>()
                .SetColumns(row => row.IdempotencyKey == "adreward:topon:TX:1001")
                .Where(row => row.TransactionId == "TX:1001").ExecuteCommandAsync();
            GameFrameX.Core.SqlSugar.MainDatabaseInitializer.EnsureAdvertisementRewardKeys(database.MainDb);
            GameFrameX.Core.SqlSugar.MainDatabaseInitializer.EnsureAdvertisementRewardKeys(database.MainDb);
            var replay = await service.ReceiveTopOnAsync();
            Assert.True(replay.IsValid);
            Assert.Equal("adreward:6001:topon:TX:1001", replay.IdempotencyKey);
            Assert.Equal(1, handler.Count(DispatchPath));
        }
    }

    [Fact]
    public async Task Upgrade_RejectsMismatchedProviderAndRollsBack()
    {
        using (var database = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret" };
            var query = BuildTopOnQuery(option, "mismatch", PlayerId, null);
            SignTopOn(option, query);
            Assert.True((await CreateService(database, option, handler, query).ReceiveTopOnAsync()).IsValid);
            var db = database.MainDb;
            db.Ado.ExecuteCommand("ALTER TABLE game_advertisement_reward_entity DROP CONSTRAINT ck_own_game_advertisement_reward_entity_package_key");
            db.Ado.ExecuteCommand("UPDATE game_advertisement_reward_entity SET idempotency_key = 'adreward:admob:mismatch' WHERE transaction_id = 'mismatch'");
            db.Ado.BeginTran();
            try
            {
                var failure = Assert.ThrowsAny<Exception>(() => GameFrameX.Core.SqlSugar.MainDatabaseInitializer.EnsureAdvertisementRewardKeys(db));
                Assert.Contains("ck_own_game_advertisement_reward_entity_package_key", failure.ToString());
            }
            finally
            {
                db.Ado.RollbackTran();
            }
            Assert.Equal("adreward:admob:mismatch", db.Queryable<GameAdvertisementRewardEntity>().Single(row => row.TransactionId == "mismatch").IdempotencyKey);
        }
    }

    [Fact]
    public async Task TopOn_InvalidSignature_FailsClosed_NoLedger_NoDispatch()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret", };
            var query = BuildTopOnQuery(option, "TX-2002", PlayerId, null);
            SignTopOn(option, query);
            query["sign"] = "deadbeef";
            var service = CreateService(db, option, handler, query);

            var result = await service.ReceiveTopOnAsync();

            Assert.False(result.IsValid);
            Assert.Equal(601, result.Code);
            Assert.Equal(0, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Empty(rows);
        }
    }

    [Fact]
    public async Task TopOn_Replay_IsIdempotent_NoSecondDispatch()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret", };
            var query = BuildTopOnQuery(option, "TX-3003", PlayerId, null);
            SignTopOn(option, query);

            var first = await CreateService(db, option, handler, query).ReceiveTopOnAsync();
            var second = await CreateService(db, option, handler, query).ReceiveTopOnAsync();

            Assert.True(first.IsValid);
            Assert.True(second.IsValid);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, second.Status);
            Assert.Equal(1, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rows);
        }
    }

    [Fact]
    public async Task TopOn_SchemaDrivenTransactionParamRename_VerifiesAndDispatches()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            // schema 改名：交易参数从默认 trans_id 改为 tx_id（验签串字面量仍按 TopOn 协议固定）
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret", transactionIdParam = "tx_id", };
            var query = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["tx_id"] = "TX-4004",
                ["placement_id"] = "p-1",
                ["adsource_id"] = "a-1",
                ["reward_amount"] = "10",
                ["reward_name"] = "coin",
                ["user_id"] = PlayerId.ToString(),
                ["is_test"] = "0",
            };
            SignTopOn(option, query, "TX-4004");
            var service = CreateService(db, option, handler, query);

            var result = await service.ReceiveTopOnAsync();

            Assert.True(result.IsValid);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, result.Status);
            Assert.Equal("adreward:6001:topon:TX-4004", result.IdempotencyKey);
            Assert.Equal(1, handler.Count(DispatchPath));
        }
    }

    [Fact]
    public async Task AdMob_ValidSignature_Dispatches_And_WritesSuccessLedger()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var keyBytes = RandomNumberGenerator.GetBytes(32);
            var base64Key = Convert.ToBase64String(keyBytes);
            const string keyId = "12345";
            var option = new GoogleAdMobAdvertisementCallbackOption { verificationKeys = $"{keyId}={base64Key}", };
            var query = BuildAdMobQuery(option, "AD-5005", BuildAdMobCustomData(PlayerId, UserId), keyId);
            SignAdMob(keyBytes, option, query);
            var advertisementOptions = BuildAdvertisementOptions("GoogleAdMob", option, new Dictionary<string, string>(StringComparer.Ordinal) { [keyId] = base64Key, });
            var service = CreateService(db, advertisementOptions, handler, query);

            var result = await service.ReceiveAdMobAsync();

            Assert.True(result.IsValid, result.Message);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, result.Status);
            Assert.Equal("adreward:6001:admob:AD-5005", result.IdempotencyKey);
            Assert.Equal(1, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rows);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, rows[0].Status);
        }
    }

    [Fact]
    public async Task AdMob_InvalidSignature_FailsClosed_NoLedger()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var keyBytes = RandomNumberGenerator.GetBytes(32);
            var base64Key = Convert.ToBase64String(keyBytes);
            const string keyId = "12345";
            var option = new GoogleAdMobAdvertisementCallbackOption { verificationKeys = $"{keyId}={base64Key}", };
            var query = BuildAdMobQuery(option, "AD-6006", BuildAdMobCustomData(PlayerId, UserId), keyId);
            SignAdMob(keyBytes, option, query);
            query["signature"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            var advertisementOptions = BuildAdvertisementOptions("GoogleAdMob", option, new Dictionary<string, string>(StringComparer.Ordinal) { [keyId] = base64Key, });
            var service = CreateService(db, advertisementOptions, handler, query);

            var result = await service.ReceiveAdMobAsync();

            Assert.False(result.IsValid);
            Assert.Equal(601, result.Code);
            Assert.Equal(0, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Empty(rows);
        }
    }

    [Fact]
    public async Task UnityAds_ValidSignature_Dispatches_And_WritesSuccessLedger()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new UnityAdsAdvertisementCallbackOption { signingSecret = "unity-secret", };
            var query = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sid"] = PlayerId.ToString(),
                ["oid"] = "OID-7007",
            };
            query["hmac"] = SignUnityAds(option.signingSecret, query["sid"], query["oid"]);
            var service = CreateService(db, BuildAdvertisementOptions("UnityAds", option), handler, query);

            var result = await service.ReceiveUnityAdsAsync();

            Assert.True(result.IsValid, result.Message);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, result.Status);
            Assert.Equal("adreward:6001:unityads:OID-7007", result.IdempotencyKey);
            Assert.Equal(1, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rows);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, rows[0].Status);
        }
    }

    [Fact]
    public async Task UnityAds_InvalidSignature_FailsClosed_NoLedger()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new UnityAdsAdvertisementCallbackOption { signingSecret = "unity-secret", };
            var query = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sid"] = PlayerId.ToString(),
                ["oid"] = "OID-8008",
                ["hmac"] = "deadbeef",
            };
            var service = CreateService(db, BuildAdvertisementOptions("UnityAds", option), handler, query);

            var result = await service.ReceiveUnityAdsAsync();

            Assert.False(result.IsValid);
            Assert.Equal(601, result.Code);
            Assert.Equal(0, handler.Count(DispatchPath));
            var rows = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Empty(rows);
        }
    }

    [Fact]
    public async Task TopOn_DispatchFailure_MarksFailed_Then_Retry_MarksSuccess_ReusingLedgerRow()
    {
        using (var db = CreateDb())
        {
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "topon-secret", };
            var query = BuildTopOnQuery(option, "TX-9009", PlayerId, null);
            SignTopOn(option, query);

            // 第一次：dispatch 路径未注册 → 游戏服返回 NotFound → Failed
            var first = await CreateService(db, option, handler, query).ReceiveTopOnAsync();
            Assert.False(first.IsValid);
            Assert.Equal(AdvertisementRewardStatusEnum.Failed, first.Status);
            Assert.NotNull(first.Message);
            var rowsAfterFirst = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rowsAfterFirst);
            Assert.Equal(AdvertisementRewardStatusEnum.Failed, rowsAfterFirst[0].Status);
            var firstLedgerId = rowsAfterFirst[0].Id;

            // 第二次：注册 dispatch 路径 → 同 IdempotencyKey 复用同一行 → Success
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var second = await CreateService(db, option, handler, query).ReceiveTopOnAsync();
            Assert.True(second.IsValid);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, second.Status);
            var rowsAfterSecond = await db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToListAsync();
            Assert.Single(rowsAfterSecond);
            Assert.Equal(firstLedgerId, rowsAfterSecond[0].Id);
            Assert.Equal(AdvertisementRewardStatusEnum.Success, rowsAfterSecond[0].Status);
            Assert.Null(rowsAfterSecond[0].FailureReason);
        }
    }

    [Fact]
    public async Task TopOn_SignedForeignPlayer_IsRejectedBeforeLedger_AndSameTransactionIsIndependentPerPackage()
    {
        using (var db = CreateDb())
        {
            const long otherApplication = 8_000_000_002;
            db.SeedApplication(otherApplication, "ad-other");
            db.SeedAreaClassify(9002, otherApplication);
            db.SeedArea(8002, 9002);
            db.SeedPlayer(7101, UserId, 8002);
            db.SeedPackage(6002, "ad.other", otherApplication);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "isolated-ad-secret", };
            var foreign = BuildTopOnQuery(option, "SAME-TX", 7101, null);
            SignTopOn(option, foreign);
            var rejected = await CreateService(db, option, handler, foreign).ReceiveTopOnAsync();
            Assert.False(rejected.IsValid);
            Assert.Empty(db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToList());
            Assert.Empty(handler.RequestPaths);
            var own = BuildTopOnQuery(option, "SAME-TX", PlayerId, null);
            SignTopOn(option, own);
            Assert.True((await CreateService(db, option, handler, own).ReceiveTopOnAsync()).IsValid);
            Assert.True((await CreateService(db, BuildAdvertisementOptions("TopOn", option, packageId: 6002), handler, foreign, 6002).ReceiveTopOnAsync()).IsValid);
            Assert.True((await CreateService(db, option, handler, own).ReceiveTopOnAsync()).IsValid);
            Assert.Equal(2, handler.Count(DispatchPath));
            var rows = db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToList();
            Assert.Equal(2, rows.Count);
            Assert.Contains(rows, x => x.PackageId == 6001 && x.AreaId == AreaId && x.PlayerId == PlayerId.ToString());
            Assert.Contains(rows, x => x.PackageId == 6002 && x.AreaId == 8002 && x.PlayerId == "7101");
        }
    }

    [Fact]
    public async Task TopOn_ReplayWithDifferentPlayer_IsRejectedWithoutSecondDispatch()
    {
        using (var db = CreateDb())
        {
            db.SeedPlayer(7102, UserId, AreaId);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var option = new TopOnAdvertisementCallbackOption { signingSecret = "isolated-ad-secret", };
            var query = BuildTopOnQuery(option, "BOUND-TX", PlayerId, null);
            SignTopOn(option, query);
            Assert.True((await CreateService(db, option, handler, query).ReceiveTopOnAsync()).IsValid);
            query[option.userIdParam] = "7102";
            Assert.False((await CreateService(db, option, handler, query).ReceiveTopOnAsync()).IsValid);
            Assert.Equal(1, handler.Count(DispatchPath));
            Assert.Equal(PlayerId.ToString(), db.MainDb.Queryable<GameAdvertisementRewardEntity>().Single().PlayerId);
        }
    }

    [Fact]
    public async Task Pangle_VerifiesPackageKey_AndDoesNotReadAnotherPackagesTransaction()
    {
        using (var db = CreateDb())
        {
            db.InitBusinessTables(typeof(GamePlayerAdvertisementEntity));
            db.SeedApplication(8_000_000_002, "pangle-other");
            db.SeedAreaClassify(9002, 8_000_000_002);
            db.SeedArea(8002, 9002);
            db.SeedPlayer(7101, UserId, 8002);
            db.SeedPackage(6002, "pangle.other", 8_000_000_002);
            db.MainDb.Insertable(new GamePlayerAdvertisementEntity { PackageId = 6002, AreaId = 8002, PlayerId = "7101", UserId = UserId, TransId = "PANGLE-TX", IsSendSuccess = true }).ExecuteCommand();
            var options = new AdvertisementCallbackOptions { PackageId = 6001, Provider = "Pangle", PangleSecurityKey = "pangle-unit-key", ConfigJson = "{}" };
            var query = new Dictionary<string, string> { ["TransId"] = "PANGLE-TX", ["Sign"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("pangle-unit-key:PANGLE-TX"))).ToLowerInvariant() };
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            var factory = new AdvertisementCallbackFactory(new IAdvertisementCallbackHandler[] { new PangleAdvertisementCallbackHandler(db.Repository<GamePlayerEntity>()) });
            var controller = CreateAdvertisementController(db, options, query, handler, factory);
            var input = new AdvertisementPangleGlobalGameRequest { TransId = "PANGLE-TX", Sign = query["Sign"], Extra = "" };
            Assert.True(ClientApiResultReader.Read(await controller.PangleGlobalNotify(input)).GetProperty("isValid").GetBoolean());
            controller.Request.QueryString = QueryString.Create(new Dictionary<string, string?> { ["TransId"] = "PANGLE-TX", ["Sign"] = "wrong-package-key" });
            Assert.False(ClientApiResultReader.Read(await controller.PangleGlobalNotify(input)).GetProperty("isValid").GetBoolean());
            Assert.Single(db.MainDb.Queryable<GamePlayerAdvertisementEntity>().ToList());
            Assert.Empty(db.MainDb.Queryable<GameAdvertisementRewardEntity>().ToList());
            Assert.Empty(handler.RequestPaths);
        }
    }

    [Fact]
    public async Task AdMob_Controller_RecordsVerifiedPlayerFactOnce_AndRejectsWrongUser()
    {
        using (var db = CreateDb())
        {
            db.InitBusinessTables(typeof(GamePlayerAdvertisementEntity));
            var key = Encoding.UTF8.GetBytes("isolated-admob-signing-material");
            var option = new GoogleAdMobAdvertisementCallbackOption { verificationKeys = "test-key=" + Convert.ToBase64String(key) };
            var options = BuildAdvertisementOptions("GoogleAdMob", option, new Dictionary<string, string> { ["test-key"] = Convert.ToBase64String(key) });
            var customData = BuildAdMobCustomData(PlayerId, UserId);
            var query = BuildAdMobQuery(option, "ADMOB-FACT-TX", customData, "test-key");
            SignAdMob(key, option, query);
            var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
            handler.SetJson(DispatchPath, HttpJsonResultData<string>.Success(JsonHelper.Serialize(new GameAdWebHookController.PlayerSendAdvertisementItemResponse())).ToString());
            var factory = new AdvertisementCallbackFactory(new IAdvertisementCallbackHandler[] { new AdMobAdvertisementCallbackHandler(db.Repository<GamePlayerEntity>()) });
            var controller = CreateAdvertisementController(db, options, query, handler, factory);
            var input = new AdMobCallbackRequest { CustomData = customData, TransactionId = "ADMOB-FACT-TX" };
            var first = ClientApiResultReader.Read(await controller.AdMobNotify(input));
            Assert.True(first.GetProperty("isValid").GetBoolean(), first.ToString());
            Assert.True(ClientApiResultReader.Read(await controller.AdMobNotify(input)).GetProperty("isValid").GetBoolean());
            var fact = Assert.Single(db.MainDb.Queryable<GamePlayerAdvertisementEntity>().ToList());
            Assert.Equal(6001, fact.PackageId);
            Assert.Equal(AreaId, fact.AreaId);
            Assert.Equal(PlayerId.ToString(), fact.PlayerId);
            Assert.Equal(UserId, fact.UserId);
            query[option.customDataParam] = BuildAdMobCustomData(PlayerId, UserId + 1);
            SignAdMob(key, option, query);
            controller.Request.QueryString = QueryString.Create(query.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value)));
            Assert.False(ClientApiResultReader.Read(await controller.AdMobNotify(input)).GetProperty("isValid").GetBoolean());
            Assert.Single(db.MainDb.Queryable<GamePlayerAdvertisementEntity>().ToList());
            Assert.Equal(1, handler.Count(DispatchPath));
        }
    }

    private static GameAdWebHookController CreateAdvertisementController(ClientApiTestDb db, AdvertisementCallbackOptions options, Dictionary<string, string> query, ClientApiRecordingHttpHandler handler, IAdvertisementCallbackFactory factory)
    {
        var context = db.CreateHttpContext(options.PackageId);
        context.Request.QueryString = QueryString.Create(query.Select(x => new KeyValuePair<string, string?>(x.Key, x.Value)));
        var provider = new FakeAdvertisementOptionsProvider(options);
        var service = new GameAdvertisementRewardService(provider, db.Repository<GameAdvertisementRewardEntity>(), db.Repository<GameAreaEntity>(), new HttpClient(handler), new HttpContextAccessor { HttpContext = context }, factory);
        return new GameAdWebHookController(db.Repository<GamePlayerAdvertisementEntity>(), db.Repository<GamePlayerEntity>(), provider, service, factory)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
        };
    }

    private static ClientApiTestDb CreateDb()
    {
        var db = new ClientApiTestDb();
        db.InitBusinessTables(typeof(GameAdvertisementRewardEntity), typeof(GamePlayerEntity), typeof(GameAreaEntity));
        db.SeedAreaClassify(ClassifyId);
        db.SeedArea(AreaId, ClassifyId);
        db.SeedPlayer(PlayerId, UserId, AreaId);
        db.SeedPackage(6001, "ad.test");
        return db;
    }

    private static GameAdvertisementRewardService CreateService(ClientApiTestDb db, TopOnAdvertisementCallbackOption option, ClientApiRecordingHttpHandler handler, Dictionary<string, string> query)
    {
        return CreateService(db, BuildAdvertisementOptions("TopOn", option), handler, query);
    }

    private static GameAdvertisementRewardService CreateService(ClientApiTestDb db, AdvertisementCallbackOptions advertisementOptions, ClientApiRecordingHttpHandler handler, Dictionary<string, string> query, long packageId = 6001)
    {
        Assert.Equal(packageId, advertisementOptions.PackageId);
        var httpContext = db.CreateHttpContext(packageId);
#pragma warning disable CS8620 // 测试输入 Dictionary<string,string> 与 QueryString.Create 期望的 string? 仅可空性差异，运行时等价
        httpContext.Request.QueryString = QueryString.Create(query);
#pragma warning restore CS8620
        var accessor = new HttpContextAccessor { HttpContext = httpContext, };
        var optionsProvider = new FakeAdvertisementOptionsProvider(advertisementOptions);
        var playerRepository = db.Repository<GamePlayerEntity>();
        var factory = new AdvertisementCallbackFactory(new IAdvertisementCallbackHandler[]
        {
            new TopOnAdvertisementCallbackHandler(playerRepository),
            new AdMobAdvertisementCallbackHandler(playerRepository),
            new UnityAdsAdvertisementCallbackHandler(playerRepository),
        });
        return new GameAdvertisementRewardService(
            optionsProvider,
            db.Repository<GameAdvertisementRewardEntity>(),
            db.Repository<GameAreaEntity>(),
            new HttpClient(handler, false),
            accessor,
            factory);
    }

    private static AdvertisementCallbackOptions BuildAdvertisementOptions(string provider, IAdvertisementCallbackOptionSetting option, IReadOnlyDictionary<string, string>? adMobKeys = null, long packageId = 6001)
    {
        return new AdvertisementCallbackOptions
        {
            Provider = provider,
            PackageId = packageId,
            ConfigJson = JsonHelper.Serialize(option),
            AdMobKeys = adMobKeys ?? new Dictionary<string, string>(StringComparer.Ordinal),
        };
    }

    private static Dictionary<string, string> BuildTopOnQuery(TopOnAdvertisementCallbackOption option, string transId, long playerId, string? signOverride)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [option.transactionIdParam] = transId,
            [option.placementIdParam] = "p-1",
            [option.adsourceIdParam] = "a-1",
            [option.rewardAmountParam] = "10",
            [option.rewardNameParam] = "coin",
            [option.userIdParam] = playerId.ToString(),
            ["is_test"] = "0",
            [option.signParam] = signOverride ?? string.Empty,
        };
        return query;
    }

    private static Dictionary<string, string> BuildAdMobQuery(GoogleAdMobAdvertisementCallbackOption option, string transactionId, string customData, string keyId)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [option.transactionIdParam] = transactionId,
            [option.adUnitParam] = "ca-app-pub-1",
            [option.rewardItemParam] = "coin",
            [option.rewardAmountParam] = "10",
            [option.customDataParam] = customData,
            [option.keyIdParam] = keyId,
            [option.signatureParam] = string.Empty,
        };
    }

    private static string BuildAdMobCustomData(long playerId, long userId)
    {
        return JsonHelper.Serialize(new AdMobCallbackCustomDataRequest
        {
            PlayerId = playerId.ToString(),
            UserId = userId.ToString(),
            IsSandbox = "false",
        });
    }

    /// <summary>
    /// TopOn 签名：MD5(trans_id=..&placement_id=..&adsource_id=..&reward_amount=..&reward_name=..&sec_key=..) 小写 hex。
    /// 签名串字面量按 TopOn 协议固定；参数值来自 <paramref name="query"/>（schema 取值后回填）。
    /// </summary>
    private static void SignTopOn(TopOnAdvertisementCallbackOption option, Dictionary<string, string> query, string? transactionId = null)
    {
        var tx = transactionId ?? query[option.transactionIdParam];
        var raw = "trans_id=" + tx +
                  "&placement_id=" + query[option.placementIdParam] +
                  "&adsource_id=" + query[option.adsourceIdParam] +
                  "&reward_amount=" + query[option.rewardAmountParam] +
                  "&reward_name=" + query[option.rewardNameParam] +
                  "&sec_key=" + option.signingSecret;
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(raw));
        query[option.signParam] = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
    }

    /// <summary>
    /// AdMob 签名：HMAC-SHA256(base64key, "k1=v1&k2=v2..."（剔除 signature/key_id，按 key 字典序）) base64。
    /// </summary>
    private static void SignAdMob(byte[] keyBytes, GoogleAdMobAdvertisementCallbackOption option, Dictionary<string, string> query)
    {
        var stringToSign = string.Join("&", query
                                            .Where(p => p.Key != option.signatureParam && p.Key != option.keyIdParam)
                                            .OrderBy(p => p.Key, StringComparer.Ordinal)
                                            .Select(p => p.Key + "=" + p.Value));
        var expected = CanonicalRequestBuilder.HmacSha256(keyBytes, stringToSign);
        query[option.signatureParam] = Convert.ToBase64String(expected);
    }

    /// <summary>
    /// Unity Ads 签名：HMAC-SHA256(secret, "sid,oid") 小写 hex。
    /// </summary>
    private static string SignUnityAds(string secret, string sid, string oid)
    {
        var raw = sid + "," + oid;
        var expected = CanonicalRequestBuilder.HmacSha256(Encoding.UTF8.GetBytes(secret), raw);
        return BitConverter.ToString(expected).Replace("-", string.Empty).ToLowerInvariant();
    }

    /// <summary>
    /// 仅广告回调配置可注入的 <see cref="IClientApiOptionsProvider"/> 桩。
    /// </summary>
    private sealed class FakeAdvertisementOptionsProvider : IClientApiOptionsProvider
    {
        private readonly AdvertisementCallbackOptions _adOptions;

        public FakeAdvertisementOptionsProvider(AdvertisementCallbackOptions advertisementOptions)
        {
            _adOptions = advertisementOptions;
        }

        public Task<EmailOptions> GetEmailOptionsAsync()
        {
#pragma warning disable CS8625 // 测试桩：本场景只测广告回调，邮件策略返回 null 表示未配置
            return Task.FromResult<EmailOptions>(null);
#pragma warning restore CS8625
        }

        public Task<AdvertisementCallbackOptions> GetAdvertisementCallbackOptionsAsync()
        {
            return Task.FromResult(_adOptions);
        }

        public Task<ClientApiTokenPolicyOptions> GetTokenPolicyAsync()
        {
#pragma warning disable CS8625 // 测试桩：本场景只测广告回调，Token 策略返回 null 表示未配置
            return Task.FromResult<ClientApiTokenPolicyOptions>(null);
#pragma warning restore CS8625
        }

        public Task<GameLoginTicketPolicyOptions> GetGameLoginTicketPolicyAsync()
        {
            return Task.FromResult(new GameLoginTicketPolicyOptions());
        }

        public Task<OrderPolicyOptions> GetOrderPolicyAsync()
        {
            return Task.FromResult(new OrderPolicyOptions());
        }

        public Task<AreaPolicyOptions> GetAreaPolicyAsync()
        {
            return Task.FromResult(new AreaPolicyOptions());
        }
    }
}
