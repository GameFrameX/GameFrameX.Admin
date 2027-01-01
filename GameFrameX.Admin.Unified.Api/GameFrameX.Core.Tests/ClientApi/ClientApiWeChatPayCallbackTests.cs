using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Core.Tests.HttpTesting;
// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
//
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
//
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！
using System.Collections.Concurrent;
using System.Reflection;
using SKIT.FlurlHttpClient.Wechat.TenpayV3;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Google.Option;
using GameFrameX.Payment.Wechat;
using SKIT.FlurlHttpClient.Wechat.TenpayV3.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using GameFrameX.Core.Tests.SqlSugar;
using Microsoft.AspNetCore.Mvc;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 微信支付回调信任链测试：验签（平台证书）→ 资源解密（APIv3 密钥）→ 金额校验 → 原子认领 → 幂等发货 → 微信规范应答。
/// 与支付宝回调用例同构（ClientApiPaymentCallbackEndpointTests）。
/// </summary>
public sealed class ClientApiWeChatPayCallbackTests
{
    /// <summary>
    /// 固定商户配置签名（商户号|应用ID|证书序列号）：四个用例共享同一 WechatTenpayClientFactory 缓存实例，
    /// 平台证书只在首个用例注册一次，后续用例复用（模拟生产常驻进程行为）
    /// </summary>
    private const string TestMerchantId = "1900000109";

