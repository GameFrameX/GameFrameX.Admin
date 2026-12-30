using System.Reflection;
using System.Text.Json;
using GameFrameX.Client.Api.GameWebShop.Dto;
using GameFrameX.Client.Api.GrafanaLoki;
using GameFrameX.Client.Api.Integrations.Advertisement.Dto;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Google;
using GameFrameX.Client.Api.Integrations.Payment.Dto.Xsolla;
using GameFrameX.Email.TencentSes;
using GameFrameX.Hub.Api.Dto.WebHook;
using GameFrameX.Payment.Apple.AppStoreServer.Models;
using GameFrameX.Payment.Apple.AppStoreServer;
using GameFrameX.Payment.Apple.Models.Receipt;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Order;
using GameFrameX.Payment.Xsolla.Reports.Transactions;
using GameFrameX.Payment.Xsolla.Transaction;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GameFrameX.Core.Tests.Architecture;

// 固定外部协议样例，分别走 JSON 收发和 MVC 查询参数绑定路径。
public sealed class ThirdPartyContractWireRoundTripTests
{
    private readonly ITestOutputHelper _output;

    public ThirdPartyContractWireRoundTripTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Apple_ServerApi_UsesCamelCaseAndReadsResponse()
    {
        using (var key = global::System.Security.Cryptography.ECDsa.Create(global::System.Security.Cryptography.ECCurve.NamedCurves.nistP256))
        {
            using (var handler = new ProtocolHandler("{\"originalTransactionId\":\"tx-42\",\"success\":true}"))
            {
                using (var http = new HttpClient(handler))
                {
                    var client = new AppStoreServerApiClient(key.ExportPkcs8PrivateKeyPem(), "kid", "issuer", "test.app", ApplePayEnvironment.Sandbox, http);
                    var result = await client.ExtendSubscriptionRenewalDate("tx-42", new ExtendRenewalDateRequest
                    {
                        ExtendByDays = 2, RequestIdentifier = "request-1",
                    });
                    Assert.True(result.Success);
                    Assert.Equal("tx-42", result.OriginalTransactionId);
                    Assert.Equal("Bearer", handler.Scheme);
                    using (var body = JsonDocument.Parse(handler.Body))
                    {
                        Assert.Equal(2, body.RootElement.GetProperty("extendByDays").GetInt32());
                        Assert.Equal("request-1", body.RootElement.GetProperty("requestIdentifier").GetString());
                        Assert.Equal(2, body.RootElement.EnumerateObject().Count());
                    }
                }
            }
        }
    }

    [Fact]
    public async Task Apple_UploadMessage_UsesNestedCamelCase()
    {
        using (var key = global::System.Security.Cryptography.ECDsa.Create(global::System.Security.Cryptography.ECCurve.NamedCurves.nistP256))
        {
            using (var handler = new ProtocolHandler("{}"))
            {
                using (var http = new HttpClient(handler))
                {
                    var client = new AppStoreServerApiClient(key.ExportPkcs8PrivateKeyPem(), "kid", "issuer", "test.app", ApplePayEnvironment.Sandbox, http);
                    await client.UploadMessage("message", new UploadMessageRequestBody
                    {
                        Header = "header", Body = "body", Image = new UploadMessageImage { ImageIdentifier = "img", AltText = "alt" },
                    });
                    using (var message = JsonDocument.Parse(handler.Body))
                    {
                        Assert.Equal("img", message.RootElement.GetProperty("image").GetProperty("imageIdentifier").GetString());
                        Assert.Equal("alt", message.RootElement.GetProperty("image").GetProperty("altText").GetString());
                    }
                }
            }
        }
    }

    [Fact]
    public void Apple_Receipt_PreservesNestedIdentifiersAndNull()
    {
        var receipt = AppleReceipt.Parse("{\"bundle_id\":\"game\",\"application_version\":null,\"in_app\":[{\"product_id\":\"sku\",\"transaction_id\":\"tx\",\"original_transaction_id\":\"original\",\"purchase_date_ms\":\"1734537180000\"}]}")!;
        Assert.Equal("game", receipt.BundleId);
        Assert.Null(receipt.ApplicationVersion);
        var item = Assert.Single(receipt.InApp!);
        Assert.Equal("sku", item.ProductId);
        Assert.Equal("tx", item.TransactionId);
        Assert.Equal("original", item.OriginalTransactionId);
        Assert.Equal("1734537180000", item.PurchaseDateMs);
    }

