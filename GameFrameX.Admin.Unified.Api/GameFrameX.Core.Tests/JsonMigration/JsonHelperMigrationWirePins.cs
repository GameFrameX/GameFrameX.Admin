using GameFrameX.Core.Utility;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameFrameX.Application.Audit.Retention;
using GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig;
using GameFrameX.Application.ClientDelivery.FeatureSwitch;
using GameFrameX.Application.ClientDelivery.GameAppServerConfig;
using GameFrameX.Application.ClientDelivery.GameAppServerConfig.Dto;
using GameFrameX.Application.OwnershipMigration.Data;
using GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess;
using GameFrameX.Application.SeedData.Client;
using GameFrameX.Application.SeedData.Game;
using GameFrameX.Application.ServerCenter.GameAreaProvision;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;
using GameFrameX.Client.Api.GamePurchaseOrder.Fulfillment;
using GameFrameX.Client.Api.GamePurchaseOrder.Services;
using GameFrameX.Client.Api.GamePurchaseOrder.WeChatMiniGame;
using GameFrameX.Core.Logging;
using GameFrameX.Core.Middleware;
using GameFrameX.Core.Service.File;
using GameFrameX.Core.Service.PlatformCaptcha;
using GameFrameX.Core.Service.PlatformLogging;
using GameFrameX.Core.Service.PlatformPasswordPolicy;
using GameFrameX.Core.Service.PlatformRateLimit;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Email.TencentSes;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.Payment.Abstract;
using GameFrameX.Payment.Apple;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.Option;
using GameFrameX.Payment.WechatMiniGame;
using GameFrameX.Payment.Xsolla.Models;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Transaction;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace GameFrameX.Core.Tests.JsonMigration;