    private const string WechatApplicationId = "wx4a4b5c6d7e8f9012";
    private const string TestMerchantCertSerial = "C108-WECHAT-MERCHANT-SERIAL";
    private const string TestTransactionId = "4200001234567890123456789012";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SameMerchant_MultipleRotations_OnlyDecryptableVersionCanShip(bool includeOriginal)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var handler = CallbackGameServerHandler.Create();
                var current = material.CreateOptionSetting(new string('a', 32));
                var previous = material.CreateOptionSetting(new string('b', 32));
                var oldest = material.CreateOptionSetting(includeOriginal ? null : new string('c', 32));
                var controller = CreateController(db, handler, current, previous, oldest);
                AttachWechatCallback(controller, db, material.BuildSuccessNotification(7101, 650));
                var result = Assert.IsType<ContentResult>(await controller.NotifyWeChatPay());
                Assert.Equal(includeOriginal ? 200 : 500, result.StatusCode);
                Assert.Equal(includeOriginal ? GamePlayerOrderStatusEnum.Shipped : GamePlayerOrderStatusEnum.Unpaid,
                    db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                Assert.Equal(includeOriginal ? 1 : 0, handler.Count("/game/api/req_player_send_item"));
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("7102")]
    [InlineData("07101")]
    [InlineData("pay7101")]
    [InlineData("pay_7101")]
    [InlineData("7101&env=sandbox")]
    public async Task PaymentPassthrough_SignedInvalidAttachment_CannotShip(string attachment)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
                var controller = CreateController(db, handler, material.CreateOptionSetting());
                AttachWechatCallback(controller, db, material.BuildSuccessNotification(7101, 650, attachment));
                Assert.Equal(500, Assert.IsType<ContentResult>(await controller.NotifyWeChatPay()).StatusCode);
                Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                Assert.Empty(db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToList());
                Assert.Empty(handler.RequestPaths);
            }
        }
    }

    [Fact]
    public async Task SameMerchant_OldSignatureCannotRescueFailedCurrentSignature()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var current = WechatPayCallbackTestMaterial.Create())
            {
                using (var previous = WechatPayCallbackTestMaterial.Create())
                {
                    var handler = ClientApiRecordingHttpHandler.WithGameServerDefaults();
                    var controller = CreateController(db, handler, current.CreateOptionSetting(), previous.CreateOptionSetting());
                    AttachWechatCallback(controller, db, previous.BuildSuccessNotification(7101, 650));
                    var response = Assert.IsType<ContentResult>(await controller.NotifyWeChatPay());
                    Assert.Equal(500, response.StatusCode);
                    Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                    Assert.Empty(handler.RequestPaths);
                }
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GamePlayerOrder_NotifyWeChatPay_OwnPackageShips_ForeignPackageRejected(bool foreignPackage)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var setting = material.CreateOptionSetting();
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, setting);
                AttachWechatCallback(controller, db, material.BuildSuccessNotification(7101, 650));
                if (foreignPackage)
                {
                    CommerceTestContext.UseForeignPackage(controller, db);
                }

                var result = await controller.NotifyWeChatPay();

                var contentResult = Assert.IsType<ContentResult>(result);
                if (foreignPackage)
                {
                    Assert.Equal(500, contentResult.StatusCode);
                    Assert.Contains("\"code\":\"FAIL\"", contentResult.Content);
                    Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, db.MainDb.Queryable<GamePlayerOrderEntity>().Single().Status);
                    Assert.Empty(handler.RequestPaths);
                    return;
                }

                Assert.Equal(200, contentResult.StatusCode);
                Assert.Contains("\"code\":\"SUCCESS\"", contentResult.Content);
                var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7101);
                var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
                Assert.Equal(GamePlayerOrderStatusEnum.Shipped, order.Status);
                Assert.Equal(TestTransactionId, order.ProviderTransactionId);
                Assert.Equal(650, player.AllRecharge);
                Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
            }
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyWeChatPay_RejectsInvalidSignature()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var setting = material.CreateOptionSetting();
                var notification = material.BuildSuccessNotification(7101, 650);
                using (var wrongRsa = RSA.Create(2048))
                {
                    notification = notification with { Signature = material.SignWith(wrongRsa, notification.Timestamp, notification.Nonce, notification.Body) };
                    var controller = CreateController(db, ClientApiRecordingHttpHandler.WithGameServerDefaults(), setting);
                    AttachWechatCallback(controller, db, notification);

                    var result = await controller.NotifyWeChatPay();

                    var contentResult = Assert.IsType<ContentResult>(result);
                    Assert.Equal(500, contentResult.StatusCode);
                    Assert.Contains("\"code\":\"FAIL\"", contentResult.Content);
                    var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7101);
                    Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
                }
            }
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyWeChatPay_RejectsMismatchedAmount()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var setting = material.CreateOptionSetting();
                // 回调金额 100 分 ≠ 订单 650 分：伪造金额必须被拒
                var controller = CreateController(db, ClientApiRecordingHttpHandler.WithGameServerDefaults(), setting);
                AttachWechatCallback(controller, db, material.BuildSuccessNotification(7101, 100));

                var result = await controller.NotifyWeChatPay();

                var contentResult = Assert.IsType<ContentResult>(result);
                Assert.Equal(500, contentResult.StatusCode);
                Assert.Contains("\"code\":\"FAIL\"", contentResult.Content);
                var order = await db.MainDb.Queryable<GamePlayerOrderEntity>().FirstAsync(u => u.Id == 7101);
                Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, order.Status);
            }
        }
    }

    [Fact]
    public async Task GamePlayerOrder_NotifyWeChatPay_RepeatedNotificationShipsOnce()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            SeedOrderGraph(db, 7101);
            using (var material = WechatPayCallbackTestMaterial.Create())
            {
                var setting = material.CreateOptionSetting();
                var handler = CallbackGameServerHandler.Create();
                var controller = CreateController(db, handler, setting);
                var notification = material.BuildSuccessNotification(7101, 650);

                AttachWechatCallback(controller, db, notification);
                var first = await controller.NotifyWeChatPay();
                AttachWechatCallback(controller, db, notification);
                var second = await controller.NotifyWeChatPay();

                // 微信重试通知：两次均 200 SUCCESS（避免继续重试），但发货与累充恰一次（ShipAsync 幂等 + 状态前置守卫）
                Assert.Contains("\"code\":\"SUCCESS\"", Assert.IsType<ContentResult>(first).Content);
                Assert.Contains("\"code\":\"SUCCESS\"", Assert.IsType<ContentResult>(second).Content);
                var player = await db.MainDb.Queryable<GamePlayerEntity>().FirstAsync(u => u.Id == 3001);
                Assert.Equal(650, player.AllRecharge);
                Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
            }
        }
    }

    [SkippableFact]
    public async Task RepeatedSignedCallback_PostgresAndLoopbackCommitOnePurchase()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            using (var db = new ClientApiTestDb(database))
            {
                const long orderId = 7101;
                SeedOrderGraph(db, orderId);
                var requests = new List<string>();
                var grants = new HashSet<string>();
                var builder = WebApplication.CreateBuilder();
                builder.WebHost.UseUrls("http://127.0.0.1:0");
                // 游戏服对端按发货线协议应答：统一信封的 data 字符串内是终局已发放回执，回显请求的订单公开单号与意图键。
                await using (var receiver = IsolatedControllerHost<PlayerDeliveryTestController>.Build<RequestDelegate>(builder, async (HttpContext http) =>
                             {
                                 using (var payload = await JsonDocument.ParseAsync(http.Request.Body))
                                 {
                                     var fields = payload.RootElement.EnumerateObject().ToDictionary(field => field.Name, field => field.Value, StringComparer.OrdinalIgnoreCase);
                                     var wireOrderId = fields["OrderId"].GetString()!;
                                     Assert.Equal($"provider-{orderId}", wireOrderId);
                                     var key = fields["IdempotencyKey"].GetString()!;
                                     requests.Add(key);
                                     grants.Add(key);
                                     var receipt = JsonSerializer.Serialize(new
                                     {
                                         granted = true,
                                         final = true,
                                         receiptId = Guid.NewGuid().ToString("D"),
                                         committedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                                         orderId = wireOrderId,
                                         idempotencyKey = key,
                                         grantDigest = fields["GrantDigest"].GetString(),
                                         items = new Dictionary<int, long> { [1] = 1 }
                                     });
                                     await http.Response.WriteAsJsonAsync(new { code = 0, message = string.Empty, data = receipt });
                                 }
                             }))
                {
                    await receiver.StartAsync();
                    var url = receiver.Urls.Single();
                    await db.MainDb.Updateable<GameAreaEntity>().SetColumns(row => row.HttpManageUrl == url)
                        .Where(row => row.Id == 2001).ExecuteCommandAsync();
                    using (var material = WechatPayCallbackTestMaterial.Create())
                    {
                        using (var handler = new SocketsHttpHandler { UseProxy = false })
                        {
                            var controller = CreateController(db, handler, material.CreateOptionSetting());
                            var callback = material.BuildSuccessNotification(orderId, 650);
                            Assert.Empty(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
                            Assert.Equal(GamePlayerOrderStatusEnum.Unpaid, (await db.MainDb.Queryable<GamePlayerOrderEntity>().InSingleAsync(orderId)).Status);
                            Assert.Equal(0, (await db.MainDb.Queryable<GamePlayerEntity>().InSingleAsync(3001)).AllRecharge);
                            for (var attempt = 0; attempt < 2; attempt++)
                            {
                                AttachWechatCallback(controller, db, callback);
                                var result = Assert.IsType<ContentResult>(await controller.NotifyWeChatPay());
                                Assert.Equal(200, result.StatusCode);
                                Assert.Contains("\"code\":\"SUCCESS\"", result.Content);
                                var ledger = Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
                                Assert.Equal(GamePlayerOrderFulfillmentStatusEnum.Success, ledger.Status);
                                Assert.Equal(ledger.IdempotencyKey, Assert.Single(requests));
                                Assert.Equal(ledger.IdempotencyKey, Assert.Single(grants));
                                Assert.Equal(GamePlayerOrderStatusEnum.Shipped, (await db.MainDb.Queryable<GamePlayerOrderEntity>().InSingleAsync(orderId)).Status);
                                Assert.Equal(650, (await db.MainDb.Queryable<GamePlayerEntity>().InSingleAsync(3001)).AllRecharge);
                            }
                        }
                    }
                }
            }
        }
    }

    private static GamePlayerOrderController CreateController(
        ClientApiTestDb db,
        HttpMessageHandler handler,
        WechatPayOptionSetting setting, params WechatPayOptionSetting[] previous)
    {
        db.InitBusinessTables(typeof(GameAreaEntity), typeof(GamePlayerEntity), typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderFulfillmentEntity), typeof(GamePlayerOrderChannelTransactionEntity));