    [Fact]
    public async Task Xsolla_Transactions_ReadSnakeCaseAndPreserveReportQuery()
    {
        const string transaction = "{\"transaction_id\":42,\"external_id\":\"a+b\",\"is_sandbox\":true,\"user\":{\"id\":\"u\"},\"amount\":{\"amount\":6,\"currency\":\"CNY\"},\"purchase\":{\"items\":[{\"sku\":\"sku-1\",\"quantity\":1}]}}";
        using (var handler = new ProtocolHandler("{\"total_count\":1,\"transactions\":[" + transaction + "]}"))
        {
            using (var http = new HttpClient(handler))
            {
                var manager = new TransactionManager();
                var options = new XsollaPayOptionSetting { XsollaPaymentMerchantId = 11, XsollaPaymentProjectId = 22, XsollaPaymentApiKey = "test" };
                var page = await manager.FindTransactionsByExternalIdAsync(http, "a+b", options, true);
                Assert.Contains("external_id=a%2Bb", handler.Query);
                Assert.Equal(1, page!.TotalCount);
                var item = Assert.Single(page.Transactions);
                Assert.Equal(42, item.TransactionId);
                Assert.True(item.IsSandbox);
                Assert.Equal("u", item.User.Id);
                Assert.Equal("CNY", item.Amount.Currency);
                Assert.Equal("sku-1", Assert.Single(item.Purchase.Items).Sku);
                handler.Response = transaction;
                var detail = await manager.GetTransactionByIdAsync(http, 42, options, true);
                Assert.Equal("a+b", detail!.ExternalId);
                await Search.FindAsync(http, new Search.FindRequest { UserName = "a+b", TransactionId = "42" }, options);
                Assert.Contains("user_name=a%2Bb", handler.Query);
                Assert.Contains("transaction_id=42", handler.Query);
            }
        }
    }

    private sealed class ProtocolHandler : HttpMessageHandler
    {
        public ProtocolHandler(string response) => Response = response;

        public string Response { get; set; }
        public string Body { get; private set; } = "";
        public string Query { get; private set; } = "";
        public string? Scheme { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Scheme = request.Headers.Authorization?.Scheme;
            Query = request.RequestUri!.Query;
            Body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(global::System.Net.HttpStatusCode.OK) { Content = new StringContent(Response) };
        }
    }

    [Fact]
    public async Task Xsolla_OrderCreate_SerializesOriginalWireNames()
    {
        var orderParams = new OrderManager.OrderParamsCreate
        {
            Sandbox = true,
        };
        orderParams.User.Id.Value = "1125905017757380608";
        orderParams.User.Email.Value = "player@example.test";
        orderParams.Settings.Currency = "SGD";
        orderParams.Settings.ExternalId = "700505389293573";
        orderParams.Purchase.Items.Add(new OrderManager.OrderParamsCreateItem(2, "sku-9001"));

        using (var handler = new ProtocolHandler("{\"order_id\":42,\"token\":\"token\"}"))
        {
            using (var client = new HttpClient(handler))
            {
                var result = await new OrderManager().CreateAsync(client, orderParams, "127.0.0.1", new XsollaPayOptionSetting());
                Assert.Equal(42, result.OrderId);
                Assert.Equal("Basic", handler.Scheme);
                var json = handler.Body;
                _output.WriteLine(json);

                using (var document = JsonDocument.Parse(json))
                {
                    var root = document.RootElement;
                    Assert.Equal(2, root.GetProperty("purchase").GetProperty("items")[0].GetProperty("quantity").GetInt32());
                    Assert.Equal("sku-9001", root.GetProperty("purchase").GetProperty("items")[0].GetProperty("sku").GetString());
                    Assert.Equal("SGD", root.GetProperty("settings").GetProperty("currency").GetString());
                    Assert.Equal("700505389293573", root.GetProperty("settings").GetProperty("external_id").GetString());
                    Assert.Equal("1125905017757380608", root.GetProperty("user").GetProperty("id").GetProperty("value").GetString());
                    Assert.Equal("player@example.test", root.GetProperty("user").GetProperty("email").GetProperty("value").GetString());
                    Assert.True(root.GetProperty("sandbox").GetBoolean());
                }
            }
        }
    }

