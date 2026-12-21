using GameFrameX.Core.Utility;
using System.Text.Json;
using GameFrameX.Application.OwnershipMigration.Grants;
using GameFrameX.Foundation.Json;

namespace GameFrameX.Core.Tests.JsonMigration;

/// <summary>
/// C422 字节固定测试：期望值抄录自迁移前（提交 ac6233a6）旧代码的实际输出，
/// 覆盖签名输入、摘要输入、第三方线缆、中间件拒绝体、平台配置与种子落库 JSON。
/// 采样逻辑见 <see cref="JsonHelperMigrationWirePins"/>；任何一处字节变化都会在这里失败。
/// </summary>
public sealed class JsonHelperMigrationWirePinTests
{
    /// <summary>键 → 旧代码实际输出（由迁移前的采样原样抄录；非 ASCII 字符保持原样，便于对照线缆内容）。</summary>
    private static readonly IReadOnlyDictionary<string, string> Expected = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["advertisement.parameterPurpose"] = "{\"provider\":\"admob-\\u003C\\u6E20\\u9053\\u003E\",\"callbackHandling\":\"clientApiPublicCallback\",\"source\":\"schema\"}",
        ["apple.verifyReceiptBody"] = "{\"receipt_data\":\"receipt-data-base64==\",\"password\":\"shared-\\u4E2D\\u6587\\u0022\\u003Csecret\\u003E\",\"exclude_old_transactions\":true}",
        ["apple.verifyReceiptBodySandbox"] = "{\"receipt_data\":\"receipt-data-base64==\",\"password\":\"shared-\\u4E2D\\u6587\\u0022\\u003Csecret\\u003E\",\"exclude_old_transactions\":true}",
        ["apple.verifyReceiptParse"] = "0|Sandbox|True|||||1|tx-Pascal||||",
        ["apple.verifyReceiptSnakeCaseParse"] = "0|||True|False",
        ["apple.verifyReceiptUris"] = "https://buy.itunes.apple.com/verifyReceipt|https://sandbox.itunes.apple.com/verifyReceipt",
        ["appstore.history"] = "rev-1|True|com.example.game|9007199254740993|Sandbox|jws-1",
        ["appstore.orderLookup"] = "VALID|jws-a,jws-b",
        ["appstore.uris"] = "/inApps/v1/lookup/o-1|/inApps/v1/history/t-1",
        ["audit.retentionSummary"] = "{\"Enabled\":true,\"Tables\":[{\"LogKind\":\"\\u8BBF\\u95EE\\u65E5\\u5FD7\",\"ArchivedCount\":3,\"PurgedCount\":0}],\"ElapsedMilliseconds\":42}",
        ["catalog.digest"] = "fe9ba0062800585f517373ac7d68e2ae2ecbab55791616fca158e79c0e28f88c",
        ["catalog.grantDigest"] = "bb3d9a25ef1b50a4780084092d50b14e509549b641a630109f7c74a6e88ad744",
        ["catalog.grantSpecJson"] = "{\"big\":9007199254740993,\"empty\":{},\"n\":1.5,\"name\":\"奖励<b>&\\\"\",\"nested\":{\"x\":[1,\"a\",null,true]}}",
        ["cursor.decode"] = "9007199254740993|7",
        ["cursor.decodeEmptyPayload"] = "False",
        ["cursor.decodeNotJsonPayload"] = "False",
        ["cursor.decodeNullPayload"] = "False",
        ["cursor.decodeTampered"] = "False",
        ["cursor.decodeWhitespacePayload"] = "False",
        ["cursor.encode"] = "eyJWZXJzaW9uIjoxLCJTbmFwc2hvdElkIjo5MDA3MTk5MjU0NzQwOTkzLCJPZmZzZXQiOjd9.DlTheY0EXoErO0zhZcXEkZjZa3m7NtoNkwfNoOHz9EI",
        ["cursor.encode.zeroOffset"] = "eyJWZXJzaW9uIjoxLCJTbmFwc2hvdElkIjoxLCJPZmZzZXQiOjB9.B71HmLfQqaroblVhIDAhH95SMhZ1bWrvGwHxusxoa40",
        ["cursor.payload"] = "{\"Version\":1,\"SnapshotId\":9007199254740993,\"Offset\":7}",
        ["featureSwitch.version"] = "a23028e097256604b4c772045e5c7492",
        ["fileService.contentTypes"] = "1|0|1|1|1|1",
        ["fulfillment.acknowledgement"] = "1|0|fk|PO-<b>&中文|True|True|r-1|rev-9007199254740993|d|1700000000|完成",
        ["fulfillment.acknowledgementMinimal"] = "0|-1|abc|||",
        ["fulfillment.acknowledgementNull"] = "null",
        ["fulfillment.notification"] = "{\"schemaVersion\":1,\"eventId\":\"evt-<b>&\\\"中文\\\"\",\"operation\":\"purchase\",\"applicationId\":\"1300000000001\",\"areaId\":\"9007199254740993\",\"env\":\"sandbox\",\"accountId\":\"account-中文\",\"playerId\":\"3001\",\"orderId\":\"PO-<订单>&\\\"\",\"fulfillmentKey\":\"fulfillment-key-1\",\"channel\":\"wechatminigame\",\"productId\":\"100121\",\"offerKey\":\"offer_AdvancedBattlePass\",\"productType\":\"battlepassPremium\",\"amountMinor\":12800,\"currency\":\"CNY\",\"catalogVersion\":\"catalog-test-v1\",\"catalogDigest\":\"digest-中文\",\"seasonStartAt\":1700000000,\"seasonEndAt\":1900000000,\"paymentObservedAt\":1699999999,\"selection\":{\"color\":\"红色\",\"size\":\"L\"},\"grantSpec\":{\"rewardType\":\"offerCurrency\",\"currencyId\":2,\"currencyAmount\":60},\"grantDigest\":\"grant-digest\",\"paidAt\":1699999998}",
        ["fulfillment.receiptQuery"] = "{\"schemaVersion\":1,\"applicationId\":\"1300000000001\",\"areaId\":\"2001\",\"env\":\"sandbox\",\"orderId\":\"PO-<订单>\",\"fulfillmentKey\":\"fulfillment-key-1\"}",
        ["fulfillment.wrapper"] = "{\"payload\":\"eyJzY2hlbWFWZXJzaW9uIjoxLCJldmVudElkIjoiZXZ0LTxiPiZcIuS4reaWh1wiIiwib3BlcmF0aW9uIjoicHVyY2hhc2UiLCJhcHBsaWNhdGlvbklkIjoiMTMwMDAwMDAwMDAwMSIsImFyZWFJZCI6IjkwMDcxOTkyNTQ3NDA5OTMiLCJlbnYiOiJzYW5kYm94IiwiYWNjb3VudElkIjoiYWNjb3VudC3kuK3mlociLCJwbGF5ZXJJZCI6IjMwMDEiLCJvcmRlcklkIjoiUE8tPOiuouWNlT4mXCIiLCJmdWxmaWxsbWVudEtleSI6ImZ1bGZpbGxtZW50LWtleS0xIiwiY2hhbm5lbCI6IndlY2hhdG1pbmlnYW1lIiwicHJvZHVjdElkIjoiMTAwMTIxIiwib2ZmZXJLZXkiOiJvZmZlcl9BZHZhbmNlZEJhdHRsZVBhc3MiLCJwcm9kdWN0VHlwZSI6ImJhdHRsZXBhc3NQcmVtaXVtIiwiYW1vdW50TWlub3IiOjEyODAwLCJjdXJyZW5jeSI6IkNOWSIsImNhdGFsb2dWZXJzaW9uIjoiY2F0YWxvZy10ZXN0LXYxIiwiY2F0YWxvZ0RpZ2VzdCI6ImRpZ2VzdC3kuK3mlociLCJzZWFzb25TdGFydEF0IjoxNzAwMDAwMDAwLCJzZWFzb25FbmRBdCI6MTkwMDAwMDAwMCwicGF5bWVudE9ic2VydmVkQXQiOjE2OTk5OTk5OTksInNlbGVjdGlvbiI6eyJjb2xvciI6Iue6ouiJsiIsInNpemUiOiJMIn0sImdyYW50U3BlYyI6eyJyZXdhcmRUeXBlIjoib2ZmZXJDdXJyZW5jeSIsImN1cnJlbmN5SWQiOjIsImN1cnJlbmN5QW1vdW50Ijo2MH0sImdyYW50RGlnZXN0IjoiZ3JhbnQtZGlnZXN0IiwicGFpZEF0IjoxNjk5OTk5OTk4fQ==\"}",
        ["logRedactor.nestedChinese"] = "\"\\u5BC6\\u7801password=******\"",
        ["logRedactor.nestedSecret"] = "\"password=******\"",
        ["logRedactor.nestedUntouched"] = "\"用户名<玩家>\"",
        ["middleware.envelopeRejected"] = "{\"code\":60101,\"message\":\"\\u7F3A\\u5C11\\u7B7E\\u540D\\u0026\\u003Cb\\u003E\"}",
        ["middleware.rejected"] = "{\"Code\":403,\"Message\":\"\\u7B7E\\u540D\\u65E0\\u6548\\u003C\\u4E2D\\u6587\\u003E\\u0022\\u0027\\u0026\"}",
        ["minigame.deliveryFailure"] = "{\"ErrCode\":99999,\"ErrMsg\":\"\\u8BA2\\u5355\\u4E0D\\u5B58\\u5728\\u003C\\u4E2D\\u6587\\u003E\\u0022\\u0027\"}",
        ["minigame.merchantScope"] = "AB60170DC166DBF0D327F259955F03994DC63DC2B6DF57AEF3C7671ABF4CFD6F",
        ["minigame.queryBody"] = "{\"openid\":\"openid-\\u4E2D\\u6587\\u0022\\u003C\",\"ts\":<ts>,\"env\":1,\"out_trade_no\":\"PO-\\u4E2D\\u6587\\u0022\\u003Cb\\u003E\",\"offer_id\":\"offer-123\",\"zone_id\":\"1\",\"biz_id\":2}",
        ["minigame.queryPaySignatureMatchesBody"] = "True",
        ["minigame.querySignatureMatchesBody"] = "True",
        ["minigame.queryUri"] = "https://offline.invalid/wxa/game/queryorderinfo?access_token=offline&signature=<mac>&sig_method=hmac_sha256&pay_sig=<mac>",
        ["minigame.signData"] = "{\"mode\":\"goods\",\"offerId\":\"offer-123\",\"buyQuantity\":1,\"env\":1,\"currencyType\":\"CNY\",\"platform\":\"android\",\"zoneId\":\"1\",\"productId\":\"\\u5546\\u54C1\\u003C1\\u003E\\u0026\\u0022\",\"goodsPrice\":600,\"outTradeNo\":\"PO-\\u4E2D\\u6587\\u0022\\u003Cb\\u003E\"}",
        ["online.projection"] = "ConfigId=5|Reason=\"\\u539F\\u56E0\\u003Cb\\u003E\\u0026\\u0022\"|ServerId=77",
        ["online.projectionSearch"] = "DryRun=true|PlayerId=3001|Reason=\"r\"|ServerId=78|TargetPlayerId=7",
        ["ownershipScopeMap"] = "1:Application,avatar,0,7|2:Self,signature,9007199254740993,0|3:Platform,file,0,0",
        ["platformConfig.captcha"] = "{\"isEnabled\":true,\"version\":3,\"captchaType\":10,\"codeLength\":6,\"expirySeconds\":120,\"ignoreCase\":false,\"imageOption\":{\"animation\":true,\"fontSize\":36,\"width\":150,\"height\":50,\"bubbleMinRadius\":5,\"bubbleMaxRadius\":10,\"bubbleCount\":3,\"bubbleThickness\":1,\"interferenceLineCount\":3,\"fontFamily\":\"kaiti\",\"frameDelay\":300,\"backgroundColor\":\"#ffffff\",\"foregroundColors\":\"\",\"quality\":100,\"textBold\":true}}",
        ["platformConfig.logging"] = "{\"file\":{\"isEnabled\":true,\"fileName\":\"data/logs/{0:yyyyMMdd}_{1}.log\",\"append\":true,\"fileSizeLimitBytes\":10485760,\"maxRollingFiles\":30},\"database\":{\"isEnabled\":true,\"minimumLevel\":\"Information\"},\"elasticSearch\":{\"isEnabled\":false,\"serverUris\":[],\"defaultIndex\":\"adminnet\"},\"monitor\":{\"globalEnabled\":true,\"bahLogLevel\":\"Information\",\"withReturnValue\":true,\"returnValueThreshold\":500,\"jsonBehavior\":\"OnlyJson\",\"jsonIndented\":false,\"useUtcTimestamp\":false}}",
        ["platformConfig.passwordPolicy"] = "{\"strongPassword\":false,\"passwordStrengthValidation\":\"^(?=.*\\\\d)(?=.*[a-z])(?=.*[A-Z])(?=.*[~@#$%*\\\\-\\u002B=:,?\\\\\\\\\\\\[\\\\]\\\\{\\\\}]).{6,16}$\",\"passwordStrengthValidationMsg\":\"\\u5BC6\\u7801\\u5FC5\\u987B\\u5305\\u542B\\u5927\\u5C0F\\u5199\\u5B57\\u6BCD\\u3001\\u6570\\u5B57\\u548C\\u7279\\u6B8A\\u5B57\\u7B26\\u7684\\u7EC4\\u5408\\uFF0C\\u957F\\u5EA6\\u57286-16\\u4E4B\\u95F4\"}",
        ["platformConfig.rateLimit"] = "{\"isEnabled\":true,\"version\":1,\"permitLimit\":20,\"windowSeconds\":1,\"queueLimit\":0}",
        ["platformConfig.scopes"] = "[\"package-report\",\"\\u8303\\u56F4 \\u003Cb\\u003E\\u0026\\u0022\"]",
        ["platformConfig.validScopes"] = "a|B|中文",
        ["purchaseIntent.digest"] = "bba546183eccf62004c67e4c2c0957843f4b67e9bac7999a57b81e8c8fdd90a4",
        ["purchaseIntent.selectionJson"] = "{\"color\":\"红色&\\\"\",\"size\":\"L<大>\"}",
        ["seed.redeemCodeContents"] = "[{\"Count\":1,\"ItemId\":10001,\"Id\":\"31950207482437\",\"Star\":0}]",
        ["seed.remoteConfigModes"] = "{\"formal\":{}}",
        ["seed.rewardTemplateItems"] = "[{\"Count\":1,\"ItemId\":10001,\"Id\":\"31950207482437\",\"Star\":0}]",
        ["seed.webShopItems"] = "[{\"Count\":1,\"ItemId\":10001,\"Id\":\"31950207482437\",\"Star\":0}]",
        ["serverConfig.md5"] = "56f8348ccb6564588f8b9046f6866a56",
        ["serverConfig.normalized"] = "{\"b\":1,\"a\":\"\\u4E2D\\u6587\\u003C\\u0022\\u503C\\u0022\\u003E\",\"arr\":[1,2.5,null,true,\"\\u4E2D\"],\"big\":9007199254740993,\"esc\":\"\\u003Cb\\u003E\"}",
        ["serverParameters.merged"] = "{\"MaxPlayer\":\"200\",\"\\u533A\\u57DF\":\"\\u003C\\u503C\\u003E\\u0026\\u0022\",\"Empty\":\"\",\"Note\":\"\\u65B0\"}",
        ["serverParameters.parseBlank"] = "0",
        ["serverParameters.parseCaseSensitive"] = "A=1|b=2",
        ["ses.parse"] = "玩家<中文>&\"|654321|10",
        ["ses.parseUpperKeys"] = "null",
        ["ses.templateData"] = "{\"username\":\"\\u73A9\\u5BB6\\u003C\\u4E2D\\u6587\\u003E\\u0026\\u0022\",\"verification_code\":\"654321\",\"expiry_minutes\":\"10\"}",
        ["ses.templateDataDefault"] = "{\"username\":null,\"verification_code\":null,\"expiry_minutes\":\"5\"}",
        ["shape.accountDeletedMessage"] = "{\"event\":\"account.deleted\",\"userId\":5,\"account\":\"\\u8D26\\u53F7\\u003Cb\\u003E\\u0026\\u0022\"}",
        ["shape.archiveBranches"] = "{\"Energy\":[\"a\",\"\\u4E2D\\u6587\"],\"Board\":[]}",
        ["shape.cursorLikeList"] = "[1,9007199254740993,-5]",
        ["shape.grantPlan"] = "{\"IdentityIds\":{\"user_entity\":[1,9007199254740993]},\"Roles\":[{\"SourceId\":7,\"TemplateId\":8,\"PlatformMenuIds\":[3,1],\"RemovedMenuIds\":[],\"ApplicationMenuIds\":[],\"UserIds\":[]}],\"ExistingMemberships\":[\"1/2/3\",\"\\u4E2D\\u6587\"]}",
        ["shape.longIdentifierConverter"] = "{\"Id\":\"9007199254740993\",\"OwnerId\":\"5\",\"Count\":3,\"ApplicationId\":\"1300000000001\"}",
        ["shape.membershipRevokedMessage"] = "{\"event\":\"membership.revoked\",\"userId\":5,\"account\":\"\\u8D26\\u53F7\",\"roleIds\":[9,3]}",
        ["shape.migrationFailureReport"] = "{\"Mode\":\"verify\",\"CanSwitch\":false,\"Failure\":\"InvalidOperationException\",\"Transaction\":\"\\u7ED3\\u679C\\u672A\\u786E\\u8BA4\\uFF1B\\u5FC5\\u987B\\u4F7F\\u7528 verify \\u786E\\u8BA4\\u5B8C\\u6210\\u6807\\u8BB0\\u3002\"}",
        ["shape.qualificationKeyArray"] = "[\"1300000000001\",\"sandbox\",\"1001\",\"3001\",\"2001\",\"premiumBattlepass\",null]",
        ["shape.sessionConfig"] = "{\"same\":{\"md5\":\"m-1\"},\"full\":{\"md5\":\"m-2\",\"config\":{\"a\":1,\"b\":\"\\u4E2D\\u6587\\u003C\",\"nested\":[1.5,true,null]}}}",
        ["shape.specialFloats"] = "{\"Value\":\"NaN\",\"Positive\":\"Infinity\",\"Negative\":\"-Infinity\",\"Single\":\"NaN\"}",
        ["shape.stringEnum"] = "{\"Day\":\"Monday\"}",
        ["shape.wechatAttachment"] = "{\"playerId\":\"3001\",\"AreaId\":1,\"OrderId\":\"PO-\\u003C\\u8BA2\\u5355\\u003E\\u0026\\u0022\"}",
        ["shape.wechatCodeUrl"] = "{\"codeUrl\":\"weixin://wxpay/bizpayurl?pr=\\u003C\\u4E2D\\u6587\\u003E\\u0026x=\\u00221\\u0022\"}",
        ["xsolla.transaction"] = "123456789012345|PO-外部\"<b>|3001|玩家<名字>|done|12.34|CNY|1|sku-中文|金币|2026-12-19T10:00:00.0000000+08:00|2026-12-19T02:00:00.0000000Z|True",
        ["xsolla.transactions"] = "2|2|PO-外部\"<b>|2|",
    };


    [Fact]
    public async Task FulfillmentProtocol_BytesArePinned()
    {
        await AssertPinnedAsync("fulfillment.");
    }

    [Fact]
    public async Task PurchaseOrderCursor_BytesArePinned()
    {
        await AssertPinnedAsync("cursor.");
    }

    [Fact]
    public async Task WeChatMiniGame_SignatureInputsArePinned()
    {
        await AssertPinnedAsync("minigame.");
    }

    [Fact]
    public async Task Apple_WireIsPinned()
    {
        await AssertPinnedAsync("apple.");
        await AssertPinnedAsync("appstore.");
    }

    [Fact]
    public async Task Xsolla_WireIsPinned()
    {
        await AssertPinnedAsync("xsolla.");
    }

    [Fact]
    public async Task TencentSes_TemplateDataIsPinned()
    {
        await AssertPinnedAsync("ses.");
    }

    [Fact]
    public async Task ServerParameters_AndOnlineProjection_ArePinned()
    {
        await AssertPinnedAsync("serverParameters.");
        await AssertPinnedAsync("online.");
    }

    [Fact]
    public async Task DigestInputs_ArePinned()
    {
        await AssertPinnedAsync("serverConfig.");
        await AssertPinnedAsync("featureSwitch.");
        await AssertPinnedAsync("purchaseIntent.");
        await AssertPinnedAsync("catalog.");
        await AssertPinnedAsync("ownershipScopeMap");
        await AssertPinnedAsync("fileService.");
    }

    [Fact]
    public async Task PlatformConfig_AndSeedData_ArePinned()
    {
        await AssertPinnedAsync("platformConfig.");
        await AssertPinnedAsync("seed.");
    }

    [Fact]
    public async Task MiddlewareRejections_ArePinned()
    {
        await AssertPinnedAsync("middleware.");
    }

    [Fact]
    public async Task AuditAndLogSnippets_ArePinned()
    {
        await AssertPinnedAsync("audit.");
        await AssertPinnedAsync("advertisement.");
        await AssertPinnedAsync("logRedactor.");
    }

    [Fact]
    public async Task EveryCapturedPinHasAnExpectation()
    {
        var actual = await CaptureAsync();
        var missing = actual.Keys.Where(key => !Expected.ContainsKey(key)).Order(StringComparer.Ordinal).ToList();
        var stale = Expected.Keys.Where(key => !actual.ContainsKey(key)).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "采样到但未固定期望值的键：" + string.Join(", ", missing));
        Assert.True(stale.Count == 0, "期望值里有但采样不到的键（陈旧条目）：" + string.Join(", ", stale));
    }

    /// <summary>无法离线驱动真实代码路径的内联片段（SDK 客户端需真实建连或依赖数据库）：期望值抄录自旧代码同形表达式，
    /// 这里用迁移后的等价写法（JsonHelper + 原选项）复算，证明两种写法对同形输入逐字节相同。</summary>
    [Fact]
    public void InlineShapes_MigratedCallsReproduceThePinnedBytes()
    {
        Assert.Equal(Expected["shape.wechatAttachment"], JsonHelper.Serialize(new { playerId = "3001", AreaId = 1L, OrderId = "PO-<订单>&\"", }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.wechatCodeUrl"], JsonHelper.Serialize(new { codeUrl = "weixin://wxpay/bizpayurl?pr=<中文>&x=\"1\"", }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.sessionConfig"], JsonHelper.Serialize(SessionConfig(), JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.qualificationKeyArray"], JsonHelper.Serialize(new[] { "1300000000001", "sandbox", "1001", "3001", "2001", "premiumBattlepass", null, }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.accountDeletedMessage"], JsonHelper.Serialize(new { @event = "account.deleted", userId = 5L, account = "账号<b>&\"", }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.membershipRevokedMessage"], JsonHelper.Serialize(new { @event = "membership.revoked", userId = 5L, account = "账号", roleIds = new long[] { 9, 3, }, }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.migrationFailureReport"], JsonHelper.Serialize(new { Mode = "verify", CanSwitch = false, Failure = "InvalidOperationException", Transaction = "结果未确认；必须使用 verify 确认完成标记。", }, JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.grantPlan"], JsonHelper.Serialize(GrantPlan(), JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.archiveBranches"], JsonHelper.Serialize(ArchiveBranches(), JsonSerializerOptions.Default));
        Assert.Equal(Expected["shape.cursorLikeList"], JsonHelper.Serialize(new List<long> { 1, 9007199254740993, -5, }, JsonSerializerOptions.Default));
        // 特殊浮点与转换器（Foundation 默认拷贝选项里的浮点转换器、枚举字符串转换器、long Id 字符串化）
        Assert.Equal(Expected["shape.specialFloats"], JsonHelper.Serialize(new { Value = double.NaN, Positive = double.PositiveInfinity, Negative = double.NegativeInfinity, Single = float.NaN, }, JsonSerializerOptionsProvider.Embedded));
        Assert.Equal(Expected["shape.stringEnum"], JsonHelper.Serialize(new { Day = DayOfWeek.Monday, }, JsonSerializerOptionsProvider.Embedded));
        Assert.Equal(Expected["shape.longIdentifierConverter"], JsonHelper.Serialize(new { Id = 9007199254740993L, OwnerId = 5L, Count = 3, ApplicationId = 1300000000001L, }, JsonSerializerOptionsProvider.Embedded));
    }

    private static IReadOnlyDictionary<string, string>? captured;

    private static Dictionary<string, object> SessionConfig()
    {
        return new Dictionary<string, object>
        {
            ["same"] = new Dictionary<string, string> { ["md5"] = "m-1", },
            ["full"] = new Dictionary<string, object>
            {
                ["md5"] = "m-2",
                ["config"] = JsonSerializer.SerializeToElement(new { a = 1, b = "中文<", nested = new[] { 1.5, true, (object?)null, }, }),
            },
        };
    }

    private static OwnershipGrantMigration.GrantPlan GrantPlan()
    {
        return new OwnershipGrantMigration.GrantPlan
        {
            IdentityIds = { ["user_entity"] = new List<long> { 1, 9007199254740993 }, },
            Roles = { new OwnershipGrantMigration.RolePlan { SourceId = 7, TemplateId = 8, PlatformMenuIds = { 3, 1 }, } },
            ExistingMemberships = { "1/2/3", "中文", },
        };
    }

    private static Dictionary<string, List<string>> ArchiveBranches()
    {
        return new Dictionary<string, List<string>> { ["Energy"] = new List<string> { "a", "中文", }, ["Board"] = new List<string>(), };
    }

    private static async Task AssertPinnedAsync(string prefix)
    {
        var actual = await CaptureAsync();
        var pinned = Expected.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(pinned);
        foreach (var pair in pinned)
        {
            Assert.True(actual.TryGetValue(pair.Key, out var value), "采样缺少键：" + pair.Key);
            Assert.True(string.Equals(pair.Value, value, StringComparison.Ordinal), pair.Key + " 字节变化\n期望(迁移前): " + pair.Value + "\n实际(当前): " + value);
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>> CaptureAsync()
    {
        captured ??= await JsonHelperMigrationWirePins.CaptureAsync();
        return captured!;
    }
}
