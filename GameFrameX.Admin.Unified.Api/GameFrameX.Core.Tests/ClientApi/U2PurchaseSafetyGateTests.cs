using GameFrameX.Client.Api.GamePurchaseOrder.Services;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class U2PurchaseSafetyGateTests
{
    [Theory]
    [InlineData("100003", "offer_gem_1", 600, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":160}")]
    [InlineData("100004", "offer_gem_2", 3000, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":1000}")]
    [InlineData("100005", "offer_gem_3", 6800, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":2400}")]
    [InlineData("100006", "offer_gem_4", 12800, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":5000}")]
    [InlineData("100007", "offer_gem_5", 32800, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":13000}")]
    [InlineData("100008", "offer_gem_6", 64800, "currency", "{\"currencyId\":\"Gem\",\"currencyAmount\":28000}")]
    [InlineData("100009", "offer_gold_1", 3000, "currency", "{\"currencyId\":\"Gold\",\"currencyAmount\":500000}")]
    [InlineData("100010", "offer_gold_2", 9800, "currency", "{\"currencyId\":\"Gold\",\"currencyAmount\":2250000}")]
    [InlineData("100011", "offer_gold_3", 22800, "currency", "{\"currencyId\":\"Gold\",\"currencyAmount\":8000000}")]
    [InlineData("100121", "offer_AdvancedBattlePass", 12800, "battlepassPremium", "{\"rewardType\":\"offerPremiumBattlepass\",\"tier\":\"advanced\",\"extraLevels\":0}")]
    [InlineData("100122", "offer_AdvancedBattlePassAndLevels", 19800, "battlepassPremium", "{\"rewardType\":\"offerPremiumBattlepass\",\"tier\":\"advanced\",\"extraLevels\":7}")]
    public void CandidateSkuIsBlockedOnlyInSandbox(string productId, string offer, long price, string type, string grant)
    {
        var item = new PurchaseOrderCatalogItem
        {
            ProductId = productId,
            OfferKey = offer,
            AmountMinor = price,
            Currency = "CNY",
            ProductType = type,
            GrantSpecJson = grant,
        };

        Assert.True(U2PurchaseSafetyGate.BlocksNewPurchase(item, "sandbox"), productId);
        Assert.False(U2PurchaseSafetyGate.BlocksNewPurchase(item, "release"), productId);
        Assert.True(U2PurchaseSafetyGate.BlocksNewPurchase(new PurchaseOrderCatalogItem
        {
            ProductId = productId, Currency = "USD", AmountMinor = 0, ProductType = "changed-grant", GrantSpecJson = "{}",
        }, "sandbox"), "Catalog drift for an affected SKU must still fail closed.");
        Assert.False(U2PurchaseSafetyGate.BlocksNewPurchase(new PurchaseOrderCatalogItem
        {
            ProductId = "100002", OfferKey = offer, AmountMinor = price, Currency = "CNY",
            ProductType = type, GrantSpecJson = grant,
        }, "sandbox"));
    }
}