    [Fact]
    public void Xsolla_OrderCreateResponse_DeserializesOriginalWireNames()
    {
        const string payload = "{\"token\":\"t-42\",\"order_id\":362310922}";
        var response = OrderManager.ParseCreateResponse(payload)!;
        Assert.Equal("t-42", response.Token);
        Assert.Equal(362310922, response.OrderId);
    }

    [Fact]
    public void Xsolla_OrderPaidWebHook_ParsesRealPayload()
    {
        // 真实样例报文（节选自 XsollaWebHookOrderPaidRequest 备注中的 order_paid 实收回调）
        const string payload = "{\"items\":[{\"sku\":\"18004\",\"type\":\"virtual_good\",\"is_pre_order\":false,\"quantity\":1,\"amount\":\"6.5000\",\"promotions\":[]}],"
                               + "\"notification_type\":\"order_paid\","
                               + "\"order\":{\"id\":362310922,\"mode\":\"sandbox\",\"currency_type\":\"real\",\"currency\":\"SGD\",\"amount\":\"6.5000\",\"status\":\"paid\",\"platform\":\"xsolla\",\"comment\":null,\"invoice_id\":\"1734537180\",\"promotions\":[]},"
                               + "\"user\":{\"external_id\":\"1125905017757380608\",\"email\":\"zl_dev@zilancreative.com\",\"country\":\"SG\"}}";

        var webhook = XsollaWebHookRequest.Parse<XsollaWebHookOrderPaidRequest>(payload)!;
        Assert.Equal("order_paid", webhook.NotificationType);
        Assert.Equal(362310922, webhook.Order.Id);
        Assert.Equal("sandbox", webhook.Order.Mode);
        Assert.Equal("real", webhook.Order.CurrencyType);
        Assert.Equal("SGD", webhook.Order.Currency);
        Assert.Equal("6.5000", webhook.Order.Amount);
        Assert.Equal("paid", webhook.Order.Status);
        Assert.Equal("1734537180", webhook.Order.InvoiceId);
        Assert.Equal("1125905017757380608", webhook.User.ExternalId);
        Assert.Equal("zl_dev@zilancreative.com", webhook.User.Email);
    }

    [Fact]
    public void Xsolla_UserValidationWebHook_ParsesRealPayload()
    {
        // Xsolla 官方 user_validation 报文样例（user.email 等镜像类未建模的字段应被忽略而不报错）
        const string payload = "{\"notification_type\":\"user_validation\",\"settings\":{\"project_id\":280066,\"merchant_id\":789907},"
                               + "\"user\":{\"id\":\"user-1\",\"email\":\"player@example.test\"}}";

        var webhook = XsollaWebHookRequest.Parse<XsollaWebHookUserValidationRequest>(payload)!;
        Assert.Equal("user_validation", webhook.NotificationType);
        Assert.Equal(280066, webhook.Settings.ProjectId);
        Assert.Equal(789907, webhook.Settings.MerchantId);
        Assert.Equal("user-1", webhook.User.Id);
    }

