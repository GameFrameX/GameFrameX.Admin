using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Globalization;
using GameFrameX.Client.Api.GamePlayerOrder.Services;
using GameFrameX.Entity.Business.Game;
using Microsoft.Extensions.Options;
using SqlSugar;
using GameFrameX.Payment.WechatMiniGame;

namespace GameFrameX.Client.Api.GamePlayerOrder.WeChatMiniGame;

/// <summary>对到期但尚未收到支付通知的已签发订单做限频核对。查询不提供实付金额，查询结果不能入账或发货。</summary>
public sealed class WeChatMiniGameOrderLookup
{
    private readonly ISqlSugarClient _database;
    private readonly IOptions<GamePlayerOrderOptions> _contract;
    private readonly IWeChatMiniGameOptionsProvider _optionsProvider;
    private readonly IWeChatMiniGameSessionStore _sessions;
    private readonly IWeChatMiniGameOrderQueryClient _client;
    private readonly TimeProvider _clock;

    /// <summary>初始化微信订单核对依赖。</summary>
    public WeChatMiniGameOrderLookup(ISqlSugarClient database, IOptions<GamePlayerOrderOptions> contract,
        IWeChatMiniGameOptionsProvider optionsProvider, IWeChatMiniGameSessionStore sessions, IWeChatMiniGameOrderQueryClient client, TimeProvider clock)
    {
        _database = database;
        _contract = contract;
        _optionsProvider = optionsProvider;
        _sessions = sessions;
        _client = client;
        _clock = clock;
    }

    /// <summary>每个已启用的明确应用与环境至多领取八笔。多实例以原状态和核对时间竞争领取。</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().ToUnixTimeSeconds();
        var retryBefore = now - 900;
        {
            var orders = await _database.Queryable<GamePlayerOrderEntity>().Where(order =>
                    order.PayChannel == "wechatminigame" &&
                    order.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid && order.ExpiresAt <= now &&
                    (order.LastChannelQueryAt == null || order.LastChannelQueryAt < retryBefore))
                .OrderBy(order => order.LastChannelQueryAt ?? 0).OrderBy(order => order.Id).Take(8).ToListAsync(cancellationToken);
            foreach (var order in orders)
            {
                var options = order.ChannelConfigRevision is > 0 && order.ChannelConfigRevision == order.PaymentConfigVersionId
                    ? _optionsProvider.FindBound(order.ApplicationId, order.SourcePackageId, order.EffectivePackageId,
                        order.Environment, order.ChannelConfigRevision)
                    : null;

                var claimed = await _database.Updateable<GamePlayerOrderEntity>().SetColumns(row => row.LastChannelQueryAt == now)
                    .Where(row => row.Id == order.Id && row.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid &&
                                  (row.LastChannelQueryAt == null || row.LastChannelQueryAt < retryBefore)).ExecuteCommandAsync(cancellationToken);
                if (claimed != 1)
                {
                    continue;
                }

                if (options == null || !options.EnableOrderLookup)
                {
                    if (options == null)
                    {
                        LogHelper.Warning($"小游戏到期未付订单原配置不可用 order={order.Id}");
                    }

                    await CloseUnpaidAsync(order, now, options == null ? "configUnavailable" : "lookupDisabled");
                    continue;
                }

                if (order.ChannelPayerDigest == null)
                {
                    // No payload was issued. A concurrent issuer must still see a payable, unexpired order.
                    await _database.Updateable<GamePlayerOrderEntity>().SetColumns(row => new GamePlayerOrderEntity
                        {
                            Status = Entity.Enum.GamePlayerOrderStatusEnum.Voided, ChannelQueryObservation = "expiredBeforePayload", UpdateTime = now
                        })
                        .Where(row => row.Id == order.Id && row.ChannelPayerDigest == null && row.LastChannelQueryAt == now &&
                                      row.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid).ExecuteCommandAsync(cancellationToken);
                    continue;
                }

                var reviewQueue = _contract.Value.PaymentReviewQueue;
                var reviewDueAt = order.ExpiresAt + Math.Max(1, _contract.Value.PaymentReviewAfterSeconds);
                var observation = await ObserveAsync(options, order, cancellationToken);
                if (observation.Status == "observedUnpaid")
                {
                    await CloseUnpaidAsync(order, now, observation.Status);
                    continue;
                }

                if (reviewQueue is { Length: > 64 })
                {
                    throw new InvalidOperationException("PaymentReviewQueue 不能超过 64 个字符");
                }

                await _database.Updateable<GamePlayerOrderEntity>().SetColumns(row => new GamePlayerOrderEntity
                    {
                        ChannelQueryObservation = observation.Status,
                        ObservedChannelTransactionId = row.ObservedChannelTransactionId ?? observation.TransactionId,
                        ObservedChannelPaidAt = row.ObservedChannelPaidAt ?? observation.PaidAt, PaymentReviewOwner = reviewQueue,
                        PaymentReviewDueAt = row.PaymentReviewDueAt ?? reviewDueAt
                    })
                    .Where(row => row.Id == order.Id && row.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid &&
                                  row.LastChannelQueryAt == now).ExecuteCommandAsync(cancellationToken);
            }
        }
    }

    private Task<int> CloseUnpaidAsync(GamePlayerOrderEntity order, long now, string reason)
    {
        return _database.Updateable<GamePlayerOrderEntity>().SetColumns(row => new GamePlayerOrderEntity
            {
                Status = Entity.Enum.GamePlayerOrderStatusEnum.Voided, ChannelQueryObservation = reason, UpdateTime = now
            })
            .Where(row => row.Id == order.Id && row.Status == Entity.Enum.GamePlayerOrderStatusEnum.Unpaid &&
                          row.LastChannelQueryAt == now && row.ExpiresAt <= now && row.ObservedChannelTransactionId == null).ExecuteCommandAsync();
    }

    private sealed record Observation(string Status, string? TransactionId = null, long? PaidAt = null);

    private async Task<Observation> ObserveAsync(WeChatMiniGameOptions options, GamePlayerOrderEntity order, CancellationToken cancellationToken)
    {
        if (!long.TryParse(order.AccountId, NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
        {
            return new Observation("accountUnavailable");
        }

        if (order.MerchantScope != options.MerchantScope)
        {
            return new Observation("merchantUnavailable");
        }

        var session = await _sessions.FindLatestAsync(order.ApplicationId, order.SourcePackageId, options.AppId, userId, cancellationToken);
        if (session == null || string.IsNullOrEmpty(session.SessionKey) || string.IsNullOrEmpty(session.OpenId) ||
            WeChatMiniGameSignature.PayerDigest(options.AppId, session.OpenId) != order.ChannelPayerDigest)
        {
            return new Observation("payerUnavailable");
        }

        var response = await _client.QueryAsync(options, session, order.OrderId, cancellationToken);
        if (!response.Success)
        {
            return new Observation("queryUnconfirmed");
        }

        if (response.ProductId != order.ProductId)
        {
            return new Observation("productMismatch");
        }

        return response.PayState switch
        {
            1 => new Observation("observedUnpaid"),
            2 when response.TransactionId.Length is > 0 and <= 128 && response.PayFinishTime >= order.CreatedTime &&
                   response.PayFinishTime <= _clock.GetUtcNow().ToUnixTimeSeconds()
                => new Observation("paidAwaitingAmountEvidence", response.TransactionId, response.PayFinishTime),
            2 => new Observation("paidAwaitingAmountEvidence"),
            _ => new Observation("stateUnconfirmed")
        };
    }
}