using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;
using GameFrameX.Client.Api.Integrations.Payment;
using GameFrameX.Client.Api.Services;
using GameFrameX.Client.Api.Services.PayVerification;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

public sealed class GamePlayerOrderReceiptService
{
    private readonly ISqlSugarClient database;
    private readonly TimeProvider clock;

    public GamePlayerOrderReceiptService(ISqlSugarClient database, TimeProvider clock)
    {
        this.database = database;
        this.clock = clock;
    }

    internal async Task<GamePlayerOrderEntity?> FindReceiptOrderAsync(long applicationId, long packageId, long userId, string orderId, bool report = false)
    {
        if (string.IsNullOrWhiteSpace(orderId) ||
            await database.Queryable<GamePlayerOrderPolicyEntity>().AnyAsync(policy => policy.ApplicationId == applicationId))
        {
            return null;
        }

        var account = userId.ToString(CultureInfo.InvariantCulture);
        var orders = await database.Queryable<GamePlayerOrderEntity>()
            .Where(row => !row.IsDirectPurchase && row.ApplicationId == applicationId && row.SourcePackageId == packageId &&
                          row.AccountId == account && row.IsDeleted == false)
            .Where(row => row.OrderId == orderId || (report && row.ReportKey == orderId))
            .Take(2).ToListAsync();
        return orders.Count == 1 && await CommerceOwnership.OrderFactsMatchAsync(database, orders[0]) ? orders[0] : null;
    }

    internal async Task<bool> RecordReportAsync(long applicationId, GamePlayerOrderReportRequest request)
    {
        var order = await FindReceiptOrderAsync(applicationId, request.PackageId, request.UserId, request.OrderId, true);
        var channel = request.PayChannel.ToString(CultureInfo.InvariantCulture);
        if (order == null || request.PayChannel <= 0 || order.PayChannel != channel ||
            (!string.IsNullOrEmpty(request.ProductId) && order.ProductId != request.ProductId))
        {
            return false;
        }

        var outcome = await new GamePlayerOrderPaymentService(database, clock).ConfirmPaidAsync(applicationId, order.Environment,
            ReceiptFact(order, order.ProviderTransactionId ?? string.Empty) with
            {
                AmountMinor = request.RealMoney, Currency = request.Currency, Report = new GamePlayerOrderPaymentReport(request.OrderId, request.PackageId, request.Level, request.StrScene)
            });
        return outcome.Result == ChannelTransactionResult.Duplicate && outcome.Order?.Id == order.Id;
    }

    internal async Task<bool> RecheckReceiptAsync(GamePlayerOrderEntity order)
    {
        var outcome = await new GamePlayerOrderPaymentService(database, clock).ConfirmPaidAsync(order.ApplicationId, order.Environment,
            ReceiptFact(order, order.ProviderTransactionId ?? string.Empty) with
            {
                ReceiptReplay = true, AmountMinor = order.Amount, Currency = order.Currency ?? string.Empty
            });
        return outcome.Result == ChannelTransactionResult.Duplicate && outcome.Order?.Id == order.Id;
    }

    internal async Task<bool> RecordReceiptAsync(GamePlayerOrderEntity order, GamePayVerifyResponse verification)
    {
        if (verification.State != GamePayVerifyState.Succeeded || string.IsNullOrWhiteSpace(verification.ProductId))
        {
            return false;
        }

        var outcome = await new GamePlayerOrderPaymentService(database, clock).ConfirmPaidAsync(order.ApplicationId, order.Environment,
            ReceiptFact(order, verification.ProviderTransactionId) with
            {
                ProductId = verification.ProductId, AmountYuan = verification.PaidAmount,
                Currency = verification.Currency ?? string.Empty, ReceiptJson = verification.ReceiptJson
            });
        return outcome.Order?.Id == order.Id && outcome.Result is ChannelTransactionResult.Confirmed or ChannelTransactionResult.Duplicate;
    }

    private static GamePlayerOrderPaymentFact ReceiptFact(GamePlayerOrderEntity order, string transaction)
    {
        return new GamePlayerOrderPaymentFact
        {
            Channel = order.PayChannel, MerchantScope = order.MerchantScope ?? string.Empty, SourcePackageId = order.SourcePackageId,
            EffectivePackageId = order.EffectivePackageId, OutTradeNo = order.OrderId, ProviderTransactionId = transaction,
            ReceiptAccount = order.AccountId
        };
    }
}