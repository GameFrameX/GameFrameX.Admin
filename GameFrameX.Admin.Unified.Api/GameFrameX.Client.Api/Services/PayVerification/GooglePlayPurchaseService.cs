using GameFrameX.Payment.Google;
using GameFrameX.Payment.Google.Option;

namespace GameFrameX.Client.Api.Services.PayVerification;

/// <summary>
/// 通过 Android Publisher API 查询并确认 Google Play 购买。
/// </summary>
public sealed class GooglePlayPurchaseService : IGooglePlayPurchaseService
{
    /// <inheritdoc />
    public async Task<GooglePlayPurchaseVerificationResponse> VerifyPurchaseAsync(
        IReadOnlyCollection<GooglePaymentOptionSetting> settings,
        string packageName,
        string productId,
        string purchaseToken)
    {
        foreach (var setting in settings)
        {
            try
            {
                using (var publisher = new GooglePlayApiManager(setting))
                {
                    var resolvedPackageName = string.IsNullOrWhiteSpace(packageName) ? setting.GooglePaymentPackageName : packageName;
                    var purchase = await publisher.VerifyPurchaseAsync(resolvedPackageName, productId, purchaseToken);
                    if (purchase?.PurchaseState == 0 && !string.IsNullOrWhiteSpace(purchase.OrderId))
                    {
                        var order = await publisher.GetOrderAsync(resolvedPackageName, purchase.OrderId);
                        if (order?.State != "PROCESSED" || order.OrderId != purchase.OrderId || order.PurchaseToken != purchaseToken ||
                            order.Total == null || string.IsNullOrWhiteSpace(order.Total.CurrencyCode))
                        {
                            LogHelper.Warning("Google 支付拒绝，订单或实付事实不完整，reason=fact-invalid");
                            continue;
                        }

                        return new GooglePlayPurchaseVerificationResponse
                        {
                            Purchase = purchase,
                            PaidAmount = (order.Total.Units ?? 0L) + (order.Total.Nanos ?? 0) / 1000000000m,
                            Currency = order.Total.CurrencyCode,
                            Setting = setting,
                        };
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"Google支付通知验证失败，继续尝试候选配置: {ex.Message}");
            }
        }

#pragma warning disable CS8603 // 接口 IGooglePlayPurchaseService 签名非空（跨项目共享，测试 fake 实现），未命中时返回 null 是契约语义
        return null;
#pragma warning restore CS8603
    }

    /// <inheritdoc />
    public async Task<bool> AcknowledgePurchaseAsync(
        GooglePaymentOptionSetting setting,
        string packageName,
        string productId,
        string purchaseToken,
        string? developerPayload = null)
    {
        if (setting == null)
        {
            return false;
        }

        using (var publisher = new GooglePlayApiManager(setting))
        {
            var resolvedPackageName = string.IsNullOrWhiteSpace(packageName) ? setting.GooglePaymentPackageName : packageName;
            return await publisher.AcknowledgePurchaseAsync(resolvedPackageName, productId, purchaseToken, developerPayload);
        }
    }
}