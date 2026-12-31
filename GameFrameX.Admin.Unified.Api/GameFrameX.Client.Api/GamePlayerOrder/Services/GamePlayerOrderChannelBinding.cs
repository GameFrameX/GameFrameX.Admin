using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Enum;
using GameFrameX.Payment.Abstract;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 待支付订单的付款人与商户作用域绑定。原微信小游戏载荷签发里的条件更新，渠道迁出后由宿主落地。
/// </summary>
/// <remarks>
/// Binds the payer digest and the merchant scope to a pending order. It is the conditional update that used to live in the WeChat mini-game payload issuer and is persisted by the host after the channel moved out.
/// </remarks>
public sealed class GamePlayerOrderChannelBinding : IGamePlayerOrderChannelBinding
{
    private readonly ISqlSugarClient _database;

    /// <summary>
    /// 创建绑定实现。
    /// </summary>
    /// <param name="database">主库连接 / Main database connection</param>
    public GamePlayerOrderChannelBinding(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <inheritdoc />
    public async Task<bool> TryBindAsync(PurchasePaymentOrder order, string payerDigest, string merchantScope, CancellationToken cancellationToken)
    {
        var issuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var executeResult = await _database.Updateable<GamePlayerOrderEntity>()
            .SetColumns(row => row.ChannelPayerDigest == payerDigest)
            .Where(row => row.Id == order.Id && row.ApplicationId == order.ApplicationId && row.Environment == order.Environment
                          && row.Status == GamePlayerOrderStatusEnum.Unpaid && row.ExpiresAt > issuedAt
                          && row.SourcePackageId == order.SourcePackageId && row.EffectivePackageId == order.EffectivePackageId
                          && row.PaymentConfigVersionId == order.PaymentConfigVersionId && row.ChannelConfigRevision == order.PaymentConfigVersionId
                          && row.MerchantScope == merchantScope && (row.ChannelPayerDigest == null || row.ChannelPayerDigest == payerDigest))
            .ExecuteCommandAsync(cancellationToken);
        return executeResult == 1;
    }
}