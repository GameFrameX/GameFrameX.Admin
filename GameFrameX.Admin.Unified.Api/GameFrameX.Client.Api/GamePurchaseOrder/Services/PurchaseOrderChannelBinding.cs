using GameFrameX.Entity.Business.Game;
using GameFrameX.Payment.Abstractions;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 待支付订单的付款人与商户作用域绑定。原微信小游戏载荷签发里的条件更新，渠道迁出后由宿主落地。
/// </summary>
/// <remarks>
/// Binds the payer digest and the merchant scope to a pending order. It is the conditional update that used to live in the WeChat mini-game payload issuer and is persisted by the host after the channel moved out.
/// </remarks>
public sealed class PurchaseOrderChannelBinding : IPurchaseOrderChannelBinding
{
    private readonly ISqlSugarClient _database;

    /// <summary>
    /// 创建绑定实现。
    /// </summary>
    /// <param name="database">主库连接 / Main database connection</param>
    public PurchaseOrderChannelBinding(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <inheritdoc />
    public async Task<bool> TryBindAsync(GamePurchaseOrderEntity order, string payerDigest, string merchantScope, CancellationToken cancellationToken)
    {
        var issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var executeResult = await _database.Updateable<GamePurchaseOrderEntity>()
            .SetColumns(row => new GamePurchaseOrderEntity { ChannelPayerDigest = payerDigest, MerchantScope = merchantScope })
            .Where(row => row.Id == order.Id && row.ApplicationId == order.ApplicationId && row.Environment == order.Environment
                && row.PaymentState == PurchaseOrderPaymentState.PendingPayment && row.ExpiresAt > issuedAt && row.RefundState == PurchaseOrderRefundState.None
                && ((row.ChannelPayerDigest == null && row.MerchantScope == "") || (row.ChannelPayerDigest == payerDigest && row.MerchantScope == merchantScope)))
            .ExecuteCommandAsync(cancellationToken);
        return executeResult == 1;
    }
}
