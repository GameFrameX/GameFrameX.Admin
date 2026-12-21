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
public static partial class GooglePlayApiManager
{
    /// <summary>
    /// 与 Android Publisher API 交互的服务，首次初始化后才有值。
    /// </summary>
    /// <remarks>
    /// The service that talks to the Android Publisher API; it has a value only after the first initialization.
    /// </remarks>
    private static AndroidPublisherService _androidPublisherService = null!;

    private static GooglePaymentOptionSetting _settings = null!;

    /// <summary>
    /// 用支付配置里的服务账号密钥初始化 <see cref="AndroidPublisherService"/>。已初始化时直接返回并忽略传入的配置；
    /// 服务账号密钥缺失时拒绝初始化，不会回退到任何本地凭证文件。
    /// </summary>
    /// <remarks>
    /// Initializes the <see cref="AndroidPublisherService"/> with the service account key from the option setting. It returns immediately and ignores the
    /// given setting when already initialized; a missing service account key fails the initialization and never falls back to any local credential file.
    /// </remarks>
    /// <param name="settings">包含服务账号密钥 JSON 的支付配置；不能为 null / Payment option setting that carries the service account key JSON; must not be null</param>
    /// <exception cref="ArgumentNullException">当 <paramref name="settings"/> 为 null 时抛出 / Thrown when <paramref name="settings"/> is null</exception>
    /// <exception cref="InvalidOperationException">当服务账号密钥缺失、密钥内容无法加载或服务创建失败时抛出 / Thrown when the service account key is missing, cannot be loaded or the service cannot be created</exception>
    public static async Task InitializeAsync(GooglePaymentOptionSetting settings)
    {
        if (_androidPublisherService != null)
        {
            return;
        }

        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        if (_androidPublisherService == null)
        {
            try
            {
                GoogleCredential credential;
                var serviceAccountKeyJson = _settings.GooglePaymentServiceAccountKey;
                // 凭证仅从支付渠道运行时配置注入；缺失时 fail-closed，禁止回退到产物目录明文凭证文件。
                if (string.IsNullOrWhiteSpace(serviceAccountKeyJson))
                {
                    throw new InvalidOperationException("Google Play 服务账号凭证缺失：请在支付渠道配置中填入服务账号 JSON（GooglePaymentServiceAccountKey）。已移除从产物目录读取明文凭证文件的回退路径。");
                }

                // 服务账号 JSON 全文来自支付渠道运行时配置，授予 Android Publisher 作用域。
                credential = CredentialFactory
                             .FromJson<ServiceAccountCredential>(serviceAccountKeyJson)
                             .ToGoogleCredential()
                             .CreateScoped(AndroidPublisherService.Scope.Androidpublisher);

                _androidPublisherService = new AndroidPublisherService(new BaseClientService.Initializer
                {
                    HttpClientInitializer = credential,
                    ApplicationName = "GameFrameX Payment System",
                });

                LogHelper.Info("初始化 AndroidPublisherService 成功（凭证来自支付渠道运行时配置注入）。");
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化 AndroidPublisherService 失败。", ex);
                throw;
            }

            if (_androidPublisherService == null)
            {
                throw new InvalidOperationException("自动初始化 AndroidPublisherService 失败");
            }
        }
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
    public static async Task<ProductPurchase> VerifyPurchaseAsync(string packageName, string productId, string purchaseToken)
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
    public static async Task<bool> AcknowledgePurchaseAsync(string packageName, string productId, string purchaseToken, string? developerPayload = null)
    {
        try
        {
            var acknowledgeRequest = new ProductPurchasesAcknowledgeRequest
            {
                DeveloperPayload = developerPayload,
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
    public static async Task<bool> ConsumePurchaseAsync(string packageName, string productId, string purchaseToken)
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