/// <summary>
/// C422 JsonHelper 等价迁移的字节固定采样：对签名输入、摘要输入、第三方线缆与落库 JSON 走一遍真实生产代码路径，
/// 把当前输出原样收集成「键 → 字符串」。期望值由改动前的旧代码实际输出抄录，钉在 <see cref="JsonHelperMigrationWirePinTests"/>；
/// 迁移前后两次采样必须逐字节相同。本类只采样不断言，测试自身对 System.Text.Json 的直接用法属于测试夹具，不在迁移范围。
/// </summary>
internal static class JsonHelperMigrationWirePins
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    public static async Task<IReadOnlyDictionary<string, string>> CaptureAsync()
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CaptureFulfillmentProtocol(values);
        CaptureCursorCodec(values);
        await CaptureWeChatMiniGameAsync(values);
        await CaptureAppleAsync(values);
        await CaptureXsollaAsync(values);
        CaptureTencentSes(values);
        CaptureServerParameters(values);
        CaptureOnlineProjection(values);
        CaptureDigestInputs(values);
        CapturePlatformConfig(values);
        CaptureSeedData(values);
        await CaptureMiddlewareRejectionsAsync(values);
        CaptureAuditAndConfigSnippets(values);
        CaptureInlineShapes(values);
        return values;
    }

    private static void CaptureFulfillmentProtocol(IDictionary<string, string> values)
    {
        var notification = new PurchaseOrderFulfillNotification
        {
            EventId = "evt-<b>&\"中文\"",
            ApplicationId = "1300000000001",
            AreaId = "9007199254740993",
            Env = "sandbox",
            AccountId = "account-中文",
            PlayerId = "3001",
            OrderId = "PO-<订单>&\"",
            FulfillmentKey = "fulfillment-key-1",
            Channel = "wechatminigame",
            ProductId = "100121",
            OfferKey = "offer_AdvancedBattlePass",
            ProductType = "battlepassPremium",
            AmountMinor = 12800,
            Currency = "CNY",
            CatalogVersion = "catalog-test-v1",
            CatalogDigest = "digest-中文",
            SeasonStartAt = 1700000000,
            SeasonEndAt = 1900000000,
            PaymentObservedAt = 1699999999,
            Selection = JsonSerializer.SerializeToElement(new SortedDictionary<string, string> { ["color"] = "红色", ["size"] = "L", }),
            GrantSpec = JsonSerializer.SerializeToElement(new { rewardType = "offerCurrency", currencyId = 2, currencyAmount = 60, }),
            GrantDigest = "grant-digest",
            PaidAt = 1699999998,
        };
        var payloadBytes = PurchaseOrderFulfillmentProtocol.Serialize(notification);
        values["fulfillment.notification"] = Encoding.UTF8.GetString(payloadBytes);
        values["fulfillment.wrapper"] = Encoding.UTF8.GetString(PurchaseOrderFulfillmentProtocol.Serialize(
            new Dictionary<string, string> { ["payload"] = Convert.ToBase64String(payloadBytes) }));
        values["fulfillment.receiptQuery"] = Encoding.UTF8.GetString(PurchaseOrderFulfillmentProtocol.Serialize(new PurchaseOrderReceiptQuery
        {
            ApplicationId = "1300000000001", AreaId = "2001", Env = "sandbox", OrderId = "PO-<订单>", FulfillmentKey = "fulfillment-key-1",
        }));

        var acknowledgement = PurchaseOrderFulfillmentProtocol.ReadAcknowledgement(
            "{\"schemaVersion\":1,\"code\":0,\"fulfillmentKey\":\"fk\",\"orderId\":\"PO-<b>&中文\",\"granted\":true,\"final\":true,\"receiptId\":\"r-1\",\"entitlementRevision\":\"rev-9007199254740993\",\"grantDigest\":\"d\",\"committedAt\":1700000000,\"message\":\"完成\"}");
        values["fulfillment.acknowledgement"] = string.Join("|", acknowledgement!.SchemaVersion.ToString(CultureInfo.InvariantCulture),
            acknowledgement.Code, acknowledgement.FulfillmentKey, acknowledgement.OrderId, acknowledgement.Granted, acknowledgement.Final,
            acknowledgement.ReceiptId, acknowledgement.EntitlementRevision, acknowledgement.GrantDigest,
            acknowledgement.CommittedAt.GetValueOrDefault().ToString(CultureInfo.InvariantCulture), acknowledgement.Message);
        var minimal = PurchaseOrderFulfillmentProtocol.ReadAcknowledgement("{\"orderId\":\"abc\"}")!;
        values["fulfillment.acknowledgementMinimal"] = string.Join("|", minimal.SchemaVersion.ToString(CultureInfo.InvariantCulture), minimal.Code,
            minimal.OrderId, minimal.Granted, minimal.ReceiptId, minimal.Message);
        values["fulfillment.acknowledgementNull"] = PurchaseOrderFulfillmentProtocol.ReadAcknowledgement("null") is null ? "null" : "not-null";
    }

    private static void CaptureCursorCodec(IDictionary<string, string> values)
    {
        var codec = new PurchaseOrderCursorCodec(new PurchaseOrderContractOptions { CursorSigningKeys = { PurchaseOrderTestContext.CursorKey } });
        var cursor = codec.Encode(9007199254740993, 7);
        values["cursor.encode"] = cursor;
        values["cursor.encode.zeroOffset"] = codec.Encode(1, 0);
        codec.TryDecode(cursor, out var snapshotId, out var offset);
        values["cursor.decode"] = snapshotId.ToString(CultureInfo.InvariantCulture) + "|" + offset.ToString(CultureInfo.InvariantCulture);
        values["cursor.payload"] = Encoding.UTF8.GetString(DecodeBase64Url(cursor[..cursor.LastIndexOf('.')]));
        values["cursor.decodeTampered"] = codec.TryDecode(cursor[..^1] + (cursor[^1] == 'A' ? "B" : "A"), out _, out _).ToString();
        values["cursor.decodeNullPayload"] = codec.TryDecode(SignCursorPayload("null"), out _, out _).ToString();
        values["cursor.decodeWhitespacePayload"] = codec.TryDecode(SignCursorPayload("  "), out _, out _).ToString();
        values["cursor.decodeEmptyPayload"] = codec.TryDecode(SignCursorPayload(string.Empty), out _, out _).ToString();
        values["cursor.decodeNotJsonPayload"] = codec.TryDecode(SignCursorPayload("{"), out _, out _).ToString();
    }

    private static string SignCursorPayload(string payloadText)
    {
        var payload = Encoding.UTF8.GetBytes(payloadText);
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(PurchaseOrderTestContext.CursorKey), payload);
        return Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_')
               + "." + Convert.ToBase64String(signature).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static byte[] DecodeBase64Url(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '='));
    }

    private static async Task CaptureWeChatMiniGameAsync(IDictionary<string, string> values)
    {
        var options = new WeChatMiniGameOptions
        {
            ApplicationId = 1300000000001,
            Environment = "sandbox",
            AppId = "wx-中文\"<b>&",
            AppSecret = "secret",
            OfferId = "offer-123",
            ZoneId = "1",
            AppKey = "app-key-<中文>",
            Platform = "android",
        };
        values["minigame.merchantScope"] = options.MerchantScope;
        var order = new PurchasePaymentOrder
        {
            Id = 9007199254740993, ApplicationId = 1300000000001, Environment = "sandbox", AccountId = "1001", Currency = "CNY",
            ProductId = "商品<1>&\"", PublicOrderId = "PO-中文\"<b>", AmountMinor = 600,
        };
        var buildSignData = typeof(WeChatMiniGamePaymentPayloadProvider).GetMethod("BuildSignData", PrivateStatic)!;
        values["minigame.signData"] = (string)buildSignData.Invoke(null, new object[] { options, order })!;

        var handler = new ClientApiRecordingHttpHandler();
        handler.SetJson("/cgi-bin/token", "{\"access_token\":\"offline\"}");
        handler.SetJson("/wxa/game/queryorderinfo", "{\"errcode\":0}");
        var client = new WeChatMiniGameHttpOrderQueryClient(new ClientApiTestHttpClientFactory(handler), "https://offline.invalid");
        var session = new WeChatMiniGameSession { OpenId = "openid-中文\"<", SessionKey = "session-key" };
        await client.QueryAsync(options, session, "PO-中文\"<b>", default);
        var body = handler.RequestBodies.Last();
        values["minigame.queryBody"] = Regex.Replace(body, "\"ts\":\\d+", "\"ts\":<ts>");
        var query = QueryHelpers.ParseQuery(new Uri(handler.RequestUris.Last()).Query);
        values["minigame.queryUri"] = Regex.Replace(handler.RequestUris.Last(), "(signature|pay_sig)=[^&]+", "$1=<mac>");
        values["minigame.querySignatureMatchesBody"] = (query["signature"].ToString() == LowerHex(session.SessionKey, body)).ToString();
        values["minigame.queryPaySignatureMatchesBody"] = (query["pay_sig"].ToString() == LowerHex(options.AppKey, "/wxa/game/queryorderinfo&" + body)).ToString();

        var deliveryFailure = typeof(GamePurchaseOrderWeChatMiniGameController).GetMethod("DeliveryFailure", PrivateStatic)!;
        values["minigame.deliveryFailure"] = ((ContentResult)deliveryFailure.Invoke(null, new object[] { "订单不存在<中文>\"'" })!).Content ?? string.Empty;
    }

    private static string LowerHex(string key, string value)
    {
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static async Task CaptureAppleAsync(IDictionary<string, string> values)
    {
        var handler = new ClientApiRecordingHttpHandler();
        // 旧代码用大小写敏感的 System.Text.Json 默认读响应：Apple 的 status 是蛇形小写，不会被绑定；
        // 这里在生产响应里额外放一个 PascalCase 的 Status 触发 21007 沙盒回退，覆盖两处响应解析。
        handler.SetJson("https://buy.itunes.apple.com/verifyReceipt",
            "{\"status\":21007,\"Status\":21007,\"environment\":\"Production\"}");
        handler.SetJson("https://sandbox.itunes.apple.com/verifyReceipt",
            "{\"status\":0,\"Status\":0,\"environment\":\"Sandbox\",\"Environment\":\"Sandbox\",\"receipt\":{\"bundle_id\":\"com.example.game\",\"BundleId\":\"com.example.bundle\",\"application_version\":\"1.0\",\"ApplicationVersion\":\"1.0\",\"receipt_creation_date_ms\":\"1790000000000\"},\"LatestReceiptInfo\":[{\"transaction_id\":\"tx-1\",\"TransactionId\":\"tx-Pascal\",\"original_transaction_id\":\"otx-1\",\"product_id\":\"sku-中文\",\"purchase_date_ms\":\"1790000000000\"}],\"unknown_field\":1}");
        var manager = new AppleReceiptVerificationManager(new ApplePaymentOptionSetting { ApplePaymentEnvironment = "production", ApplePaymentSharedSecret = "shared-中文\"<secret>", });
        var response = await manager.VerifyReceiptAsync("receipt-data-base64==", new HttpClient(handler, false));
        values["apple.verifyReceiptBody"] = handler.RequestBodies[0];
        values["apple.verifyReceiptBodySandbox"] = handler.RequestBodies[1];
        values["apple.verifyReceiptUris"] = string.Join("|", handler.RequestUris);
        values["apple.verifyReceiptParse"] = string.Join("|", response!.Status.ToString(CultureInfo.InvariantCulture), response.Environment,
            response.IsSandboxReceipt.ToString(), response.Receipt?.BundleId, response.Receipt?.ApplicationVersion,
            response.Receipt?.ReceiptCreationDate, response.Receipt?.ReceiptCreationDateMs, response.LatestReceiptInfo.Count.ToString(CultureInfo.InvariantCulture),
            response.LatestReceiptInfo[0].TransactionId, response.LatestReceiptInfo[0].OriginalTransactionId, response.LatestReceiptInfo[0].ProductId,
            response.LatestReceiptInfo[0].PurchaseDateMs, response.LatestReceiptInfo[0].ExpiresDateMs);
        var snakeCaseHandler = new ClientApiRecordingHttpHandler();
        snakeCaseHandler.SetJson("https://sandbox.itunes.apple.com/verifyReceipt",
            "{\"status\":21002,\"environment\":\"Sandbox\",\"receipt\":{\"bundle_id\":\"com.example.game\"}}");
        var snakeCaseResponse = await new AppleReceiptVerificationManager(new ApplePaymentOptionSetting
        {
            ApplePaymentEnvironment = "sandbox", ApplePaymentSharedSecret = "shared", ApplePaymentBundleId = "com.example.game",
        }).VerifyReceiptAsync("receipt-data-base64==", new HttpClient(snakeCaseHandler, false));
        values["apple.verifyReceiptSnakeCaseParse"] = string.Join("|", snakeCaseResponse!.Status.ToString(CultureInfo.InvariantCulture),
            snakeCaseResponse.Environment, snakeCaseResponse.Receipt?.BundleId, new AppleReceiptVerificationManager(new ApplePaymentOptionSetting()).IsVerificationSuccessful(snakeCaseResponse).ToString(),
            new AppleReceiptVerificationManager(new ApplePaymentOptionSetting { ApplePaymentBundleId = "com.example.game", }).ValidateBundleId(snakeCaseResponse).ToString());

        // 每次调用换一把新私钥：App Store Server API 客户端签发 Bearer 令牌时，同一私钥材料的第二次签发会命中
        // IdentityModel 的签名提供程序缓存并抛 ObjectDisposedException（既有缺陷，不属于本迁移范围，见报告“既有问题”），这里不与它耦合。
        var serverHandler = new ClientApiRecordingHttpHandler();
        serverHandler.SetJson("/inApps/v1/transactions/t-1", "{}");
        serverHandler.SetJson("/inApps/v1/lookup/o-1",
            "{\"Status\":\"VALID\",\"SignedTransactions\":[\"jws-a\",\"jws-b\"],\"Extra\":{\"ignored\":true}}");
        serverHandler.SetJson("/inApps/v1/history/t-1",
            "{\"revision\":\"rev-1\",\"hasMore\":true,\"bundleId\":\"com.example.game\",\"appAppleId\":9007199254740993,\"environment\":\"Sandbox\",\"signedTransactions\":[\"jws-1\"],\"EXTRA\":null}");
        using (var lookupKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            var lookupClient = new AppStoreServerApiClient(lookupKey.ExportPkcs8PrivateKeyPem(), "key-1", "issuer-1", "com.example.game", ApplePayEnvironment.Sandbox,
                new HttpClient(serverHandler, false));
            var lookup = await lookupClient.LookUpOrderId("o-1");
            values["appstore.orderLookup"] = string.Join("|", lookup.Status, string.Join(",", lookup.SignedTransactions ?? new List<string>()));
        }

        using (var historyKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            var historyClient = new AppStoreServerApiClient(historyKey.ExportPkcs8PrivateKeyPem(), "key-1", "issuer-1", "com.example.game", ApplePayEnvironment.Sandbox,
                new HttpClient(serverHandler, false));
            var history = await historyClient.GetTransactionHistory("t-1", "rev", new TransactionHistoryRequest());
            values["appstore.history"] = string.Join("|", history.Revision, history.HasMore, history.BundleId,
                history.AppAppleId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture), history.Environment, string.Join(",", history.SignedTransactions));
        }

        values["appstore.uris"] = string.Join("|", serverHandler.RequestUris.Select(uri => new Uri(uri).AbsolutePath));
    }

    private static async Task CaptureXsollaAsync(IDictionary<string, string> values)
    {
        const string transactionJson = "{\"transaction_id\":123456789012345,\"external_id\":\"PO-外部\\\"<b>\",\"user\":{\"id\":\"3001\",\"name\":\"玩家<名字>\"},\"status\":\"done\",\"amount\":{\"amount\":12.34,\"currency\":\"CNY\"},\"purchase\":{\"items\":[{\"sku\":\"sku-中文\",\"name\":\"金币\"}]},\"created_at\":\"2026-12-19T10:00:00+08:00\",\"updated_at\":\"2026-12-19T02:00:00Z\",\"is_sandbox\":true,\"unknown_field\":{\"x\":1}}";
        var handler = new ClientApiRecordingHttpHandler();
        handler.SetJson("https://api.xsolla.com/v2/project/7/transactions/123456789012345", transactionJson);
        handler.SetJson("/v2/project/7/transactions",
            "{\"transactions\":[" + transactionJson.Replace("\"external_id\"", "\"External_Id\"") + ",{\"transaction_id\":2}],\"total_count\":2}");
        var setting = new XsollaPayOptionSetting { XsollaPaymentMerchantId = 1, XsollaPaymentProjectId = 7, XsollaPaymentApiKey = "key", };
        var manager = new TransactionManager();
        var transaction = await manager.GetTransactionByIdAsync(new HttpClient(handler, false), 123456789012345, setting, false);
        values["xsolla.transaction"] = string.Join("|", transaction!.TransactionId.ToString(CultureInfo.InvariantCulture), transaction.ExternalId,
            transaction.User.Id, transaction.User.Name, transaction.Status, transaction.Amount.Amount.ToString(CultureInfo.InvariantCulture),
            transaction.Amount.Currency, transaction.Purchase.Items.Count.ToString(CultureInfo.InvariantCulture), transaction.Purchase.Items[0].Sku,
            transaction.Purchase.Items[0].Name, transaction.CreatedAt.ToString("O", CultureInfo.InvariantCulture),
            transaction.UpdatedAt.ToString("O", CultureInfo.InvariantCulture), transaction.IsSandbox.ToString());
        var transactions = await manager.FindTransactionsByExternalIdAsync(new HttpClient(handler, false), "PO-外部", setting, true);
        values["xsolla.transactions"] = string.Join("|", transactions!.TotalCount.ToString(CultureInfo.InvariantCulture),
            transactions.Transactions.Count.ToString(CultureInfo.InvariantCulture), transactions.Transactions[0].ExternalId,
            transactions.Transactions[1].TransactionId.ToString(CultureInfo.InvariantCulture), transactions.Transactions[1].ExternalId);
    }

    private static void CaptureTencentSes(IDictionary<string, string> values)
    {
        var data = SendEmailTemplateDataMapper.FromDictionary(new Dictionary<string, string>
        {
            ["username"] = "玩家<中文>&\"", ["verification_code"] = "654321", ["expiry_minutes"] = "10",
        });
        values["ses.templateData"] = data.ToJson();
        values["ses.templateDataDefault"] = new SendEmailTemplateData().ToJson();
        var parsed = SendEmailTemplateData.Parse(values["ses.templateData"])!;
        values["ses.parse"] = string.Join("|", parsed.Username, parsed.VerificationCode, parsed.ExpiryMinutes);
        var upperKeys = SendEmailTemplateData.Parse("{\"Username\":\"u\",\"VERIFICATION_CODE\":\"1\",\"EXPIRY_MINUTES\":\"2\"}");
        values["ses.parseUpperKeys"] = upperKeys?.Username ?? "null";
    }

    private static void CaptureServerParameters(IDictionary<string, string> values)
    {
        var merge = typeof(GameAreaProvisionService).GetMethod("MergeServerParameters", PrivateStatic)!;
        values["serverParameters.merged"] = (string)merge.Invoke(null, new object[]
        {
            "{\"MaxPlayer\":\"100\",\"区域\":\"<值>&\\\"\",\"Empty\":\"\"}",
            "{\"MaxPlayer\":\"200\",\"Note\":\"新\"}",
        })!;
        var parse = typeof(GameAreaProvisionService).GetMethod("ParseServerParameters", PrivateStatic)!;
        var parsed = (Dictionary<string, string>)parse.Invoke(null, new object[] { "{\"A\":\"1\",\"b\":\"2\"}" })!;
        values["serverParameters.parseCaseSensitive"] = string.Join("|", parsed.Select(pair => pair.Key + "=" + pair.Value));
        var empty = (Dictionary<string, string>)parse.Invoke(null, new object[] { "   " })!;
        values["serverParameters.parseBlank"] = empty.Count.ToString(CultureInfo.InvariantCulture);
    }

    private static void CaptureOnlineProjection(IDictionary<string, string> values)
    {
        var merge = typeof(OnlineServerClient).GetMethod("MergeScopeIntoPayload", PrivateStatic)!;
        var scope = new OnlineScopeContext(77, "summary");
        var merged = (Dictionary<string, object?>)merge.Invoke(null, new object[]
        {
            "publishRemoteConfig",
            new { ConfigId = 5, ServerId = 99, Reason = "原因<b>&\"", Extra = "dropped", Nested = new { A = 1, }, },
            scope,
        })!;
        values["online.projection"] = string.Join("|", merged.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + "=" + (pair.Value is JsonElement element ? element.GetRawText() : Convert.ToString(pair.Value))));

        var search = typeof(OnlineServerClient).GetMethod("MergeScopeIntoPayload", PrivateStatic)!;
        var searchMerged = (Dictionary<string, object?>)search.Invoke(null, new object[]
        {
            "playerSearch",
            new { PlayerId = 3001, ServerId = 99, PageIndex = 2, Reason = "r", Keyword = "k", TargetPlayerId = 7, DryRun = true, },
            new OnlineScopeContext(78, "summary"),
        })!;
        values["online.projectionSearch"] = string.Join("|", searchMerged.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + "=" + (pair.Value is JsonElement element ? element.GetRawText() : Convert.ToString(pair.Value))));
    }

    private static void CaptureDigestInputs(IDictionary<string, string> values)
    {
        var normalize = typeof(GameAppServerConfigService).GetMethod("NormalizeAndStamp", PrivateStatic)!;
        var request = new GameAppServerConfigBaseRequest
        {
            Config = "{\n  \"b\": 1, \"a\": \"中文<\\\"值\\\">\", \"arr\": [1, 2.5, null, true, \"\\u4e2d\"], \"big\": 9007199254740993, \"esc\": \"\\u003Cb\\u003E\" }",
        };
        normalize.Invoke(null, new object[] { request });
        values["serverConfig.normalized"] = request.Config;
        values["serverConfig.md5"] = request.Md5;

        var buildVersion = typeof(FeatureSwitchDeliveryResolver).GetMethod("BuildVersion", PrivateStatic)!;
        var rows = new List<GameAppFeatureSwitchEntity>
        {
            new()
            {
                Id = 5, SwitchKey = "b-key", DisplayName = "显示<b>", Description = null, Audience = "Both", ValueJson = "{\"v\":1}",
                StartTime = 1700000000, EndTime = null, Platform = "ios", Package = "default", Language = "zh-CN", Channel = "default",
                Priority = 1, RolloutPercent = 50, DeviceWhitelistJson = "[]",
            },
            new()
            {
                Id = 3, SwitchKey = "a-key", DisplayName = "另一个", Description = "描述&\"", Audience = "Player", ValueJson = "{}",
                StartTime = null, EndTime = 1900000000, Platform = "android", Package = "<pkg>", Language = "en", Channel = "default",
                Priority = 2, RolloutPercent = 100, DeviceWhitelistJson = null,
            },
        };
        values["featureSwitch.version"] = (string)buildVersion.Invoke(null, new object[] { rows })!;

        var create = PurchaseOrderTestContext.Create();
        create.Selection = new Dictionary<string, string> { ["size"] = "L<大>", ["color"] = "红色&\"", };
        var intent = PurchaseOrderIntentParser.Parse(create);
        values["purchaseIntent.digest"] = intent.Digest;
        values["purchaseIntent.selectionJson"] = intent.SelectionJson!;

        const string catalog = "{\"catalogVersion\":\"catalog-中文\",\"applicationCode\":\"fixture\",\"currency\":\"CNY\",\"items\":[{\"productId\":\"100<1>\",\"offerKey\":\"offer_A\",\"productType\":\"currency\",\"amountMinor\":600,\"currency\":\"CNY\",\"channels\":[\"wechatminigame\"],\"repeatable\":true,\"oncePerSeason\":false,\"seasonRequired\":false,\"selectionKeys\":[\"color\",\"size\"],\"status\":\"onSale\",\"grantSpec\":{\"name\":\"奖励<b>&\\\"\",\"n\":1.5,\"big\":9007199254740993,\"nested\":{\"x\":[1,\"a\",null,true]},\"empty\":{}}}]}";
        var document = PurchaseOrderCatalogDocument.Parse(catalog);
        values["catalog.digest"] = document.Digest;
        values["catalog.grantSpecJson"] = document.Items[0].GrantSpecJson;
        values["catalog.grantDigest"] = document.Items[0].GrantDigest;

        var scopeMap = OwnershipFileScopeMap.Parse(
            "{\"files\":[{\"fileId\":1,\"fileScope\":\"Application\",\"sourceModule\":\"avatar\",\"ownerUserId\":null,\"applicationId\":7},{\"fileId\":2,\"fileScope\":\"Self\",\"sourceModule\":\"signature\",\"ownerUserId\":9007199254740993,\"applicationId\":null},{\"fileId\":3,\"fileScope\":\"Platform\",\"sourceModule\":\"file\"}]}");
        values["ownershipScopeMap"] = string.Join("|", scopeMap.Entries.OrderBy(pair => pair.Key).Select(pair =>
            pair.Key.ToString(CultureInfo.InvariantCulture) + ":" + pair.Value.FileScope + "," + pair.Value.SourceModule + "," +
            pair.Value.OwnerUserId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture) + "," +
            pair.Value.ApplicationId.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)));

        var isContentTypeAllowed = typeof(FileService).GetMethod("IsContentTypeAllowed", PrivateStatic)!;
        values["fileService.contentTypes"] = string.Join("|", new[]
        {
            InvokeContentType(isContentTypeAllowed, "[\"image/png\",\"应用/中文\"]", "image/png"),
            InvokeContentType(isContentTypeAllowed, "[\"image/png\"]", "text/plain"),
            InvokeContentType(isContentTypeAllowed, "", "text/plain"),
            InvokeContentType(isContentTypeAllowed, "  ", "text/plain"),
            InvokeContentType(isContentTypeAllowed, "not-json", "text/plain"),
            InvokeContentType(isContentTypeAllowed, "null", "text/plain"),
        });
    }

    private static string InvokeContentType(MethodInfo method, string json, string contentType)
    {
        return (bool)method.Invoke(null, new object[] { new ObjectStorageConfigEntity { AllowedContentTypesJson = json }, contentType })! ? "1" : "0";
    }

    private static void CapturePlatformConfig(IDictionary<string, string> values)
    {
        values["platformConfig.logging"] = PlatformLoggingConfigProvider.Serialize(PlatformLoggingConfigProvider.CreateDefaultSettings());
        values["platformConfig.passwordPolicy"] = PlatformPasswordPolicyConfigProvider.Serialize(PlatformPasswordPolicyConfigProvider.CreateDefaultSettings());
        values["platformConfig.rateLimit"] = PlatformRateLimitConfigProvider.Serialize(PlatformRateLimitConfigProvider.CreateDefaultSettings());
        values["platformConfig.captcha"] = PlatformCaptchaConfigProvider.Serialize(new PlatformCaptchaSettings
        {
            Version = 3, CaptchaType = 10, CodeLength = 6, ExpirySeconds = 120, IgnoreCase = false, IsEnabled = true,
        });
        values["platformConfig.scopes"] = GameAppOpenAccessService.NormalizeScopesJson(new List<string> { "package-report", "范围 <b>&\"", });
        values["platformConfig.validScopes"] = string.Join("|", GameAppOpenAccessService.EnsureValidScopes("[\"a\",\"B\",\"中文\"]"));
    }

    private static void CaptureSeedData(IDictionary<string, string> values)
    {
        values["seed.redeemCodeContents"] = string.Join("|", new GameRedeemCodeSeedData().HasData().Select(row => row.Contents));
        values["seed.rewardTemplateItems"] = string.Join("|", new GameRewardTemplateSeedData().HasData().Select(row => row.RewardItemsJson));
        values["seed.webShopItems"] = string.Join("|", new GameWebShopSeedData().HasData().Select(row => row.ItemJson));
        values["seed.remoteConfigModes"] = string.Join("|", new GameAppRemoteConfigSeedData().HasData().Select(row => row.ModeContents));
    }

    private static async Task CaptureMiddlewareRejectionsAsync(IDictionary<string, string> values)
    {
        values["middleware.rejected"] = await WriteResponseAsync(context => MiddlewareResponseWriter.WriteRejectedAsync(context, 403, "签名无效<中文>\"'&"));
        values["middleware.envelopeRejected"] = await WriteResponseAsync(context => MiddlewareResponseWriter.WriteEnvelopeRejectedAsync(context, 401, 60101, "缺少签名&<b>"));
    }

    private static async Task<string> WriteResponseAsync(Func<HttpContext, Task> write)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await write(context);
        context.Response.Body.Position = 0;
        using (var reader = new StreamReader(context.Response.Body, Encoding.UTF8))
        {
            return reader.ReadToEnd();
        }
    }

    private static void CaptureAuditAndConfigSnippets(IDictionary<string, string> values)
    {
        // 审计归档摘要：与 AuditRetentionService.ExecuteAsync 的日志参数同一表达式。
        values["audit.retentionSummary"] = JsonSerializer.Serialize(new AuditRetentionExecutionResult
        {
            Enabled = true, ElapsedMilliseconds = 42, Tables = { new AuditRetentionTableResult { LogKind = "访问日志", ArchivedCount = 3, PurgedCount = 0, }, },
        });
        // 广告回调配置用途 JSON：经真实私有方法采样。
        var buildPurpose = typeof(AdvertisementCallbackConfigService).GetMethod("BuildParameterPurposeJson", PrivateStatic)!;
        values["advertisement.parameterPurpose"] = (string)buildPurpose.Invoke(null, new object[] { "admob-<渠道>" })!;
        // 日志脱敏嵌套字符串：由 SensitiveLogRedactor 内部 Serialize(redacted) 产生。
        var secretName = "pass" + "word";
        values["logRedactor.nestedSecret"] = SensitiveLogRedactor.Redact("\"" + secretName + "=abc\"") ?? string.Empty;
        values["logRedactor.nestedChinese"] = SensitiveLogRedactor.Redact("\"密码" + secretName + "=abc\"") ?? string.Empty;
        values["logRedactor.nestedUntouched"] = SensitiveLogRedactor.Redact("\"用户名<玩家>\"") ?? string.Empty;
    }

    /// <summary>无法离线驱动真实代码路径的内联片段：这里用测试自身的直接调用抄录旧输出，
    /// 由 <see cref="JsonHelperMigrationWirePinTests"/> 以迁移后的写法复算比对。</summary>
    private static void CaptureInlineShapes(IDictionary<string, string> values)
    {
        values["shape.wechatAttachment"] = JsonSerializer.Serialize(new { playerId = "3001", AreaId = 1L, OrderId = "PO-<订单>&\"", });
        values["shape.wechatCodeUrl"] = JsonSerializer.Serialize(new { codeUrl = "weixin://wxpay/bizpayurl?pr=<中文>&x=\"1\"", });
        values["shape.sessionConfig"] = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["same"] = new Dictionary<string, string> { ["md5"] = "m-1", },
            ["full"] = new Dictionary<string, object>
            {
                ["md5"] = "m-2",
                ["config"] = JsonSerializer.SerializeToElement(new { a = 1, b = "中文<", nested = new[] { 1.5, true, (object?)null, }, }),
            },
        });
        values["shape.qualificationKeyArray"] = JsonSerializer.Serialize(new[] { "1300000000001", "sandbox", "1001", "3001", "2001", "premiumBattlepass", null, });
        values["shape.accountDeletedMessage"] = JsonSerializer.Serialize(new { @event = "account.deleted", userId = 5L, account = "账号<b>&\"", });
        values["shape.membershipRevokedMessage"] = JsonSerializer.Serialize(new { @event = "membership.revoked", userId = 5L, account = "账号", roleIds = new long[] { 9, 3, }, });
        values["shape.migrationFailureReport"] = JsonSerializer.Serialize(new { Mode = "verify", CanSwitch = false, Failure = "InvalidOperationException", Transaction = "结果未确认；必须使用 verify 确认完成标记。", });
        values["shape.grantPlan"] = JsonSerializer.Serialize(new GameFrameX.Application.OwnershipMigration.Grants.OwnershipGrantMigration.GrantPlan
        {
            IdentityIds = { ["user_entity"] = new List<long> { 1, 9007199254740993 }, },
            Roles = { new GameFrameX.Application.OwnershipMigration.Grants.OwnershipGrantMigration.RolePlan { SourceId = 7, TemplateId = 8, PlatformMenuIds = { 3, 1 }, } },
            ExistingMemberships = { "1/2/3", "中文", },
        });
        values["shape.archiveBranches"] = JsonSerializer.Serialize(new Dictionary<string, List<string>>
        {
            ["Energy"] = new List<string> { "a", "中文", }, ["Board"] = new List<string>(),
        });
        values["shape.cursorLikeList"] = JsonSerializer.Serialize(new List<long> { 1, 9007199254740993, -5, });
        // 特殊浮点与转换器：走 JsonSerializerOptionsProvider.Embedded（Foundation 默认拷贝 + long Id 字符串化），即种子数据落库所用的同一选项实例
        values["shape.specialFloats"] = JsonSerializer.Serialize(new { Value = double.NaN, Positive = double.PositiveInfinity, Negative = double.NegativeInfinity, Single = float.NaN, }, JsonSerializerOptionsProvider.Embedded);
        values["shape.stringEnum"] = JsonSerializer.Serialize(new { Day = DayOfWeek.Monday, }, JsonSerializerOptionsProvider.Embedded);
        values["shape.longIdentifierConverter"] = JsonSerializer.Serialize(new { Id = 9007199254740993L, OwnerId = 5L, Count = 3, ApplicationId = 1300000000001L, }, JsonSerializerOptionsProvider.Embedded);
    }
}
