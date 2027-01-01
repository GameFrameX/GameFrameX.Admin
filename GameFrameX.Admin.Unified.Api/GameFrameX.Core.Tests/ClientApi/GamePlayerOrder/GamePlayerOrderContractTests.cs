using GamePlayerOrderController = GameFrameX.Client.Api.GamePlayerOrder.GamePlayerOrderController;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Reflection;
using GameFrameX.Client.Api.GamePlayerOrder;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Core.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Foundation.Json;
using GameFrameX.Core.Tests.SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 玩家直连订单契约的线格式与目录发行：PascalCase wire、字符串标识、权威目录不可变与内容摘要。
/// </summary>
public sealed class GamePlayerOrderContractTests
{
    private static readonly JsonSerializerOptions HostJson = CreateHostOptions();

    private static JsonSerializerOptions CreateHostOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHostControllers();
        using (var provider = services.BuildServiceProvider())
        {
            return provider.GetRequiredService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>().Value.JsonSerializerOptions;
        }
    }

    [Fact]
    public void CreateOrder_SwaggerExcludesRetiredVersion()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHostControllers();
        services.AddHostSwaggerGen();
        using (var provider = services.BuildServiceProvider())
        {
            var generator = provider.GetRequiredService<Swashbuckle.AspNetCore.SwaggerGen.ISchemaGenerator>();
            var repository = new Swashbuckle.AspNetCore.SwaggerGen.SchemaRepository();
            generator.GenerateSchema(typeof(GamePlayerOrderCreateRequest), repository);
            var properties = repository.Schemas[nameof(GamePlayerOrderCreateRequest)].Properties!;
            Assert.Contains(nameof(GamePlayerOrderCreateRequest.AccountId), properties.Keys);
        }
    }

    [Fact]
    public void PurchasePagePreservesPublishedSnapshotKeys()
    {
        var snapshot = new GamePlayerOrderQueryResponse
        {
            OrderId = "order", PlayerId = "3004", Env = "sandbox", Status = Entity.Enum.GamePlayerOrderStatusEnum.NotShipped,
            PayPayload = JsonSerializer.SerializeToElement(new { marker = true })
        };
        var page = new GamePlayerOrderListPendingResponse { Items = new[] { snapshot } };

        // 独立固定协议拼写，防止调用方与响应成员同步改名后仍通过。
        var wire = JsonSerializer.SerializeToElement(page, HostJson);
        var item = Assert.Single(wire.GetProperty("Items").EnumerateArray());
        Assert.Equal("order", item.GetProperty("OrderId").GetString());
        Assert.Equal("3004", item.GetProperty("PlayerId").GetString());
        Assert.Equal("sandbox", item.GetProperty("Env").GetString());
        Assert.Equal(2, item.GetProperty("Status").GetInt32());
        Assert.True(item.GetProperty("PayPayload").GetProperty("marker").GetBoolean());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("01001")]
    [InlineData("1001 ")]
    [InlineData("9223372036854775808")]
    public void InvalidAccountIdentifiersAreRejected(string accountId)
    {
        var request = GamePlayerOrderTestContext.Create(1, accountId: accountId);
        Assert.Equal(GamePlayerOrderErrorCode.InvalidRequest, Assert.Throws<GamePlayerOrderException>(() => GamePlayerOrderIntentParser.Parse(request)).Code);
    }

    [Fact]
    public void ApplicationRequiresJsonNumberAndAccountRequiresJsonString()
    {
        var wire = JsonSerializer.SerializeToNode(GamePlayerOrderTestContext.Create(1), HostJson)!.AsObject();
        wire[nameof(GamePlayerOrderCreateRequest.AppId)] = "1";
        Assert.Throws<JsonException>(() => wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson));
        wire[nameof(GamePlayerOrderCreateRequest.AppId)] = 1;
        wire[nameof(GamePlayerOrderCreateRequest.AccountId)] = 1001;
        Assert.Throws<JsonException>(() => wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson));
    }

    [Theory]
    [InlineData("CatalogVersion")]
    [InlineData("SeasonId")]
    [InlineData("DisplayAmountMinor")]
    [InlineData("OfferKey")]
    public void CreateOrder_RejectsRetiredFields(string field)
    {
        var wire = JsonSerializer.SerializeToNode(GamePlayerOrderTestContext.Create(1), HostJson)!.AsObject();
        Assert.False(wire.ContainsKey(field));
        wire[field] = null;
        Assert.Throws<JsonException>(() => wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson));
    }

    [Fact]
    public void OnlyPlayerIdIsAccepted()
    {
        var wire = JsonSerializer.Serialize(GamePlayerOrderTestContext.Create(1), HostJson);
        Assert.Contains("\"PlayerId\":\"3001\"", wire);
        Assert.Equal(GamePlayerOrderIntentParser.Parse(GamePlayerOrderTestContext.Create(1)),
            GamePlayerOrderIntentParser.Parse(JsonSerializer.Deserialize<GamePlayerOrderCreateRequest>(wire, HostJson)!));
        // 固定使用退役字段的原始拼写，验证客户端单独或混合提交旧字段时都会被拒绝。
        var retiredFieldOnly = wire.Replace("\"PlayerId\"", "\"roleId\"");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderCreateRequest>(retiredFieldOnly, HostJson));
        var bothFields = wire.Insert(1, "\"RoleId\":\"3001\",");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderCreateRequest>(bothFields, HostJson));
        const string old = "{\"roleId\":\"3001\"}";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderPageRequest>(old, HostJson));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderFulfillmentPageRequest>(old, HostJson));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderQueryRequest>(old, HostJson));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderListPendingRequest>(old, HostJson));
    }

    [Fact]
    public void GameServerLineProtocol_UsesPascalCaseWireNames_AndPlayerIdOnly()
    {
        // 角色中心线协议：PascalCase 请求体、数值型角色标识、意图键与道具明细；不再携带签名信封。
        var request = new GamePlayerOrderSendItemRequest
        {
            IdempotencyKey = "fulfill|1|PO1", ApplicationId = 1, AreaId = 2001, OrderId = "PO1", AccountId = "1001", PlayerId = 3001,
            IsRecharge = true, ProductId = 9101, Amount = 12800, Items = { new PropertyItemResponse { Id = 9101, Count = 1 } }
        };

        // 发往游戏服的请求体由 JsonHelper.DefaultOptions 序列化（无命名策略、数值原样），与管理端宿主选项无关。
        var wire = JsonSerializer.SerializeToElement(request, JsonHelper.DefaultOptions);

        Assert.Equal("fulfill|1|PO1", wire.GetProperty("IdempotencyKey").GetString());
        Assert.Equal("PO1", wire.GetProperty("OrderId").GetString());
        Assert.Equal(JsonValueKind.Number, wire.GetProperty("PlayerId").ValueKind);
        Assert.Equal(3001, wire.GetProperty("PlayerId").GetInt64());
        Assert.False(wire.TryGetProperty("RoleId", out _));
        Assert.False(wire.TryGetProperty("Payload", out _));
        Assert.All(wire.EnumerateObject(), property => Assert.True(char.IsUpper(property.Name[0]), property.Name));
        var item = Assert.Single(wire.GetProperty("Items").EnumerateArray());
        Assert.Equal(9101, item.GetProperty("Id").GetInt32());
        Assert.Equal(1, item.GetProperty("Count").GetInt64());
        Assert.Equal(request.IdempotencyKey, wire.Deserialize<GamePlayerOrderSendItemRequest>(HostJson)!.IdempotencyKey);
        Assert.Equal(3001, wire.Deserialize<GamePlayerOrderSendItemRequest>(HostJson)!.PlayerId);
    }

    [Fact]
    public async Task NewTablesUsePlayerIdOnly()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            db.InitBusinessTables(typeof(GamePlayerOrderFulfillmentEntity));
            foreach (var table in new[] { "game_player_order_entity", "game_player_order_fulfillment_entity" })
            {
                var columns = db.MainDb.DbMaintenance.GetColumnInfosByTableName(table, false).Select(column => column.DbColumnName).ToList();
                Assert.Contains("player_id", columns);
                Assert.DoesNotContain("role_id", columns);
                Assert.DoesNotContain("historical_credit", columns);
                Assert.DoesNotContain("recharge_evidence", columns);
            }
        }
    }

    [Fact]
    public async Task PausedPolicyRejectsCreation()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            await db.MainDb.Updateable<GamePlayerOrderPolicyEntity>().SetColumns(row => row.IsContractEnabled == false)
                .Where(row => row.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var result = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));
            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(result)));
            Assert.Empty(db.MainDb.Queryable<GamePlayerOrderEntity>().ToList());
        }
    }

    [Theory]
    [InlineData(1699999999L, false)]
    [InlineData(1700000000L, true)]
    [InlineData(1899999999L, true)]
    [InlineData(1900000000L, false)]
    public async Task NormalSeasonUsesConfiguredOpeningAndExclusiveEnd(long instant, bool open)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db, clock: new MutableTimeProvider(instant));
            var result = ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)));
            Assert.Equal(open, ClientApiResultReader.Code(result) == 0);
            Assert.Equal(open ? 1 : 0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Snapshot_SerializesWithPascalCaseWireNames_AndStringIdentifiers()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);

            var envelope = await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id));
            var json = JsonSerializer.Serialize(envelope, HostJson);
            using (var document = JsonDocument.Parse(json))
            {
                var data = document.RootElement.GetProperty("data");

                Assert.Equal(JsonValueKind.String, data.GetProperty("OrderId").ValueKind);
                Assert.Equal(JsonValueKind.String, data.GetProperty("PlayerId").ValueKind);
                Assert.False(data.TryGetProperty("playerId", out _));
                Assert.Equal(JsonValueKind.String, data.GetProperty("AreaId").ValueKind);
                Assert.Equal(JsonValueKind.Number, data.GetProperty("AmountMinor").ValueKind);
                Assert.Equal(JsonValueKind.Number, data.GetProperty("ExpiresAt").ValueKind);
                Assert.Equal(JsonValueKind.Object, data.GetProperty("PayPayload").ValueKind);
                Assert.False(data.TryGetProperty("Token", out _));
                Assert.All(data.EnumerateObject(), property => Assert.True(char.IsUpper(property.Name[0]), property.Name));
                Assert.Equal("code", document.RootElement.EnumerateObject().First().Name);
            }
        }
    }

    [Fact]
    public async Task Request_BindsFromCamelCaseJson()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var controller = GamePlayerOrderTestContext.CreateController(db);
            var json = @"{""appId"":" + db.TestApplication.Id + @",""accountId"":""1001"",""playerId"":""3001"",""areaId"":""2001"",
             ""productId"":""100122"",""channel"":""wechatminigame"",
             ""packageId"":7001}";

            var request = JsonSerializer.Deserialize<GamePlayerOrderCreateRequest>(json, HostJson)!;
            var data = ClientApiResultReader.Data(ClientApiResultReader.Read(await controller.Create(request)));

            Assert.Equal(19800, data.GetProperty("AmountMinor").GetInt64());
        }
    }

    [Theory]
    [InlineData(100L)]
    [InlineData(1L)]
    public async Task ReportedAmountCannotOverrideCatalogPrice(long amountMinor)
    {
        using (var database = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(database);
            var controller = GamePlayerOrderTestContext.CreateController(database);
            var wire = JsonSerializer.SerializeToNode(GamePlayerOrderTestContext.Create(database.TestApplication.Id), HostJson)!.AsObject();
            wire["Price"] = amountMinor;
            var request = wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson)!;
            Assert.Equal(amountMinor, request.Price);
            GamePlayerOrderTestContext.OrderIdOf(await controller.Create(request));
            Assert.Equal(12800U, (await database.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync()).Amount);
            wire["AmountMinor"] = 1;
            Assert.Throws<JsonException>(() => wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson));
            wire.Remove("AmountMinor");
            wire["Price"] = "100";
            Assert.Throws<JsonException>(() => wire.Deserialize<GamePlayerOrderCreateRequest>(HostJson));
        }
    }

    [Fact]
    public void Request_RejectsUnknownOverrideFields()
    {
        const string json = @"{""playerId"":""3001"",""areaId"":""2001"",
             ""productId"":""100121"",""channel"":""wechatminigame"",
             ""amountMinor"":1,""currency"":""USD"",""grantSpec"":{""x"":1},""accountId"":""1002"",""env"":""release""}";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GamePlayerOrderCreateRequest>(json, HostJson));
        var publicProperties = typeof(GamePlayerOrderCreateRequest).GetProperties().Select(property => property.Name).ToList();

        Assert.DoesNotContain("AmountMinor", publicProperties);
        Assert.Contains(nameof(GamePlayerOrderCreateRequest.Price), publicProperties);
        Assert.DoesNotContain("GrantSpec", publicProperties);
        Assert.Contains(nameof(GamePlayerOrderCreateRequest.AccountId), publicProperties);
        Assert.Contains(nameof(GamePlayerOrderCreateRequest.AppId), publicProperties);
        Assert.DoesNotContain("Env", publicProperties);
    }

    [Theory]
    [InlineData("subscription")]
    [InlineData("unknown")]
    public async Task UnsupportedPurchaseKindNeverCreatesAnOrder(string kind)
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var content = GamePlayerOrderTestContext.CatalogContent.Replace("\"productType\":", $"\"purchaseKind\": \"{kind}\", \"productType\":");
            var document = GamePlayerOrderCatalogDocument.Parse(content);
            Assert.NotEqual(GamePlayerOrderCatalogDocument.Parse(GamePlayerOrderTestContext.CatalogContent).Digest, document.Digest);
            await db.MainDb.Updateable<GamePlayerOrderCatalogEntity>().SetColumns(row => new GamePlayerOrderCatalogEntity { Content = content, Digest = document.Digest })
                .Where(row => row.ApplicationId == db.TestApplication.Id).ExecuteCommandAsync();
            var controller = GamePlayerOrderTestContext.CreateController(db);
            Assert.NotEqual(0, ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.Create(GamePlayerOrderTestContext.Create(db.TestApplication.Id)))));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Publish_ComputesDigest_AndIsIdempotentForSameContent()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var publisher = new GamePlayerOrderCatalogPublisher(db.MainDb);

            var first = await publisher.PublishAsync(db.TestApplication.Id, GamePlayerOrderTestContext.CatalogContent);
            var second = await publisher.PublishAsync(db.TestApplication.Id, GamePlayerOrderTestContext.CatalogContent);

            Assert.Equal(first, second);
            Assert.Equal(64, first.Length);
            Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderCatalogEntity>().CountAsync());
            var row = await db.MainDb.Queryable<GamePlayerOrderCatalogEntity>().SingleAsync();
            Assert.Equal(GamePlayerOrderTestContext.CatalogVersion, row.CatalogVersion);
            Assert.Equal(GamePlayerOrderCatalogStatus.Enabled, row.Status);
            Assert.Equal(first, row.Digest);
        }
    }

    [Fact]
    public async Task Publish_RejectsChangedContent_ForExistingVersion()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var publisher = new GamePlayerOrderCatalogPublisher(db.MainDb);
            await publisher.PublishAsync(db.TestApplication.Id, GamePlayerOrderTestContext.CatalogContent);
            var changed = GamePlayerOrderTestContext.CatalogContent.Replace("\"amountMinor\": 12800", "\"amountMinor\": 12801");

            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id, changed));

            var row = await db.MainDb.Queryable<GamePlayerOrderCatalogEntity>().SingleAsync();
            Assert.Contains("\"amountMinor\": 12800", row.Content);
        }
    }

    [Fact]
    public void Publish_Digest_IgnoresFormattingAndItemOrder_ButNotGrantContent()
    {
        var reordered = ReorderItems(GamePlayerOrderTestContext.CatalogContent);

        var baseline = GamePlayerOrderCatalogDocument.Parse(GamePlayerOrderTestContext.CatalogContent);
        var same = GamePlayerOrderCatalogDocument.Parse(reordered);
        var changedGrant = GamePlayerOrderCatalogDocument.Parse(
            GamePlayerOrderTestContext.CatalogContent.Replace("\"count\": 7, \"itemId\": 9102", "\"count\": 8, \"itemId\": 9102"));

        Assert.Equal(baseline.Digest, same.Digest);
        Assert.NotEqual(baseline.Digest, changedGrant.Digest);
        Assert.Equal(6, baseline.Items.Count);
    }

    [Fact]
    public async Task Publish_RejectsMalformedDocuments()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var publisher = new GamePlayerOrderCatalogPublisher(db.MainDb);

            // 缺少商品清单。
            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id, "{\"catalogVersion\":\"x\"}"));
            // 金额不是正整数分。
            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id,
                GamePlayerOrderTestContext.CatalogContent.Replace("\"amountMinor\": 12800", "\"amountMinor\": -1")));
            // 同一 productId 下 offerKey 重复，无法唯一解析。
            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id,
                GamePlayerOrderTestContext.CatalogContent.Replace(
                    "\"productId\": \"100122\", \"offerKey\": \"offer_AdvancedBattlePassAndLevels\"",
                    "\"productId\": \"100121\", \"offerKey\": \"offer_AdvancedBattlePass\"")));
            // 缺少不可变发放规格。
            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id,
                GamePlayerOrderTestContext.CatalogContent.Replace(
                    "\"grantSpec\": { \"playerId\": 0, \"priceId\": 0, \"amount\": 0, \"isNeedPay\": false, \"rewardsItem\": [{ \"id\": 9101, \"count\": 1, \"itemId\": 9101, \"star\": 0 }], \"maxBuyCount\": 0, \"adventureSuffix\": \"\" }", "\"grantSpec\": null")));
            // 非 ISO 三字母币种。
            await Assert.ThrowsAsync<GamePlayerOrderCatalogException>(() => publisher.PublishAsync(db.TestApplication.Id,
                GamePlayerOrderTestContext.CatalogContent.Replace("\"currency\": \"CNY\", \"channels\"", "\"currency\": \"人民币\", \"channels\"")));
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderCatalogEntity>().CountAsync());
        }
    }

    [Fact]
    public async Task Publish_FrozenApplicationCatalogs_DoNotCrossApplications()
    {
        using (var db = ClientApiTestDb.CreatePostgres())
        {
            var publisher = new GamePlayerOrderCatalogPublisher(db.MainDb);
            await publisher.PublishAsync(db.TestApplication.Id, GamePlayerOrderTestContext.CatalogContent);

            var otherApplication = db.SeedApplication(5002, "other-catalog-application");
            await publisher.PublishAsync(otherApplication.Id, GamePlayerOrderTestContext.CatalogContent);

            Assert.Equal(2, await db.MainDb.Queryable<GamePlayerOrderCatalogEntity>().CountAsync());
        }
    }

    [SkippableFact]
    public void Postgres_PurchaseSchema_PreservesWidthsNullabilityAndUniqueIndexes()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (var database = postgres!)
        {
            using (var db = new ClientApiTestDb(database))
            {
                db.InitBusinessTables(typeof(GamePlayerOrderEntity), typeof(GamePlayerOrderPolicyEntity),
                    typeof(GameWeChatMiniGameBindingEntity), typeof(GamePlayerOrderChannelTransactionEntity),
                    typeof(GamePlayerOrderSignatureNonceEntity));

                void CheckColumns<T>(int length, params string[] names)
                {
                    var entity = db.MainDb.EntityMaintenance.GetEntityInfo<T>();
                    foreach (var name in names)
                    {
                        var column = entity.Columns.Single(c => c.PropertyName == name).DbColumnName;
                        var condition = length switch
                        {
                            0 => "is_nullable = 'YES'",
                            -1 => "is_nullable = 'NO' AND column_default IS NULL",
                            _ => $"character_maximum_length = {length}"
                        };
                        Assert.True(db.MainDb.Ado.GetInt($"SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '{entity.DbTableName.ToLowerInvariant()}' AND column_name = '{column}' AND {condition}") == 1,
                            $"{entity.DbTableName}.{column} expected {condition}");
                    }
                }

                CheckColumns<GamePlayerOrderEntity>(0, "SeasonStartAt", "SeasonEndAt", "PaymentObservedAt", "ObservedChannelPaidAt", "PaymentReviewDueAt");
                CheckColumns<GamePlayerOrderPolicyEntity>(0, "SeasonStartAt", "SeasonEndAt");
                CheckColumns<GameWeChatMiniGameBindingEntity>(-1, "ApplicationId", "UserId");
                CheckColumns<GamePlayerOrderEntity>(256, "QualificationKey", "MerchantScope", "ChannelPayerDigest", "ChannelQueryObservation", "PaymentReviewOwner");
                CheckColumns<GamePlayerOrderEntity>(256, "ObservedChannelTransactionId");
                CheckColumns<GamePlayerOrderPolicyEntity>(256, "BattlePassSeason");
                CheckColumns<GameWeChatMiniGameBindingEntity>(256, "WeChatApplicationId");
                CheckColumns<GameWeChatMiniGameBindingEntity>(256, "PayerDigest", "VerificationSource");
                CheckColumns<GamePlayerOrderChannelTransactionEntity>(256, "MerchantScope");
                CheckColumns<GamePlayerOrderSignatureNonceEntity>(256, "Digest");

                foreach (var index in new[]
                         {
                             "ux_game_player_order_qualification", "ux_game_player_order_provider_transaction",
                             "ux_game_player_order_channel_transaction", "ux_purchase_wechat_payer", "ux_purchase_wechat_owner", "ux_purchase_nonce_digest"
                         })
                {
                    Assert.True(db.MainDb.Ado.GetInt($"SELECT count(*) FROM pg_index WHERE indexrelid = to_regclass('{index}') AND indisvalid AND indisunique") == 1, index);
                }
            }
        }
    }

    [SkippableFact]
    public async Task Postgres_ConcurrentRepeatablePurchasesHaveDistinctPublicOrderNumbers()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (postgres!)
        {
            using (var db = new ClientApiTestDb(postgres!))
            {
                await GamePlayerOrderTestContext.SeedAsync(db);
                var request = GamePlayerOrderTestContext.Create(db.TestApplication.Id, "100001");

                // 先串行建立 20 个各自持有请求上下文的调用方（身份夹具写入不并发），再并发购买同一可重复商品。
                // 抑制执行上下文流动，模拟彼此独立的请求：每个任务得到独立的 SqlSugarScope 作用域，而不是共享测试线程的连接。
                var callers = Enumerable.Range(0, 20).Select(_ => GamePlayerOrderTestContext.CreateController(db)).ToArray();
                var pending = new List<Task<int>>();
                using (ExecutionContext.SuppressFlow())
                {
                    foreach (var caller in callers)
                    {
                        var controller = caller;
                        pending.Add(Task.Run(async () => ClientApiResultReader.Code(ClientApiResultReader.Read(await controller.Create(request)))));
                    }
                }

                var results = await Task.WhenAll(pending);

                Assert.All(results, code => Assert.Equal(0, code));
                var orders = await db.MainDb.Queryable<GamePlayerOrderEntity>().ToListAsync();
                Assert.Equal(20, orders.Count);
                Assert.Equal(20, orders.Select(row => row.OrderId).Distinct().Count());
                var order = orders[0];
                Assert.Equal(20, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
                Assert.True(order.ChannelConfigRevision is > 0);
                Assert.Equal(order.PaymentConfigVersionId, order.ChannelConfigRevision);
                Assert.False(string.IsNullOrWhiteSpace(order.MerchantScope));
                var duplicate = new GamePlayerOrderEntity
                {
                    Id = 123456789,
                    Status = order.Status,
                    SourcePackageId = order.SourcePackageId,
                    EffectivePackageId = order.EffectivePackageId,
                    PaymentConfigVersionId = order.PaymentConfigVersionId,
                    ChannelConfigRevision = order.ChannelConfigRevision,
                    MerchantScope = order.MerchantScope,
                    ApplicationId = order.ApplicationId,
                    Environment = order.Environment,
                    AccountId = order.AccountId,
                    PlayerId = order.PlayerId,
                    AreaId = order.AreaId,
                    OrderId = order.OrderId,
                    CatalogVersion = order.CatalogVersion,
                    ProductId = order.ProductId,
                    OfferKey = order.OfferKey,
                    ProductType = order.ProductType,
                    Content = order.Content,
                    GrantDigest = order.GrantDigest,
                    PayChannel = order.PayChannel, Channel = "", SubChannel = "", Platform = "", Country = "", AdventureSuffix = "",
                    Currency = order.Currency
                };
                var failure = await Assert.ThrowsAnyAsync<Exception>(() => db.MainDb.Insertable(duplicate).ExecuteCommandAsync());
                // 唯一索引必须由数据库自身拒绝（PostgreSQL 23505），不依赖应用层预检。
                var rejected = Assert.IsType<Npgsql.PostgresException>(failure.GetBaseException());
                Assert.Equal("23505", rejected.SqlState);
                Assert.Contains("ux_game_player_order_public_id", rejected.ConstraintName);
                Assert.Equal(20, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
            }
        }
    }

    [SkippableFact]
    public async Task Postgres_ConcurrentDifferentTiers_ReservesOneOrderForSeason()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var postgres, out var reason), reason);
        using (postgres!)
        {
            using (var db = new ClientApiTestDb(postgres!))
            {
                await GamePlayerOrderTestContext.SeedAsync(db);
                var first = GamePlayerOrderTestContext.CreateController(db);
                var second = GamePlayerOrderTestContext.CreateController(db);
                var advanced = GamePlayerOrderTestContext.Create(db.TestApplication.Id);
                var premium = GamePlayerOrderTestContext.Create(db.TestApplication.Id, "100122");
                Task<int>[] requests;
                using (ExecutionContext.SuppressFlow())
                {
                    requests = new[]
                    {
                        Task.Run(async () => ClientApiResultReader.Code(ClientApiResultReader.Read(await first.Create(advanced)))),
                        Task.Run(async () => ClientApiResultReader.Code(ClientApiResultReader.Read(await second.Create(premium))))
                    };
                }

                var codes = await Task.WhenAll(requests);
                Assert.Single(codes, code => code == 0);
                Assert.Single(codes, code => code == (int)GamePlayerOrderErrorCode.OfferUnavailable);
                Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderEntity>().CountAsync());
            }
        }
    }

    [SkippableFact]
    public async Task Postgres_IndependentPurchaseReplayClaims_ChooseExactlyOneWriter()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (pg!)
        {
            using (var db = new ClientApiTestDb(pg!))
            {
                db.InitBusinessTables(typeof(GamePlayerOrderSignatureNonceEntity));
                var request = new DefaultHttpContext();
                var action = new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor { ControllerTypeInfo = typeof(GamePlayerOrderController).GetTypeInfo(), ActionName = nameof(GamePlayerOrderController.QueryOrder) };
                request.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(action), "fixture"));
                // HttpContextAccessor uses AsyncLocal; set the scope in each independent caller.
                var expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600;
                var tasks = new List<Task<bool?>>();
                using (ExecutionContext.SuppressFlow())
                {
                    for (var i = 0; i < 12; i++)
                    {
                        tasks.Add(Task.Run(async () =>
                        {
                            var accessor = new HttpContextAccessor { HttpContext = request };
                            var guard = new GamePlayerOrderSignatureResolver(null!, accessor, db.MainDb, null!, null!);
                            return await guard.ClaimAsync("synthetic-duplicate", expires);
                        }));
                    }
                }

                var results = await Task.WhenAll(tasks);
                Assert.Single(results, accepted => accepted == true);
                Assert.Equal(11, results.Count(accepted => accepted == false));
                Assert.Equal(1, await db.MainDb.Queryable<GamePlayerOrderSignatureNonceEntity>().CountAsync());
            }
        }
    }

    private static string ReorderItems(string content)
    {
        using (var document = JsonDocument.Parse(content))
        {
            var items = document.RootElement.GetProperty("items").EnumerateArray().Reverse().Select(item => item.GetRawText()).ToList();
            var builder = new StringBuilder();
            builder.Append("{\"catalogVersion\":\"").Append(document.RootElement.GetProperty("catalogVersion").GetString())
                .Append("\",\"applicationCode\":\"fixture\",\"currency\":\"CNY\",\"items\":[");
            builder.Append(string.Join(",\n  ", items));
            builder.Append("]}");
            return builder.ToString();
        }
    }
}