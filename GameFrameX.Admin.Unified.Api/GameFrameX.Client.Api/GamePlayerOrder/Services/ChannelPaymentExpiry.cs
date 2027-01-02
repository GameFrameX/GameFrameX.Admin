using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Transaction;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>处理到期未付订单，微信小游戏仅依赖支付通知确认交易。</summary>
internal sealed class ChannelPaymentExpiry
{
    private readonly ISqlSugarClient db;
    private readonly IHttpClientFactory clients;
    private readonly GamePlayerOrderFulfillmentDispatcher dispatcher;

    public ChannelPaymentExpiry(ISqlSugarClient db, IHttpClientFactory clients, GamePlayerOrderFulfillmentDispatcher dispatcher)
    {
        this.db = db;
        this.clients = clients;
        this.dispatcher = dispatcher;
    }

    internal async Task RunAsync(long now, CancellationToken token)
    {
        var expired = await db.Queryable<GamePlayerOrderEntity>()
            .Where(o => o.Status == GamePlayerOrderStatusEnum.Unpaid && o.IsDeleted == false && o.ExpiresAt > 0 && o.ExpiresAt <= now &&
                        ((!o.IsDirectPurchase && o.PayChannel != "wechatminigame") ||
                         (o.PayChannel == "wechatminigame" && o.ObservedChannelTransactionId == null)))
            .OrderBy(o => o.ExpiresAt).Take(50).ToListAsync(token);
        foreach (var order in expired)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                await ReconcileAsync(order, now);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                LogHelper.Warning($"到期订单核对未完成 order={order.Id} type={error.GetType().Name}");
            }
        }
    }

    private async Task ReconcileAsync(GamePlayerOrderEntity order, long now)
    {
        if (order.PayChannel == "xsolla")
        {
            var version = await db.Queryable<GamePaymentConfigVersionEntity>().FirstAsync(v =>
                v.Id == order.PaymentConfigVersionId && v.ApplicationId == order.ApplicationId && v.PackageId == order.EffectivePackageId &&
                v.PayChannel == order.PayChannel && v.IsSandbox == order.IsSandbox && v.RevokedTime == null);
            if (version == null)
            {
                LogHelper.Warning($"到期未付订单无可用原配置 order={order.Id}");
                return;
            }

            var plain = PaymentConfigCrypto.DecryptConfigJson(version.PayChannel, version.ConfigJson);
            if (PaymentVersions.Fingerprint(version.PayChannel, plain) != version.MerchantFingerprint)
            {
                throw new InvalidOperationException("原商户不匹配");
            }

            var setting = JsonHelper.Deserialize<XsollaPayOptionSetting>(plain, JsonSerializerOptions.Web)
                          ?? throw new InvalidOperationException("缺少原商户配置");
            var external = order.Id.ToString(CultureInfo.InvariantCulture);
            using (var client = clients.CreateClient())
            {
                var response = await new TransactionManager().FindTransactionsByExternalIdAsync(client, external, setting, order.IsSandbox == true);
                if (response?.Transactions == null || response.Transactions.Count > 1)
                {
                    throw new InvalidOperationException("交易查询结果不明确");
                }

                var trade = response.Transactions.SingleOrDefault();
                if (trade != null)
                {
                    if (trade.ExternalId != external || trade.IsSandbox != (order.IsSandbox == true) || trade.User.Id != order.PlayerId ||
                        trade.Purchase.Items.Count != 1 ||
                        trade.Purchase.Items[0].Sku != order.ProductId || trade.Purchase.Items[0].Quantity != 1)
                    {
                        throw new InvalidOperationException("渠道交易不匹配");
                    }

                    if (TransactionManager.IsTransactionSuccessful(trade))
                    {
                        if (trade.TransactionId <= 0 || string.IsNullOrWhiteSpace(order.ProviderTransactionId))
                        {
                            throw new InvalidOperationException("缺少渠道交易凭据");
                        }

                        // Xsolla 通知使用原渠道订单号为交易键，查询的 transaction_id 另行留档。
                        var outcome = await new GamePlayerOrderPaymentService(db, TimeProvider.System).ConfirmPaidAsync(
                            order.ApplicationId, order.Environment, new GamePlayerOrderPaymentFact
                            {
                                Channel = "xsolla", MerchantScope = order.MerchantScope ?? string.Empty,
                                SourcePackageId = order.SourcePackageId, EffectivePackageId = version.PackageId,
                                RequiredConfigVersion = version.Id, ProviderTransactionId = order.ProviderTransactionId,
                                OutTradeNo = order.OrderId, AmountYuan = trade.Amount.Amount, Currency = trade.Amount.Currency,
                                RawPayloadJson = JsonHelper.Serialize(new { trade.TransactionId, trade.ExternalId, trade.Amount })
                            });
                        if (outcome.Order?.Id == order.Id && outcome.Result is ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate)
                        {
                            await dispatcher.DeliverAsync(order.Id);
                        }

                        return;
                    }

                    if (trade.Status is not ("canceled" or "rejected"))
                    {
                        throw new InvalidOperationException("渠道交易状态待核实");
                    }
                }
            }
        }

        await db.Updateable<GamePlayerOrderEntity>().SetColumns(o => o.Status == GamePlayerOrderStatusEnum.Voided)
            .Where(o => o.Id == order.Id && o.Status == GamePlayerOrderStatusEnum.Unpaid && o.ExpiresAt <= now).ExecuteCommandAsync();
    }
}