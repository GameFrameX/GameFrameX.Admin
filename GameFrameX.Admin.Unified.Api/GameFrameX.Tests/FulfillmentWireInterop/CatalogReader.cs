using System.Text.Json;
using System.Text.Json.Nodes;

namespace FulfillmentWireInterop;

internal static class CatalogReader
{
    /// <summary>读取 v4 目录中指定 productId 的在售条目；GrantSpec 为该对象的原始 JSON 文本。</summary>
    public static CatalogProduct ReadOnSale(string path, string productId)
    {
        JsonObject? catalog;
        try
        {
            catalog = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            throw new ScenarioFailure($"cannot read catalog '{path}': {exception.Message}");
        }

        var items = catalog?["items"] as JsonArray ?? throw new ScenarioFailure($"catalog '{path}' has no items array");
        JsonObject? matched = null;
        foreach (var node in items)
        {
            if (node is JsonObject item && item["productId"]?.GetValue<string>() == productId)
            {
                matched = item;
                break;
            }
        }

        if (matched == null || matched["status"]?.GetValue<string>() != "onSale")
        {
            throw new ScenarioFailure($"catalog '{path}' has no onSale item with productId {productId}");
        }

        return new CatalogProduct(matched["amountMinor"]!.GetValue<long>(), matched["grantSpec"]!.ToJsonString());
    }
}
