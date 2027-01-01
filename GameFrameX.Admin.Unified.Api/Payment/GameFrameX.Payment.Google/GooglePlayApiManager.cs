// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

using Google.Apis.AndroidPublisher.v3;
using Google.Apis.AndroidPublisher.v3.Data;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using GameFrameX.Payment.Google.Option;
using GameFrameX.Foundation.Logger;

namespace GameFrameX.Payment.Google;

/// <summary>
/// Google Play API 管理器：以服务账号鉴权封装 Android Publisher API，提供应用内购买的查询、确认、消耗状态检查与已作废交易查询。
/// 服务在进程内只初始化一次，之后的调用沿用首次初始化的服务。
/// </summary>
/// <remarks>
/// Google Play API manager: wraps the Android Publisher API with service account authentication and provides in-app purchase look-up, acknowledgement,
/// consumption state checks and voided purchase queries. The service is initialized once per process and later calls reuse it.
/// </remarks>
public sealed partial class GooglePlayApiManager : IDisposable
{
    private readonly AndroidPublisherService _androidPublisherService;

    /// <summary>每次验付、确认或退款使用该订单的支付版本，不共享进程级商户状态。</summary>
    public GooglePlayApiManager(GooglePaymentOptionSetting settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var key = settings.GooglePaymentServiceAccountKey;
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Google Play 服务账号凭证缺失");
        }