#pragma warning disable CS8625 // 测试桩：微信回调链路不使用 Google 验证服务，传 null 与其它渠道回调用例一致
        // 回调内联发货与后台循环共用同一套账本与投递器；游戏服应答由同一个 HTTP 处理器提供。
        var intents = new GamePlayerOrderFulfillmentIntentService(db.MainDb, TimeProvider.System);
        var dispatcher = new GamePlayerOrderFulfillmentDispatcher(db.MainDb, new FulfillmentClient(new ClientApiTestHttpClientFactory(handler), FulfillmentTestOptions.Signed), new FulfillmentOptions(), TimeProvider.System, intents);
        return new GamePlayerOrderController(
            db.Repository<GamePlayerOrderEntity>(),
            db.Repository<GamePlayerEntity>(),
            new HttpClient(handler, false),
            dispatcher,
            new GamePlayerOrderRefundService(db.MainDb, intents, dispatcher, TimeProvider.System),
            new WechatCallbackPaymentFactory(setting, previous),
            new TestGooglePubSubPushAuthenticator(false),
            new TestGooglePlayPurchaseService(null),
            Array.Empty<IPurchasePaymentPayloadProvider>(), Microsoft.Extensions.Options.Options.Create(new GamePlayerOrderOptions()),
            TimeProvider.System, new ClientApiTestHttpClientFactory(handler), new GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame.DatabaseMiniGameOptions(db.MainDb),
            new GamePlayerOrderPaymentService(db.MainDb, TimeProvider.System));
