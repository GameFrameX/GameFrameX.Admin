using GameFrameX.Foundation.Json;
using System.Collections.Concurrent;
using System.Text.Json;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 已解析并通过校验的权威商品目录。同一商品的多个报价以 (productId, offerKey) 唯一解析；摘要按规范化商品清单计算。
/// </summary>
/// <remarks>
/// Parsed and validated authoritative catalog. Multiple offers of one product resolve uniquely by (productId, offerKey);
/// the digest is computed over the canonical item list.
/// </remarks>
public sealed class PurchaseOrderCatalogDocument
{
    private const int MaxIdentifierLength = 256;
    private const int MaxOfferKeyLength = 128;
    private const int MaxItems = 5000;

    private static readonly HashSet<string> SaleStatuses = new(StringComparer.Ordinal) { "onSale", "offSale", "historical" };
    private static readonly ConcurrentDictionary<string, PurchaseOrderCatalogDocument> Cache = new(StringComparer.Ordinal);

    /// <summary>
    /// 目录版本。
    /// </summary>
    /// <remarks>
    /// Catalog version.
    /// </remarks>
    public string CatalogVersion { get; private init; } = string.Empty;

    /// <summary>
    /// 应用代码，仅作追溯。
    /// </summary>
    /// <remarks>
    /// Application code for traceability only.
    /// </remarks>
    public string ApplicationCode { get; private init; } = string.Empty;

    /// <summary>
    /// 目录默认币种。
    /// </summary>
    /// <remarks>
    /// Default catalog currency.
    /// </remarks>
    public string Currency { get; private init; } = string.Empty;

    /// <summary>
    /// 商品清单规范化后的 SHA-256 十六进制摘要。
    /// </summary>
    /// <remarks>
    /// Hex SHA-256 digest of the canonical item list.
    /// </remarks>
    public string Digest { get; private init; } = string.Empty;


    /// <summary>
    /// 全部条目。
    /// </summary>
    /// <remarks>
    /// All entries.
    /// </remarks>
    public IReadOnlyList<PurchaseOrderCatalogItem> Items { get; private init; } = Array.Empty<PurchaseOrderCatalogItem>();

    /// <summary>
    /// 按内容摘要缓存解析结果，避免每个请求重复解析大目录。
    /// </summary>
    /// <remarks>
    /// Parses a catalog document and caches it by content digest so large catalogs are not re-parsed per request.
    /// </remarks>
    /// <param name="json">目录 JSON 原文 / Raw catalog JSON</param>
    /// <returns>已解析的目录 / Parsed catalog</returns>
    /// <exception cref="PurchaseOrderCatalogException">文档不合法时抛出 / Thrown when the document is malformed</exception>
    public static PurchaseOrderCatalogDocument Parse(string json)
    {
        var parsed = ParseCore(json);
        // 摘要只覆盖商品清单，不包含版本号；缓存键必须带上版本，避免相同清单的不同版本互相串用。
        var cacheKey = parsed.CatalogVersion + "|" + parsed.Digest;
        if (Cache.Count >= 64)
        {
            // 目录版本数量有限；超过上限说明摘要异常多，直接清空而不是无限增长。
            Cache.Clear();
        }

        return Cache.GetOrAdd(cacheKey, parsed);
    }

    /// <summary>
    /// 返回某商品的全部报价。
    /// </summary>
    /// <remarks>
    /// Returns all offers of a product.
    /// </remarks>
    /// <param name="productId">商品编号 / Product identifier</param>
    /// <returns>该商品的报价条目 / Offer entries of the product</returns>
    public IReadOnlyList<PurchaseOrderCatalogItem> ItemsForProduct(string productId)
    {
        return Items.Where(item => string.Equals(item.ProductId, productId, StringComparison.Ordinal)).ToArray();
    }

