using System.Globalization;
using System.Text.Json;
using GameFrameX.Application.CommerceCenter.GameOrder;
using GameFrameX.Core.Service.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Xsolla.Option;
using GameFrameX.Payment.Xsolla.Transaction;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>仅对到期且尚未确认支付的旧渠道订单对账。直连订单由对应的对账器负责。</summary>
internal sealed class LegacyPaymentExpiry
{
    private readonly ISqlSugarClient db;
    private readonly IHttpClientFactory clients;
    private readonly GameOrderShipService shipping;

    public LegacyPaymentExpiry(ISqlSugarClient db, IHttpClientFactory clients, GameOrderShipService shipping)
    {
        this.db = db;
        this.clients = clients;
        this.shipping = shipping;
    }

    internal async Task RunAsync(long now, CancellationToken token)
    {
        var expired = await db.Queryable<GameOrderEntity>()
            .Where(o => o.Status == OrderStatusEnum.Unpaid && o.IsDeleted == false && o.ExpiresAt > 0 && o.ExpiresAt <= now &&
                !SqlFunc.Subqueryable<GamePurchaseOrderEntity>().Where(p => p.GameOrderId == o.Id).Any())
            .OrderBy(o => o.ExpiresAt).Take(50).ToListAsync(token);
        foreach (var order in expired)
        {
            token.ThrowIfCancellationRequested();
            try { await ReconcileAsync(order, now); }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                LogHelper.Warning($"到期订单核对未完成 order={order.Id} type={error.GetType().Name}");
            }
        }
    }

    private async Task ReconcileAsync(GameOrderEntity order, long now)
    {
        var version = await db.Queryable<GamePaymentConfigVersionEntity>().FirstAsync(v =>
            v.Id == order.PaymentConfigVersionId && v.ApplicationId == order.ApplicationId && v.PackageId == order.EffectivePackageId &&
            v.PayChannel == order.PayChannel && v.IsSandbox == order.IsSandbox && v.RevokedTime == null);
        if (version == null) { LogHelper.Warning($"到期未付订单无可用原配置 order={order.Id}"); }
        else { if (order.PayChannel == "xsolla")
        {
            var plain = PaymentConfigCrypto.DecryptConfigJson(version.PayChannel, version.ConfigJson);
            if (PaymentVersions.Fingerprint(version.PayChannel, plain) != version.MerchantFingerprint)
                { throw new InvalidOperationException("原商户不匹配"); }
            var setting = JsonSerializer.Deserialize<XsollaPayOptionSetting>(plain, JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("缺少原商户配置");
            var external = order.Id.ToString(CultureInfo.InvariantCulture);
            using (var client = clients.CreateClient())
            {
                var response = await new TransactionManager().FindTransactionsByExternalIdAsync(client, external, setting, order.IsSandbox == true);
                if (response?.Transactions == null || response.Transactions.Count > 1)
                    { throw new InvalidOperationException("交易查询结果不明确"); }
                var trade = response.Transactions.SingleOrDefault();
                if (trade != null)
                {
                    if (trade.ExternalId != external || trade.IsSandbox != (order.IsSandbox == true) || trade.User.Id != order.PlayerId ||
                        trade.Amount.Amount * 100m != order.Amount || trade.Purchase.Items.Count != 1 ||
                        trade.Purchase.Items[0].Sku != order.Sku.ToString(CultureInfo.InvariantCulture) || trade.Purchase.Items[0].Quantity != 1)
                        { throw new InvalidOperationException("渠道交易不匹配"); }
                    if (TransactionManager.IsTransactionSuccessful(trade))
                    {
                        if (trade.TransactionId <= 0 || string.IsNullOrWhiteSpace(order.ProviderTransactionId))
                            { throw new InvalidOperationException("缺少渠道交易凭据"); }
                        var claimed = await db.Updateable<GameOrderEntity>().SetColumns(o => o.Status == OrderStatusEnum.NotShipped)
                            .Where(o => o.Id == order.Id && o.Status == OrderStatusEnum.Unpaid && o.PaymentConfigVersionId == version.Id)
                            .ExecuteCommandAsync();
                        if (claimed == 1) { await shipping.ShipAsync(order.Id, true, order.IsSandbox == true); }
                        return;
                    }
                    if (trade.Status is not ("canceled" or "rejected")) { throw new InvalidOperationException("渠道交易状态待核实"); }
                }
            }
        } }
        await db.Updateable<GameOrderEntity>().SetColumns(o => o.Status == OrderStatusEnum.Voided)
            .Where(o => o.Id == order.Id && o.Status == OrderStatusEnum.Unpaid && o.ExpiresAt <= now).ExecuteCommandAsync();
    }
}