    [Fact]
    public void Google_PubSubPush_ParsesRealPayloadWithBothNamingVariants()
    {
        // Google 双命名镜像：Pub/Sub push 为 camelCase（messageId/publishTime），HTTP push 镜像为 snake_case
        const string payload = "{\"message\":{\"data\":\"eyJ2ZXJzaW9uIjoiMS4wIn0=\",\"messageId\":\"msg-camel\",\"message_id\":\"msg-snake\","
                               + "\"publishTime\":\"2025-07-22T15:24:02Z\",\"publish_time\":\"2025-07-22T15:24:02Z\"},"
                               + "\"subscription\":\"subscriptions/gameframe-x\"}";

        var webhook = GoogleWebHookRequest.Parse(payload)!;
        Assert.Equal("subscriptions/gameframe-x", webhook.Subscription);
        Assert.Equal("eyJ2ZXJzaW9uIjoiMS4wIn0=", webhook.Message.Data);
        Assert.Equal("msg-camel", webhook.Message.messageId);
        Assert.Equal("msg-snake", webhook.Message.message_id);
        using (var output = JsonDocument.Parse(webhook.ToString()))
        {
            Assert.Equal("msg-snake", output.RootElement.GetProperty("message").GetProperty("message_id").GetString());
            Assert.Equal("msg-camel", output.RootElement.GetProperty("message").GetProperty("messageId").GetString());
            Assert.Equal("2025-07-22T15:24:02Z", webhook.Message.publishTime);
            Assert.Equal("2025-07-22T15:24:02Z", webhook.Message.publish_time);
        }
    }

    [Fact]
    public void Tapd_WebHook_ParsesRealPayload()
    {
        // TAPD workitem 变更 webhook 真实样例
        const string payload = "{\"event\":{\"object_info\":{\"current_owner\":\"owner-1\",\"name\":\"story-name\",\"title\":\"bug-title\"},"
                               + "\"workspace_id\":\"ws-1\",\"user\":\"operator\",\"object_type\":\"story\",\"id\":\"1125905017757380608\","
                               + "\"timestamp\":1734537180,\"event_key\":\"workitem.update\",\"from\":\"webhook\",\"event_id\":\"event-1\"},"
                               + "\"workspace_id\":\"ws-1\"}";

        var webhook = TapdWebHookData.Parse(payload)!;
        Assert.Equal("ws-1", webhook.WorkspaceId);
        Assert.Equal("workitem.update", webhook.Event.EventKey);
        Assert.Equal("webhook", webhook.Event.From);
        Assert.Equal("1125905017757380608", webhook.Event.Id);
        Assert.Equal("story", webhook.Event.ObjectType);
        Assert.Equal("owner-1", webhook.Event.ObjectInfo.CurrentOwner);
        Assert.Equal("story-name", webhook.Event.ObjectInfo.Name);
        Assert.Equal("bug-title", webhook.Event.ObjectInfo.Title);
    }

    [Fact]
    public async Task AdMob_QueryBindingNames_AreLockedToSsvContract()
    {
        // AdMob SSV 回调为 GET query 绑定：[FromQuery(Name)] 必须逐项等于原 SSV 参数名
        await AssertQueryBindingLocked<AdMobCallbackRequest>(new Dictionary<string, string>
        {
            { "AdUnit", "ad_unit" },
            { "AdNetwork", "ad_network" },
            { "UserId", "user_id" },
            { "RewardItem", "reward_item" },
            { "RewardAmount", "reward_amount" },
            { "Timestamp", "timestamp" },
            { "TransactionId", "transaction_id" },
            { "Signature", "signature" },
            { "KeyId", "key_id" },
            { "CustomData", "custom_data" },
        });
    }

    [Fact]
    public async Task UnityAds_QueryBindingNames_AreLockedToCallbackContract()
    {
        await AssertQueryBindingLocked<AdvertisementUnityAdsCallbackRequest>(new Dictionary<string, string>
        {
            { "Sid", "sid" },
            { "Oid", "oid" },
            { "Hmac", "hmac" },
        });
    }

    [Fact]
    public async Task WebShop_zlpay_QueryBindingNames_AreLockedToNotifyContract()
    {
        // zlpay（易支付口径）notify 回传为 GET query 绑定，参数名与验签字典 key（BuildNotifySignParameters）一一对应
        await AssertQueryBindingLocked<GameWebShopBuyNotifyRequest>(new Dictionary<string, string>
        {
            { "Pid", "pid" },
            { "TradeNo", "trade_no" },
            { "OutTradeNo", "out_trade_no" },
            { "Type", "type" },
            { "Name", "name" },
            { "Money", "money" },
            { "TradeStatus", "trade_status" },
            { "Param", "param" },
            { "Sign", "sign" },
            { "SignType", "sign_type" },
        });
    }

