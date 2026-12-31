using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;
using GameFrameX.Payment.WechatMiniGame;
using Microsoft.AspNetCore.WebUtilities;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class WeChatMiniGameQueryTests
{
    [Theory]
    [InlineData("openid-1", "lookupDisabled", 0)]
    [InlineData("openid-1", "paidAwaitingAmountEvidence", 2)]
    [InlineData("other-player", "payerUnavailable", 0)]
    public async Task Lookup_RecordsEvidenceOnce_AndWaitsForVerifiedNotification(string openId, string observation, int requests)
    {
        using (var db = new ClientApiTestDb())
        {
            await GamePlayerOrderTestContext.SeedAsync(db);
            var order = await WeChatMiniGameDeliveryTests.CreateOrderAsync(db);
            await db.MainDb.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.ExpiresAt == 1).Where(row => row.Id == order.Id).ExecuteCommandAsync();
            var channel = WeChatMiniGameDeliveryTests.Options(applicationId: db.TestApplication.Id);
            var contract = Microsoft.Extensions.Options.Options.Create(new GamePlayerOrderOptions { PaymentReviewQueue = "fixture-review", PaymentReviewAfterSeconds = 90, WeChatMiniGames = { channel } });
            var http = new ClientApiRecordingHttpHandler();
            http.SetJson("/cgi-bin/token", "{\"access_token\":\"offline\"}");
            http.SetJson("/wxa/game/queryorderinfo", JsonSerializer.Serialize(new { errcode = 0, out_trade_no = order.OrderId, product_id = order.ProductId, pay_state = 2, transaction_id = "fixture-observed-transaction", pay_finish_time = order.CreatedTime }));
            var lookup = new WeChatMiniGameOrderLookup(db.MainDb, contract, new WeChatMiniGameOptionsProvider(contract.Value),
                new WeChatMiniGameDeliveryTests.StubSessionStore("fixture-session", openId), new WeChatMiniGameHttpOrderQueryClient(
                    new ClientApiTestHttpClientFactory(http), "https://offline.invalid"), TimeProvider.System);
            channel.EnableOrderLookup = observation != "lookupDisabled";
            await lookup.RunAsync(default);
            await lookup.RunAsync(default);
            var stored = await db.MainDb.Queryable<GamePlayerOrderEntity>().SingleAsync(row => row.Id == order.Id);
            Assert.Equal(requests, http.RequestUris.Count);
            Assert.Equal(observation, stored.ChannelQueryObservation);
            if (!channel.EnableOrderLookup)
            {
                Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.Voided, stored.Status);
                Assert.Empty(http.RequestUris);
                Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
                return;
            }

            Assert.Equal("fixture-review", stored.PaymentReviewOwner);
            Assert.Equal(91, stored.PaymentReviewDueAt);
            Assert.Equal(requests > 0 ? "fixture-observed-transaction" : null, stored.ObservedChannelTransactionId);
            Assert.Equal(requests > 0 ? order.CreatedTime : (long?)null, stored.ObservedChannelPaidAt);
            Assert.Equal(Entity.Enum.GamePlayerOrderStatusEnum.Unpaid, stored.Status);
            Assert.Equal(0, await db.MainDb.Queryable<GamePlayerOrderFulfillmentEntity>().CountAsync());
        }
    }

    [Theory]
    [InlineData("PO-local", true)]
    [InlineData("PO-other", false)]
    public async Task Query_UsesPlayerSessionSignatureAndChecksProviderOrder(string providerOrder, bool success)
    {
        var http = new ClientApiRecordingHttpHandler();
        http.SetJson("/cgi-bin/token", "{\"access_token\":\"fixture-token\",\"expires_in\":7200}");
        http.SetJson("/wxa/game/queryorderinfo", JsonSerializer.Serialize(new { errcode = 0, out_trade_no = providerOrder, product_id = "100121", pay_state = 2, deliver_state = 1 }));
        var client = new WeChatMiniGameHttpOrderQueryClient(new ClientApiTestHttpClientFactory(http), "https://offline.invalid");
        var session = new WeChatMiniGameSession { OpenId = "test-account", SessionKey = "test-player-secret" };
        var options = WeChatMiniGameDeliveryTests.Options();
        var result = await client.QueryAsync(options, session, "PO-local", default);
        Assert.Equal(success, result.Success);
        Assert.Equal(2, http.RequestUris.Count);
        var query = QueryHelpers.ParseQuery(new Uri(http.RequestUris.Last()).Query);
        var body = http.RequestBodies.Last();

        string Mac(string key, string value)
        {
            return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
        }

        Assert.Equal(Mac(session.SessionKey, body), query["signature"].ToString());
        Assert.Equal(Mac(options.AppKey, "/wxa/game/queryorderinfo&" + body), query["pay_sig"].ToString());
    }
}