        var credential = CredentialFactory.FromJson<ServiceAccountCredential>(key)
            .ToGoogleCredential().CreateScoped(AndroidPublisherService.Scope.Androidpublisher);
        _androidPublisherService = new AndroidPublisherService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "GameFrameX Payment System"
        });
    }

    /// <summary>仅返回已处理且同时匹配渠道订单号和购买令牌的实付总额。</summary>
    public async Task<(decimal Amount, string Currency)?> GetPaidTotalAsync(string packageName, string orderId, string purchaseToken)
    {
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(purchaseToken))
        {
            return null;
        }

        var order = await _androidPublisherService.Orders.Get(packageName, orderId).ExecuteAsync();
        if (order?.State != "PROCESSED" || order.OrderId != orderId || order.PurchaseToken != purchaseToken ||
            order.Total == null || string.IsNullOrWhiteSpace(order.Total.CurrencyCode))
        {
            return null;
        }

        var amount = (order.Total.Units ?? 0L) + (order.Total.Nanos ?? 0) / 1000000000m;
        return amount > 0 ? (amount, order.Total.CurrencyCode) : null;
    }

    public void Dispose()
    {
        _androidPublisherService.Dispose();
    }

    /// <summary>
    /// 查询应用内购买。Google 接口调用失败时记录错误日志并返回 null，不抛出；须先完成初始化。
    /// </summary>
    /// <remarks>
    /// Queries an in-app purchase. A failed Google API call is logged and returns null instead of throwing; the service must have been initialized first.
    /// </remarks>
    /// <param name="packageName">应用包名 / Application package name</param>
    /// <param name="productId">产品 ID / Product ID</param>
    /// <param name="purchaseToken">购买令牌 / Purchase token</param>
    /// <returns>购买信息；接口调用失败时为 null / The purchase information, or null when the API call fails</returns>
    public async Task<ProductPurchase> VerifyPurchaseAsync(string packageName, string productId, string purchaseToken)
    {
        try
        {
            var request = _androidPublisherService.Purchases.Products.Get(packageName, productId, purchaseToken);
            var purchase = await request.ExecuteAsync();

            return purchase;
        }
        catch (Exception ex)
        {
            HandleGoogleApiException(ex, purchaseToken);
#pragma warning disable CS8603 // 异常路径返回 null，调用方应判空
            return null;
#pragma warning restore CS8603
        }
    }

    /// <summary>
    /// 确认购买。Google 接口调用失败时记录错误日志并返回 false，不抛出。
    /// </summary>
    /// <remarks>
    /// Acknowledges a purchase. A failed Google API call is logged and returns false instead of throwing.
    /// </remarks>
    /// <param name="packageName">应用包名 / Application package name</param>
    /// <param name="productId">产品 ID / Product ID</param>
    /// <param name="purchaseToken">购买令牌 / Purchase token</param>
    /// <param name="developerPayload">开发者载荷，可为 null / Developer payload, may be null</param>
    /// <returns>确认成功返回 <c>true</c>；失败返回 <c>false</c> / <c>true</c> when the acknowledgement succeeds; otherwise <c>false</c></returns>
    public async Task<bool> AcknowledgePurchaseAsync(string packageName, string productId, string purchaseToken, string? developerPayload = null)
    {
        try
        {
            var acknowledgeRequest = new ProductPurchasesAcknowledgeRequest
            {
                DeveloperPayload = developerPayload
            };

            var request = _androidPublisherService.Purchases.Products.Acknowledge(acknowledgeRequest, packageName, productId, purchaseToken);
            await request.ExecuteAsync();
            return true;
        }
        catch (Exception ex)
        {
            HandleGoogleApiException(ex, purchaseToken);

            return false;
        }
    }

    /// <summary>
    /// 检查消耗型商品是否已被消耗。服务端不执行消耗（消耗由客户端 SDK 完成），只查询购买并判断消耗状态；
    /// 查询失败或发生异常时返回 false，不抛出。
    /// </summary>
    /// <remarks>
    /// Checks whether a consumable product has been consumed. The server does not consume the purchase itself (the client SDK does) but queries it and inspects the consumption state;
    /// a failed look-up or an exception returns false instead of throwing.
    /// </remarks>
    /// <param name="packageName">应用包名 / Application package name</param>
    /// <param name="productId">产品 ID / Product ID</param>
    /// <param name="purchaseToken">购买令牌 / Purchase token</param>
    /// <returns>已消耗返回 <c>true</c>；未消耗、查询失败或异常返回 <c>false</c> / <c>true</c> when consumed; otherwise <c>false</c>, including a failed look-up or an exception</returns>
    public async Task<bool> ConsumePurchaseAsync(string packageName, string productId, string purchaseToken)
    {
        try
        {
            // Google Play API v3 中消耗购买只能由客户端 SDK 完成，这里只核对消耗状态。
            var purchase = await VerifyPurchaseAsync(packageName, productId, purchaseToken);

            if (purchase.ConsumptionState != 1) // 1 表示已消耗
            {
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            HandleGoogleApiException(ex, purchaseToken);
            return false;
        }
    }

    /// <summary>
    /// 判断购买状态是否有效：只有已购买（状态 0）有效，已取消与待处理均无效。
    /// </summary>
    /// <remarks>
    /// Determines whether the purchase state is valid: only purchased (state 0) is valid, while cancelled and pending are invalid.
    /// </remarks>
    /// <param name="purchase">购买信息，可为 null / Purchase information, may be null</param>
    /// <returns>有效返回 <c>true</c>；无效或购买信息为 null 返回 <c>false</c> / <c>true</c> when valid; otherwise <c>false</c>, including a null purchase</returns>
    public static bool IsPurchaseValid(ProductPurchase purchase)
    {
        if (purchase == null)
        {
            return false;
        }

        // 检查购买状态：0=已购买，1=已取消，2=待处理
        return purchase.PurchaseState == 0;
    }

    /// <summary>
    /// 判断购买是否尚未确认（确认状态为 0）。
    /// </summary>
    /// <remarks>
    /// Determines whether a purchase has not been acknowledged yet (acknowledgement state 0).
    /// </remarks>
    /// <param name="purchase">购买信息，可为 null / Purchase information, may be null</param>
    /// <returns>尚未确认返回 <c>true</c>；已确认或购买信息为 null 返回 <c>false</c> / <c>true</c> when not yet acknowledged; otherwise <c>false</c>, including a null purchase</returns>
    public static bool RequiresAcknowledgement(ProductPurchase purchase)
    {
        if (purchase == null)
        {
            return false;
        }

        // 确认状态：0=尚未确认，1=已确认
        return purchase.AcknowledgementState == 0;
    }

    /// <summary>
    /// 判断购买是否已被消耗（消耗状态为 1）。
    /// </summary>
    /// <remarks>
    /// Determines whether a purchase has been consumed (consumption state 1).
    /// </remarks>
    /// <param name="purchase">购买信息，可为 null / Purchase information, may be null</param>
    /// <returns>已消耗返回 <c>true</c>；未消耗或购买信息为 null 返回 <c>false</c> / <c>true</c> when consumed; otherwise <c>false</c>, including a null purchase</returns>
    public static bool IsConsumed(ProductPurchase purchase)
    {
        if (purchase == null)
        {
            return false;
        }

        // 消耗状态：0=尚未消耗，1=已消耗
        return purchase.ConsumptionState == 1;
    }

    /// <summary>
    /// 处理 Google API 异常，记录详细的错误信息和解决方案提示。
    /// </summary>
    /// <remarks>
    /// Handles a Google API exception by logging the detailed error and troubleshooting hints.
    /// </remarks>
    /// <param name="ex">捕获到的 <see cref="Exception"/> 异常 / The caught <see cref="Exception"/></param>
    /// <param name="purchaseToken">发生异常时所操作的购买令牌 / Purchase token being operated on when the exception occurred</param>
    private static void HandleGoogleApiException(Exception ex, string purchaseToken)
    {
        LogHelper.Error($"验证 Google Play 购买失败，令牌: {purchaseToken}. 错误: {ex.Message}");
        LogHelper.Error("这通常是由于服务账号权限不足导致的。请检查您的 Google Play Console 设置:");
        LogHelper.Error("1. 登录到您的 Google Play Console.");
        LogHelper.Error("2. 转到 '用户和权限'.");
        LogHelper.Error("3. 找到您的服务账号 (通常以 '...iam.gserviceaccount.com' 结尾) 并点击 '查看权限'.");
        LogHelper.Error("4. 在 '应用权限' 标签页下, 确保您的应用已被选中.");
        LogHelper.Error("5. 在 '账号权限' 标签页下, 确保已授予 '查看财务数据'、'管理订单' 和 '管理应用内商品' 等权限。特别是 '查看财务数据' 权限对于购买验证至关重要，但默认是关闭的。");
        LogHelper.Error("6. 保存更改后，权限更新可能需要一些时间（最多48小时）才能生效。您可以尝试在Play Console中编辑一下任何一个应用内商品（例如，修改描述），这有时可以强制刷新权限。");
    }
}