    private static PurchaseOrderCatalogDocument ParseCore(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new PurchaseOrderCatalogException("目录正文为空");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new PurchaseOrderCatalogException("目录不是合法 JSON：" + exception.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new PurchaseOrderCatalogException("目录根节点必须是对象");
            }

            var catalogVersion = ReadIdentifier(root, PurchaseCatalogFields.CatalogVersion, MaxIdentifierLength);
            var applicationCode = ReadIdentifier(root, PurchaseCatalogFields.ApplicationCode, MaxIdentifierLength);
            var currency = ReadIdentifier(root, PurchaseCatalogFields.Currency, 3);
            if (currency.Length != 3 || currency.Any(character => character < 'A' || character > 'Z'))
            {
                throw new PurchaseOrderCatalogException("目录币种必须是 ISO 4217 三字母大写代码");
            }

            if (!root.TryGetProperty(PurchaseCatalogFields.Items, out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array || itemsElement.GetArrayLength() == 0)
            {
                throw new PurchaseOrderCatalogException("目录必须包含非空商品清单");
            }

            if (itemsElement.GetArrayLength() > MaxItems)
            {
                throw new PurchaseOrderCatalogException("目录商品数量超过上限 " + MaxItems);
            }

            var items = new List<PurchaseOrderCatalogItem>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var itemElement in itemsElement.EnumerateArray())
            {
                var item = ReadItem(itemElement, currency);
                var key = item.ProductId + "\n" + item.OfferKey;
                if (!keys.Add(key))
                {
                    throw new PurchaseOrderCatalogException("目录商品编号与报价键重复：" + key.Trim());
                }

                items.Add(item);
            }

            var ordered = items.OrderBy(item => item.ProductId, StringComparer.Ordinal).ThenBy(item => item.OfferKey, StringComparer.Ordinal).ToList();
            var canonical = PurchaseOrderCanonicalJson.Canonicalize(JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(ordered.Select(item =>
            {
                var fields = new Dictionary<string, object?>
                {
                    [PurchaseCatalogFields.ProductIdentifier] = item.ProductId,
                    [PurchaseCatalogFields.OfferKey] = item.OfferKey,
                    [PurchaseCatalogFields.ProductType] = item.ProductType,
                    [PurchaseCatalogFields.AmountMinor] = item.AmountMinor,
                    [PurchaseCatalogFields.Currency] = item.Currency,
                    [PurchaseCatalogFields.Channels] = item.Channels.OrderBy(channel => channel, StringComparer.Ordinal).ToArray(),
                    [PurchaseCatalogFields.Repeatable] = item.Repeatable,
                    [PurchaseCatalogFields.OncePerSeason] = item.OncePerSeason,
                    [PurchaseCatalogFields.SeasonRequired] = item.SeasonRequired,
                    [PurchaseCatalogFields.SelectionKeys] = item.SelectionKeys.OrderBy(selectionKey => selectionKey, StringComparer.Ordinal).ToArray(),
                    [PurchaseCatalogFields.ExclusivityGroup] = item.ExclusivityGroup,
                    [PurchaseCatalogFields.Status] = item.Status,
                    [PurchaseCatalogFields.GrantSpec] = JsonHelper.Deserialize<JsonElement>(item.GrantSpecJson, JsonSerializerOptions.Default),
                };
                if (item.PurchaseKind != null) { fields[PurchaseCatalogFields.PurchaseKind] = item.PurchaseKind; }
                return fields;
            }), JsonSerializerOptions.Default)));

