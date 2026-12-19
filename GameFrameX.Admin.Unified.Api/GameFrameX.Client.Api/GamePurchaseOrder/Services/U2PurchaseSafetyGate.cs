using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>U2 尚无可信产出记录的本地候选，仅对本游戏 sandbox 暂停新购；不影响已有订单读取与履约。</summary>
public static class U2PurchaseSafetyGate
{
    private const string TargetApplicationCode = "jizhanluoma";
    private static readonly HashSet<string> CurrencyCandidates = new(StringComparer.Ordinal)
    {
        "100003", "100004", "100005", "100006", "100007", "100008", "100009", "100010", "100011",
    };

    public static bool IsAffectedProduct(string? productId) =>
        productId is "100121" or "100122" || productId != null && CurrencyCandidates.Contains(productId);

    public static string Message => "该商品暂缓新购；已付订单、余额和已购权益仍可查询与恢复";

    public static Task<bool> IsTargetApplicationAsync(ISqlSugarClient database, long applicationId) =>
        database.Queryable<ApplicationEntity>().ClearFilter()
            .Where(application => application.Id == applicationId && application.Code == TargetApplicationCode)
            .AnyAsync();

    public static bool BlocksHistoricalPendingPayload(GamePurchaseOrderEntity order) =>
        string.Equals(order.Environment, "sandbox", StringComparison.Ordinal) && IsAffectedProduct(order.ProductId);

    /// <summary>本应用 sandbox 中按候选 SKU 拒绝，目录事实变更时仍失败关闭。</summary>
    public static bool BlocksNewPurchase(PurchaseOrderCatalogItem item, string environment) =>
        string.Equals(environment, "sandbox", StringComparison.Ordinal) && IsAffectedProduct(item.ProductId);
}