#pragma warning restore CS8625
    }

    private static void SeedOrderGraph(ClientApiTestDb db, long orderId)
    {
        db.SeedAreaClassify(10);
        db.SeedArea(2001, 10);
        db.SeedPlayer(3001, 1001, 2001);
        db.SeedPackage(6001, "wechat.fixture");
        db.SeedOrder(orderId, 3001, 2001, "wechat", GamePlayerOrderStatusEnum.Unpaid, 650, "9001");
        db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(x => x.AccountId == "1001").Where(x => x.Id == orderId).ExecuteCommand();
    }

    private static void AttachWechatCallback(GamePlayerOrderController controller, ClientApiTestDb db, WechatPayCallbackNotification notification)
    {
        var context = db.CreateHttpContext(6001);
        context.Response.Body = new MemoryStream();
        var bytes = Encoding.UTF8.GetBytes(notification.Body);
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = bytes.Length;
        context.Request.ContentType = "application/json";
        context.Request.Headers["Wechatpay-Timestamp"] = notification.Timestamp;
        context.Request.Headers["Wechatpay-Nonce"] = notification.Nonce;
        context.Request.Headers["Wechatpay-Signature"] = notification.Signature;
        context.Request.Headers["Wechatpay-Serial"] = notification.SerialNumber;
        controller.ControllerContext = new ControllerContext { HttpContext = context };
    }

    /// <summary>
    /// 平台证书在客户端进入工厂缓存前预装；测试不触发微信证书下载或任何支付网络请求。
    /// 每例独立缓存键，释放时删除自己的客户端。
    /// </summary>
    private sealed class WechatPayCallbackTestMaterial : IDisposable
    {
        private const string ApiV3Secret = "0123456789abcdef0123456789abcdef"; // 32 字节 AES-256 密钥（微信 APIv3 密钥固定 32 字节）

        private readonly RSA _platformRsa;
        private readonly X509Certificate2 _platformCertificate;
        private readonly List<string> _cacheKeys = new();

        private static ConcurrentDictionary<string, WechatTenpayClient> ClientCache =>
            (ConcurrentDictionary<string, WechatTenpayClient>)typeof(WechatTenpayClientFactory)
                .GetField("ClientCache", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

        private WechatPayCallbackTestMaterial(RSA platformRsa, X509Certificate2 platformCertificate)
        {
            _platformRsa = platformRsa;
            _platformCertificate = platformCertificate;
        }

        public static WechatPayCallbackTestMaterial Create()
        {
            var now = DateTimeOffset.UtcNow;
            var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=C108 Wechat Pay Platform", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
            return new WechatPayCallbackTestMaterial(rsa, certificate);
        }

        /// <summary>
        /// 构造微信支付配置并把自签平台证书注册进工厂缓存客户端（Wechatpay-Signature 验签依赖）
        /// </summary>
        public WechatPayOptionSetting CreateOptionSetting(string? secret = null)
        {
            var setting = new WechatPayOptionSetting
            {
                WechatPayMerchantId = TestMerchantId,
                WechatPayAppId = WechatApplicationId,
                WechatPayApiV3Secret = secret ?? ApiV3Secret,
                WechatPayCertificateSerialNumber = TestMerchantCertSerial + Guid.NewGuid().ToString("N"),
                WechatPayCertificatePrivateKey = _platformRsa.ExportPkcs8PrivateKeyPem(),
                WechatPayNotifyUrl = "https://callback.example.test"
            };
            RegisterPlatformCertificate(setting);
            return setting;
        }

        private void RegisterPlatformCertificate(WechatPayOptionSetting setting)
        {
            var manager = new InMemoryCertificateManager();
            manager.AddEntry(new CertificateEntry("RSA", _platformCertificate.SerialNumber,
                _platformCertificate.ExportCertificatePem(), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)));
            var client = new WechatTenpayClient(new WechatTenpayClientOptions
            {
                MerchantId = setting.WechatPayMerchantId,
                MerchantV3Secret = setting.WechatPayApiV3Secret,
                MerchantCertificateSerialNumber = setting.WechatPayCertificateSerialNumber,
                MerchantCertificatePrivateKey = setting.WechatPayCertificatePrivateKey,
                PlatformCertificateManager = manager
            });
            var material = JsonSerializer.SerializeToUtf8Bytes(new[]
            {
                setting.WechatPayMerchantId,
                setting.WechatPayAppId, setting.WechatPayCertificateSerialNumber, setting.WechatPayApiV3Secret,
                setting.WechatPayCertificatePrivateKey
            });
            var cacheKey = Convert.ToHexString(SHA256.HashData(material));
            _cacheKeys.Add(cacheKey);
            ClientCache[cacheKey] = client;
        }

        public WechatPayCallbackNotification BuildSuccessNotification(long orderId, int totalFen, string? attachment = null)
        {
            var resourcePlain = JsonSerializer.Serialize(new
            {
                appid = WechatApplicationId,
                mchid = TestMerchantId,
                attach = attachment ?? orderId.ToString(),
                out_trade_no = orderId.ToString(),
                transaction_id = TestTransactionId,
                trade_state = "SUCCESS",
                trade_state_description = "支付成功",
                success_time = "2026-10-05T12:00:00+08:00",
                amount = new { total = totalFen, currency = "CNY", payer_total = totalFen, payer_currency = "CNY" }
            });
            var nonceBytes = RandomNumberGenerator.GetBytes(12);
            // 微信 resource.nonce 为 12 个可见 ASCII 字符（SDK 将其 UTF8 编码后须恰为 12 字节 GCM nonce），不能用 hex 编码
            var nonce = new string(nonceBytes.Select(b => (char)('a' + b % 26)).ToArray());
            nonceBytes = Encoding.UTF8.GetBytes(nonce);
            var associatedData = Encoding.UTF8.GetBytes("transaction");
            using (var aes = new AesGcm(Encoding.UTF8.GetBytes(ApiV3Secret), 16))
            {
                var plainBytes = Encoding.UTF8.GetBytes(resourcePlain);
                var cipherBytes = new byte[plainBytes.Length];
                var tagBytes = new byte[16];
                // 命名参数消歧义：.NET 8+ 新增 nonce 在前的同形重载，位置传参会误绑
                aes.Encrypt(plaintext: plainBytes, nonce: nonceBytes, ciphertext: cipherBytes, tag: tagBytes, associatedData: associatedData);
                var cipherText = Convert.ToBase64String(cipherBytes.Concat(tagBytes).ToArray());
                var body = JsonSerializer.Serialize(new
                {
                    id = "evt-c108-test",
                    create_time = "2026-10-05T12:00:00+08:00",
                    resource_type = "encrypt-resource",
                    event_type = "TRANSACTION.SUCCESS",
                    summary = "支付成功",
                    resource = new
                    {
                        original_type = "transaction",
                        algorithm = "AEAD_AES_256_GCM",
                        ciphertext = cipherText,
                        associated_data = "transaction",
                        nonce = nonce
                    }
                });
                var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                return new WechatPayCallbackNotification(
                    body,
                    timestamp,
                    nonce,
                    SignWith(_platformRsa, timestamp, nonce, body),
                    _platformCertificate.SerialNumber);
            }
        }

        /// <summary>
        /// 微信 v3 验签串：{timestamp}\n{nonce}\n{body}\n，RSA-SHA256(PKCS1) 后 Base64
        /// </summary>
        public string SignWith(RSA rsa, string timestamp, string nonce, string body)
        {
            var message = $"{timestamp}\n{nonce}\n{body}\n";
            return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(message), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        }

        public void Dispose()
        {
            foreach (var key in _cacheKeys)
            {
                if (ClientCache.TryRemove(key, out var client))
                {
                    client.Dispose();
                }
            }

            _platformCertificate.Dispose();
            _platformRsa.Dispose();
        }
    }

    private sealed record WechatPayCallbackNotification(string Body, string Timestamp, string Nonce, string Signature, string SerialNumber);

    private sealed class TestGooglePubSubPushAuthenticator : IGooglePubSubPushAuthenticator
    {
        private readonly bool _result;

        public TestGooglePubSubPushAuthenticator(bool result)
        {
            _result = result;
        }

        public Task<bool> ValidateAsync(string authorizationHeader, IReadOnlyCollection<GooglePaymentOptionSetting> settings)
        {
            return Task.FromResult(_result);
        }
    }

    private sealed class TestGooglePlayPurchaseService : IGooglePlayPurchaseService
    {
        private readonly GooglePlayPurchaseVerificationResponse _result;

        public TestGooglePlayPurchaseService(GooglePlayPurchaseVerificationResponse result)
        {
            _result = result;
        }

        public Task<GooglePlayPurchaseVerificationResponse> VerifyPurchaseAsync(IReadOnlyCollection<GooglePaymentOptionSetting> settings, string packageName, string productId, string purchaseToken)
        {
            return Task.FromResult(_result);
        }

        public Task<bool> AcknowledgePurchaseAsync(GooglePaymentOptionSetting setting, string packageName, string productId, string purchaseToken, string? developerPayload = null)
        {
            return Task.FromResult(true);
        }
    }

    private sealed class WechatCallbackPaymentFactory : IPaymentChannelFactory
    {
        private readonly WechatPayOptionSetting _setting;

        private readonly WechatPayOptionSetting[] _previous;

        public WechatCallbackPaymentFactory(WechatPayOptionSetting setting, WechatPayOptionSetting[] previous)
        {
            _setting = setting;
            _previous = previous;
        }

        public IPaymentChannelHandler GetHandler(string channelName)
        {
#pragma warning disable CS8603 // 测试桩：回调链路只消费 OptionSetting，不返回 Handler
            return null;
#pragma warning restore CS8603
        }

        public bool IsSupported(string channelName)
        {
            return string.Equals(channelName, "wechat", StringComparison.OrdinalIgnoreCase);
        }

        public IEnumerable<string> GetSupportedChannels()
        {
            return new[] { "wechat" };
        }

        public IPaymentOptionSetting GetOptionSetting(string channelName)
        {
            return _setting;
        }

        public IEnumerable<IPaymentOptionSetting> GetOptionSettings(string channelName)
        {
            if (!IsSupported(channelName))
            {
                return Array.Empty<IPaymentOptionSetting>();
            }

            return new[] { _setting }.Concat(_previous);
        }
    }

    [SkippableFact]
    public async Task SignedWechat_Postgres_ConcurrentReplayAfterPaidCrashCommitsOneGrant()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            using (var db = new ClientApiTestDb(database))
            {
                SeedOrderGraph(db, 7101);
                using (var material = WechatPayCallbackTestMaterial.Create())
                {
                    var setting = material.CreateOptionSetting();
                    var handler = CallbackGameServerHandler.Create();
                    var first = CreateController(db, handler, setting);
                    var notification = material.BuildSuccessNotification(7101, 650);
                    AttachWechatCallback(first, db, notification);
                    // 在支付条件更新已提交、发货意图已创建但尚未投递时中断该请求。
                    var interrupted = false;
                    var claimed = false;
                    db.MainDb.Aop.OnLogExecuting = (sql, _) =>
                    {
                        if (!interrupted && sql.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
                                         && sql.Contains("provider_transaction_id", StringComparison.OrdinalIgnoreCase))
                        {
                            claimed = true;
                        }

                        if (claimed && !interrupted && db.MainDb.Ado.Transaction == null)
                        {
                            interrupted = true;
                            throw new InvalidOperationException("模拟付款后中断");
                        }
                    };
                    var error = await Record.ExceptionAsync(() => first.NotifyWeChatPay());
                    db.MainDb.Aop.OnLogExecuting = null;
                    Assert.NotNull(error);
                    Assert.True(interrupted);
                    Assert.Equal(GamePlayerOrderStatusEnum.NotShipped, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync()).Status);
                    Assert.Empty(handler.RequestPaths);
                    Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
                    // SqlSugarScopeProvider 按 main 在异步上下文里取连接。每个请求在独立上下文内创建仓储，
                    // 等两端都已获取连接再同时放行，避免同一父上下文内后一仓储覆盖前一仓储。
                    var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var connections = new ConcurrentQueue<global::System.Data.IDbConnection>();

                    async Task<IActionResult> ReplayAsync()
                    {
                        using (var requestDatabase = new ClientApiTestDb(database))
                        {
                            var controller = CreateController(requestDatabase, handler, setting);
                            AttachWechatCallback(controller, requestDatabase, notification);
                            connections.Enqueue(requestDatabase.Repository<GamePlayerOrderEntity>().Context.Ado.Connection);
                            await ready.Task;
                            return await controller.NotifyWeChatPay();
                        }
                    }

                    // 顺序完成两个独立异步方法的同步建库检查，避免并发争抢启动锁。这里只放行实际回调。
                    var second = ReplayAsync();
                    var third = ReplayAsync();
                    ready.SetResult(true);
                    var responses = await Task.WhenAll(second, third);
                    Assert.NotSame(connections.First(), connections.Last());
                    Assert.All(responses, item => Assert.Equal(200, Assert.IsType<ContentResult>(item).StatusCode));
                    Assert.Equal(1, handler.Count("/game/api/req_player_send_item"));
                    Assert.Single(await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().ToListAsync());
                    Assert.Equal(650, (await db.MainDb.Queryable<GamePlayerEntity>().SingleAsync()).AllRecharge);
                }
            }
        }
    }
}