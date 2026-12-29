using GameFrameX.Application.CommerceCenter.GameOrder.Fulfillment;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

public sealed partial class PurchaseOrderService
{
    internal async Task<GameOrderEntity?> FindReceiptOrderAsync(long applicationId, long packageId, long userId, string orderId, bool report = false)
    {
        if (string.IsNullOrWhiteSpace(orderId) ||
            await _database.Queryable<GamePurchaseOrderPolicyEntity>().AnyAsync(policy => policy.ApplicationId == applicationId))
        {
            return null;
        }
        var account = userId.ToString(CultureInfo.InvariantCulture);
        var orders = await _database.Queryable<GameOrderEntity>()
            .Where(row => !row.IsDirectPurchase && row.ApplicationId == applicationId && row.SourcePackageId == packageId &&
                row.AccountId == account && row.IsDeleted == false)
            .Where(row => row.OrderId == orderId || (report && row.ReportKey == orderId))
            .Take(2).ToListAsync();
        return orders.Count == 1 && await CommerceOwnership.OrderFactsMatchAsync(_database, orders[0]) ? orders[0] : null;
    }

    internal async Task<bool> RecordReportAsync(long applicationId, OrderPaymentReportRequest request)
    {
        var order = await FindReceiptOrderAsync(applicationId, request.PackageId, request.UserId, request.OrderId, true);
        var channel = request.PayChannel.ToString(CultureInfo.InvariantCulture);
        if (order == null || request.PayChannel <= 0 || order.PayChannel != channel ||
            (!string.IsNullOrEmpty(request.ProductId) && order.ProductId != request.ProductId))
        {
            return false;
        }
        var outcome = await new PurchaseOrderPaymentService(_database, _clock).ConfirmPaidAsync(applicationId, order.Environment,
            ReceiptFact(order, order.ProviderTransactionId ?? string.Empty) with
            {
                AmountMinor = request.RealMoney, Currency = request.Currency, Report = request,
            });
        return outcome.Result == ChannelTransactionResult.Duplicate && outcome.Order?.Id == order.Id;
    }

    internal async Task<bool> RecheckReceiptAsync(GameOrderEntity order)
    {
        var outcome = await new PurchaseOrderPaymentService(_database, _clock).ConfirmPaidAsync(order.ApplicationId, order.Environment,
            ReceiptFact(order, order.ProviderTransactionId ?? string.Empty) with
            {
                ReceiptReplay = true, AmountMinor = order.Amount, Currency = order.Currency ?? string.Empty,
            });
        return outcome.Result == ChannelTransactionResult.Duplicate && outcome.Order?.Id == order.Id;
    }

    internal async Task<bool> RecordReceiptAsync(GameOrderEntity order, GamePayVerifyResponse verification)
    {
        if (verification.State != GamePayVerifyState.Succeeded || string.IsNullOrWhiteSpace(verification.ProductId))
        {
            return false;
        }

        var outcome = await new PurchaseOrderPaymentService(_database, _clock).ConfirmPaidAsync(order.ApplicationId, order.Environment,
            ReceiptFact(order, verification.ProviderTransactionId) with
            {
                ProductId = verification.ProductId, AmountYuan = verification.PaidAmount,
                Currency = verification.Currency ?? string.Empty, ReceiptJson = verification.ReceiptJson,
            });
        return outcome.Order?.Id == order.Id && outcome.Result is ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate;
    }

    private static PurchaseOrderPaymentFact ReceiptFact(GameOrderEntity order, string transaction) => new()
    {
        Channel = order.PayChannel, MerchantScope = order.MerchantScope ?? string.Empty, SourcePackageId = order.SourcePackageId,
        EffectivePackageId = order.EffectivePackageId, OutTradeNo = order.OrderId, ProviderTransactionId = transaction,
        ReceiptAccount = order.AccountId,
    };
}