            return new PurchaseOrderCatalogDocument
            {
                CatalogVersion = catalogVersion,
                ApplicationCode = applicationCode,
                Currency = currency,
                Digest = PurchaseOrderCanonicalJson.Sha256Hex(canonical),
                Items = ordered,
            };
        }
    }

    private static PurchaseOrderCatalogItem ReadItem(JsonElement element, string catalogCurrency)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new PurchaseOrderCatalogException("目录条目必须是对象");
        }

        var productId = ReadIdentifier(element, PurchaseCatalogFields.ProductIdentifier, MaxIdentifierLength);
        var offerKey = ReadIdentifier(element, PurchaseCatalogFields.OfferKey, MaxOfferKeyLength);
        var productType = ReadIdentifier(element, PurchaseCatalogFields.ProductType, MaxIdentifierLength);
        var priceTierId = element.TryGetProperty(PurchaseCatalogFields.PriceTierIdentifier, out var tier) && tier.ValueKind == JsonValueKind.String ? tier.GetString() ?? string.Empty : string.Empty;
        if (!element.TryGetProperty(PurchaseCatalogFields.AmountMinor, out var amountElement) || !amountElement.TryGetInt64(out var amountMinor) || amountMinor <= 0)
        {
            throw new PurchaseOrderCatalogException("目录条目金额必须是正整数分：" + productId);
        }

        var currency = element.TryGetProperty(PurchaseCatalogFields.Currency, out var currencyElement) ? currencyElement.GetString() ?? string.Empty : catalogCurrency;
        if (currency != catalogCurrency)
        {
            throw new PurchaseOrderCatalogException("目录条目币种必须与目录一致：" + productId);
        }

        var channels = ReadStringArray(element, PurchaseCatalogFields.Channels);
        if (channels.Count == 0)
        {
            throw new PurchaseOrderCatalogException("目录条目必须声明渠道：" + productId);
        }

        var repeatable = ReadBoolean(element, PurchaseCatalogFields.Repeatable);
        var oncePerSeason = ReadBoolean(element, PurchaseCatalogFields.OncePerSeason);
        var seasonRequired = ReadBoolean(element, PurchaseCatalogFields.SeasonRequired);
        var selectionKeys = ReadStringArray(element, PurchaseCatalogFields.SelectionKeys);
        if (selectionKeys.Distinct(StringComparer.Ordinal).Count() != selectionKeys.Count)
        {
            throw new PurchaseOrderCatalogException("目录条目选择键重复：" + productId);
        }

        var exclusivityGroup = element.TryGetProperty(PurchaseCatalogFields.ExclusivityGroup, out var group) && group.ValueKind == JsonValueKind.String ? group.GetString() : null;
        if (oncePerSeason && string.IsNullOrEmpty(exclusivityGroup))
        {
            throw new PurchaseOrderCatalogException("按期一次的条目必须声明互斥组：" + productId);
        }

        var status = ReadIdentifier(element, PurchaseCatalogFields.Status, MaxIdentifierLength);
        if (!SaleStatuses.Contains(status))
        {
            throw new PurchaseOrderCatalogException("目录条目状态非法：" + status);
        }

        if (!element.TryGetProperty(PurchaseCatalogFields.GrantSpec, out var grantSpec) || grantSpec.ValueKind != JsonValueKind.Object)
        {
            throw new PurchaseOrderCatalogException("目录条目缺少发放规格：" + productId);
        }

        var grantSpecJson = PurchaseOrderCanonicalJson.Canonicalize(grantSpec);
        return new PurchaseOrderCatalogItem
        {
            ProductId = productId,
            OfferKey = offerKey,
            ProductType = productType,
            PurchaseKind = element.TryGetProperty(PurchaseCatalogFields.PurchaseKind, out _) ? ReadIdentifier(element, PurchaseCatalogFields.PurchaseKind, MaxIdentifierLength) : null,
            PriceTierId = priceTierId,
            AmountMinor = amountMinor,
            Currency = currency,
            Channels = channels,
            Repeatable = repeatable,
            OncePerSeason = oncePerSeason,
            SeasonRequired = seasonRequired,
            SelectionKeys = selectionKeys,
            ExclusivityGroup = exclusivityGroup,
            Status = status,
            GrantSpecJson = grantSpecJson,
            GrantDigest = PurchaseOrderCanonicalJson.Sha256Hex(grantSpecJson),
        };
    }

    private static string ReadIdentifier(JsonElement element, string name, int maxLength)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new PurchaseOrderCatalogException("目录缺少字段：" + name);
        }

        var text = value.GetString() ?? string.Empty;
        if (text.Length == 0 || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw new PurchaseOrderCatalogException("目录字段长度或字符非法：" + name);
        }

        return text;
    }

    private static bool ReadBoolean(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
        {
            throw new PurchaseOrderCatalogException("目录缺少布尔字段：" + name);
        }

        return value.ValueKind == JsonValueKind.True;
    }

    private static List<string> ReadStringArray(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return new List<string>();
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new PurchaseOrderCatalogException("目录字段必须是数组：" + name);
        }

        return value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : string.Empty).ToList();
    }
}