    [Fact]
    public void TencentSes_TemplateData_RoundTripsOriginalWireNames()
    {
        var data = new SendEmailTemplateData
        {
            Username = "player@example.test",
            VerificationCode = "123456",
        };

        using (var empty = JsonDocument.Parse(new SendEmailTemplateData().ToJson()))
        {
            Assert.Equal(JsonValueKind.Null, empty.RootElement.GetProperty("verification_code").ValueKind);
            var json = data.ToJson();
            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("player@example.test", document.RootElement.GetProperty("username").GetString());
                Assert.Equal("123456", document.RootElement.GetProperty("verification_code").GetString());
                Assert.Equal("5", document.RootElement.GetProperty("expiry_minutes").GetString());

                var restored = SendEmailTemplateData.Parse("{\"username\":\"u1\",\"verification_code\":\"654321\",\"expiry_minutes\":\"10\"}")!;
                Assert.Equal("u1", restored.Username);
                Assert.Equal("654321", restored.VerificationCode);
                Assert.Equal("10", restored.ExpiryMinutes);
            }
        }
    }

    [Fact]
    public void GrafanaLoki_Payloads_SerializeOriginalWireNames()
    {
        // 出站 Loki JSON：EventDataWrapper（event_name/event_data）与推送体（streams/stream/values）
        var wrapper = new GrafanaLokiAnalyticsEntry { EventName = "login", EventDataJson = "{\"uid\":1}" };
        var wrapperJson = wrapper.GetEventDataJson();
        using (var wrapperDocument = JsonDocument.Parse(wrapperJson))
        {
            Assert.Equal("login", wrapperDocument.RootElement.GetProperty("event_name").GetString());
            Assert.Equal("{\"uid\":1}", wrapperDocument.RootElement.GetProperty("event_data").GetString());

            var payload = new GrafanaLokiAnalyticsData();
            var stream = new GrafanaLokiAnalyticsDataStreamsItem();
            stream.Stream["app"] = "gameframex";
            stream.Values.Add(new List<string> { "1734537180000000000", "line-1" });
            payload.Streams.Add(stream);
            var payloadJson = payload.ToJson();
            using (var payloadDocument = JsonDocument.Parse(payloadJson))
            {
                var firstStream = payloadDocument.RootElement.GetProperty("streams")[0];
                Assert.Equal("gameframex", firstStream.GetProperty("stream").GetProperty("app").GetString());
                Assert.Equal("line-1", firstStream.GetProperty("values")[0][1].GetString());
            }
        }
    }

    private sealed class QueryController : ControllerBase { }

    private static async Task AssertQueryBindingLocked<TType>(Dictionary<string, string> expectedByPropertyName) where TType : class, new()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers();
        using (var provider = services.BuildServiceProvider())
        {
            var context = new DefaultHttpContext { RequestServices = provider };
            context.Request.QueryString = new QueryString("?" + string.Join("&", expectedByPropertyName.Values.Select((key, i) => $"{key}={i + 1}")));
            var controller = new QueryController { ControllerContext = new ControllerContext { HttpContext = context } };
            var input = new TType();
            var query = new QueryStringValueProvider(BindingSource.Query, context.Request.Query, global::System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(await controller.TryUpdateModelAsync(input, "", query));
            Assert.Equal(expectedByPropertyName.Count, typeof(TType).GetProperties(BindingFlags.Public | BindingFlags.Instance).Length);
            foreach (var (propertyName, expectedName) in expectedByPropertyName)
            {
                var property = typeof(TType).GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public)
                                ?? throw new InvalidOperationException($"缺少属性 {typeof(TType).Name}.{propertyName}");

                var fromQuery = property.GetCustomAttribute<FromQueryAttribute>();
                Assert.True(fromQuery != null, $"{typeof(TType).Name}.{propertyName} 缺少 [FromQuery(Name)]，query 绑定将无法匹配原参数 {expectedName}");
                Assert.Equal(expectedName, fromQuery.Name);

                Assert.Equal(context.Request.Query[expectedName].ToString(), property.GetValue(input)?.ToString());
            }
        }
    }
}
