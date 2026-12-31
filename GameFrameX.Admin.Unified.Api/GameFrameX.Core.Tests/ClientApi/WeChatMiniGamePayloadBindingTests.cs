using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.WechatMiniGame;
using Xunit;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 微信小游戏支付载荷签发时的订单绑定（GamePlayerOrderChannelBinding）：条件更新随渠道迁出后由宿主执行，
/// 这里验证只有仍待支付且未过期的订单才会被绑定并签发，已过期、已关闭、已绑定其他付款人或落在其他商户作用域的订单一律返回 null。
/// 全部离线，会话与配置由夹具注入。
/// </summary>
public sealed class WeChatMiniGamePayloadBindingTests
{
    /// <summary>与 WeChatMiniGameDeliveryTests.Options() 写入的小游戏应用标识一致。</summary>
    private const string MiniGameApplicationIdentifier = "wxba5fad812f8e6fb9";

    [Fact]
    public async Task PayloadIssuer_BindsPendingOrder_AndReissuesForSamePayer()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await UnboundOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);

            var first = await Provider(db, options, "openid-1").CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None);
            var bound = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);

            Assert.NotNull(first);
            Assert.Equal(WeChatMiniGameSignature.PayerDigest(MiniGameApplicationIdentifier, "openid-1"), bound.ChannelPayerDigest);
            Assert.Equal(options.MerchantScope, bound.MerchantScope);

            var repeated = await Provider(db, options, "openid-1").CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(bound), new HttpClient(), CancellationToken.None);

            Assert.NotNull(repeated);
            Assert.Equal(first!.Value.GetRawText(), repeated!.Value.GetRawText());
        }
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("closed")]
    public async Task PayloadIssuer_RefusesExpiredOrClosedOrder_WithoutBinding(string scenario)
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await UnboundOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            if (scenario == "expired")
            {
                await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.ExpiresAt == 1).Where(row => row.Id == order.Id).ExecuteCommandAsync();
            }
            else
            {
                await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.Status == GameFrameX.Entity.Enum.GamePlayerOrderStatusEnum.Voided)
                    .Where(row => row.Id == order.Id).ExecuteCommandAsync();
            }

            var payload = await Provider(db, options, "openid-1").CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None);

            Assert.Null(payload);
            var stored = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
            Assert.Null(stored.ChannelPayerDigest);
            Assert.Equal(options.MerchantScope, stored.MerchantScope);
        }
    }

    [Fact]
    public async Task PayloadIssuer_RefusesOrderAlreadyBoundToAnotherPayer()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var options = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            var digest = WeChatMiniGameSignature.PayerDigest(MiniGameApplicationIdentifier, "openid-1");
            Assert.Equal(digest, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id)).ChannelPayerDigest);

            var payload = await Provider(db, options, "openid-2").CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None);

            Assert.Null(payload);
            Assert.Equal(digest, (await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id)).ChannelPayerDigest);
        }
    }

    [Fact]
    public async Task PayloadIssuer_RefusesOrderBoundUnderAnotherMerchantScope()
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            var otherMerchant = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            otherMerchant.OfferId = "offer-2-other";

            var payload = await Provider(db, otherMerchant, "openid-1").CreatePayloadAsync(GamePlayerOrderPaymentMapper.ToContract(order), new HttpClient(), CancellationToken.None);

            Assert.Null(payload);
        }
    }

    /// <summary>建单后只清掉签发时写入的付款人摘要，保留建单商户，得到一笔待支付、未过期的未绑定订单。</summary>
    private static async Task<GamePlayerOrderEntity> UnboundOrderAsync(ClientApiTestDb db)
    {
        var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
        await db.MainDb.Updateable<GamePlayerOrderEntity>()
            .SetColumns(row => new GamePlayerOrderEntity { ChannelPayerDigest = null })
            .Where(row => row.Id == order.Id).ExecuteCommandAsync();
        return await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
    }

    private static WeChatMiniGamePaymentPayloadProvider Provider(ClientApiTestDb db, WeChatMiniGameOptions options, string openId)
    {
        return new WeChatMiniGamePaymentPayloadProvider(new WeChatMiniGameDeliveryTests.StubOptionsProvider(options),
            new WeChatMiniGameDeliveryTests.StubSessionStore("session-key", openId), new GamePlayerOrderChannelBinding(db.MainDb));
    }
}
