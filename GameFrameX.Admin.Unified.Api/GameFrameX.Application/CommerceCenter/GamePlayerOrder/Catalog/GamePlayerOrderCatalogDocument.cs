using GameFrameX.Foundation.Json;
using System.Collections.Concurrent;
using System.Text.Json;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

/// <summary>
/// 已解析并通过校验的权威商品目录。同一商品的多个报价以 (productId, offerKey) 唯一解析；摘要按规范化商品清单计算。
/// </summary>
/// <remarks>
/// Parsed and validated authoritative catalog. Multiple offers of one product resolve uniquely by (productId, offerKey);
/// the digest is computed over the canonical item list.
/// </remarks>
public sealed class GamePlayerOrderCatalogDocument
{
    private const int MaxIdentifierLength = 256;
    private const int MaxOfferKeyLength = 128;
    private const int MaxItems = 5000;

    private static readonly HashSet<string> SaleStatuses = new(StringComparer.Ordinal) { "onSale", "offSale", "historical" };
    private static readonly ConcurrentDictionary<string, GamePlayerOrderCatalogDocument> Cache = new(StringComparer.Ordinal);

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
    public IReadOnlyList<GamePlayerOrderCatalogItem> Items { get; private init; } = Array.Empty<GamePlayerOrderCatalogItem>();

    /// <summary>
    /// 按内容摘要缓存解析结果，避免每个请求重复解析大目录。
    /// </summary>
    /// <remarks>
    /// Parses a catalog document and caches it by content digest so large catalogs are not re-parsed per request.
    /// </remarks>
    /// <param name="json">目录 JSON 原文 / Raw catalog JSON</param>
    /// <returns>已解析的目录 / Parsed catalog</returns>
    /// <exception cref="GamePlayerOrderCatalogException">文档不合法时抛出 / Thrown when the document is malformed</exception>
    public static GamePlayerOrderCatalogDocument Parse(string json)
    {
        var parsed = ParseCore(json);
        // 摘要只覆盖商品清单，不包含版本号；缓存键必须带上版本，避免相同清单的不同版本互相串用。
        var cacheKey = parsed.CatalogVersion + "|" + parsed.Digest;
        if (Cache.Count >= 64)
            // 目录版本数量有限；超过上限说明摘要异常多，直接清空而不是无限增长。
        {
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
    public IReadOnlyList<GamePlayerOrderCatalogItem> ItemsForProduct(string productId)
    {
        return Items.Where(item => string.Equals(item.ProductId, productId, StringComparison.Ordinal)).ToArray();
    }

    private static GamePlayerOrderCatalogDocument ParseCore(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new GamePlayerOrderCatalogException("目录正文为空");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new GamePlayerOrderCatalogException("目录不是合法 JSON：" + exception.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new GamePlayerOrderCatalogException("目录根节点必须是对象");
            }

            var catalogVersion = ReadIdentifier(root, GamePlayerOrderCatalogFields.CatalogVersion, MaxIdentifierLength);
            var applicationCode = ReadIdentifier(root, GamePlayerOrderCatalogFields.ApplicationCode, MaxIdentifierLength);
            var currency = ReadIdentifier(root, GamePlayerOrderCatalogFields.Currency, 3);
            if (currency.Length != 3 || currency.Any(character => character < 'A' || character > 'Z'))
            {
                throw new GamePlayerOrderCatalogException("目录币种必须是 ISO 4217 三字母大写代码");
            }

            if (!root.TryGetProperty(GamePlayerOrderCatalogFields.Items, out var itemsElement) || itemsElement.ValueKind != JsonValueKind.Array || itemsElement.GetArrayLength() == 0)
            {
                throw new GamePlayerOrderCatalogException("目录必须包含非空商品清单");
            }

            if (itemsElement.GetArrayLength() > MaxItems)
            {
                throw new GamePlayerOrderCatalogException("目录商品数量超过上限 " + MaxItems);
            }

            var items = new List<GamePlayerOrderCatalogItem>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var itemElement in itemsElement.EnumerateArray())
            {
                var item = ReadItem(itemElement, currency);
                var key = item.ProductId + "\n" + item.OfferKey;
                if (!keys.Add(key))
                {
                    throw new GamePlayerOrderCatalogException("目录商品编号与报价键重复：" + key.Trim());
                }

                items.Add(item);
            }

            var ordered = items.OrderBy(item => item.ProductId, StringComparer.Ordinal).ThenBy(item => item.OfferKey, StringComparer.Ordinal).ToList();
            var canonical = GamePlayerOrderCanonicalJson.Canonicalize(JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(ordered.Select(item =>
            {
                var fields = new Dictionary<string, object?>
                {
                    [GamePlayerOrderCatalogFields.ProductIdentifier] = item.ProductId,
                    [GamePlayerOrderCatalogFields.OfferKey] = item.OfferKey,
                    [GamePlayerOrderCatalogFields.ProductType] = item.ProductType,
                    [GamePlayerOrderCatalogFields.AmountMinor] = item.AmountMinor,
                    [GamePlayerOrderCatalogFields.Currency] = item.Currency,
                    [GamePlayerOrderCatalogFields.Channels] = item.Channels.OrderBy(channel => channel, StringComparer.Ordinal).ToArray(),
                    [GamePlayerOrderCatalogFields.Repeatable] = item.Repeatable,
                    [GamePlayerOrderCatalogFields.OncePerSeason] = item.OncePerSeason,
                    [GamePlayerOrderCatalogFields.SeasonRequired] = item.SeasonRequired,
                    [GamePlayerOrderCatalogFields.SelectionKeys] = item.SelectionKeys.OrderBy(selectionKey => selectionKey, StringComparer.Ordinal).ToArray(),
                    [GamePlayerOrderCatalogFields.ExclusivityGroup] = item.ExclusivityGroup,
                    [GamePlayerOrderCatalogFields.Status] = item.Status,
                    [GamePlayerOrderCatalogFields.GrantSpec] = JsonHelper.Deserialize<JsonElement>(item.GrantSpecJson, JsonSerializerOptions.Default)
                };
                if (item.PurchaseKind != null)
                {
                    fields[GamePlayerOrderCatalogFields.PurchaseKind] = item.PurchaseKind;
                }

                return fields;
            }), JsonSerializerOptions.Default)));

            return new GamePlayerOrderCatalogDocument
            {
                CatalogVersion = catalogVersion,
                ApplicationCode = applicationCode,
                Currency = currency,
                Digest = GamePlayerOrderCanonicalJson.Sha256Hex(canonical),
                Items = ordered
            };
        }
    }

    private static GamePlayerOrderCatalogItem ReadItem(JsonElement element, string catalogCurrency)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new GamePlayerOrderCatalogException("目录条目必须是对象");
        }

        var productId = ReadIdentifier(element, GamePlayerOrderCatalogFields.ProductIdentifier, MaxIdentifierLength);
        var offerKey = ReadIdentifier(element, GamePlayerOrderCatalogFields.OfferKey, MaxOfferKeyLength);
        var productType = ReadIdentifier(element, GamePlayerOrderCatalogFields.ProductType, MaxIdentifierLength);
        var priceTierId = element.TryGetProperty(GamePlayerOrderCatalogFields.PriceTierIdentifier, out var tier) && tier.ValueKind == JsonValueKind.String ? tier.GetString() ?? string.Empty : string.Empty;
        if (!element.TryGetProperty(GamePlayerOrderCatalogFields.AmountMinor, out var amountElement) || !amountElement.TryGetInt64(out var amountMinor) || amountMinor <= 0)
        {
            throw new GamePlayerOrderCatalogException("目录条目金额必须是正整数分：" + productId);
        }

        var currency = element.TryGetProperty(GamePlayerOrderCatalogFields.Currency, out var currencyElement) ? currencyElement.GetString() ?? string.Empty : catalogCurrency;
        if (currency != catalogCurrency)
        {
            throw new GamePlayerOrderCatalogException("目录条目币种必须与目录一致：" + productId);
        }

        var channels = ReadStringArray(element, GamePlayerOrderCatalogFields.Channels);
        if (channels.Count == 0)
        {
            throw new GamePlayerOrderCatalogException("目录条目必须声明渠道：" + productId);
        }

        var repeatable = ReadBoolean(element, GamePlayerOrderCatalogFields.Repeatable);
        var oncePerSeason = ReadBoolean(element, GamePlayerOrderCatalogFields.OncePerSeason);
        var seasonRequired = ReadBoolean(element, GamePlayerOrderCatalogFields.SeasonRequired);
        var selectionKeys = ReadStringArray(element, GamePlayerOrderCatalogFields.SelectionKeys);
        if (selectionKeys.Distinct(StringComparer.Ordinal).Count() != selectionKeys.Count)
        {
            throw new GamePlayerOrderCatalogException("目录条目选择键重复：" + productId);
        }

        var exclusivityGroup = element.TryGetProperty(GamePlayerOrderCatalogFields.ExclusivityGroup, out var group) && group.ValueKind == JsonValueKind.String ? group.GetString() : null;
        if (oncePerSeason && string.IsNullOrEmpty(exclusivityGroup))
        {
            throw new GamePlayerOrderCatalogException("按期一次的条目必须声明互斥组：" + productId);
        }

        var status = ReadIdentifier(element, GamePlayerOrderCatalogFields.Status, MaxIdentifierLength);
        if (!SaleStatuses.Contains(status))
        {
            throw new GamePlayerOrderCatalogException("目录条目状态非法：" + status);
        }

        if (!element.TryGetProperty(GamePlayerOrderCatalogFields.GrantSpec, out var grantSpec) || grantSpec.ValueKind != JsonValueKind.Object)
        {
            throw new GamePlayerOrderCatalogException("目录条目缺少发放规格：" + productId);
        }

        var grantSpecJson = GamePlayerOrderCanonicalJson.Canonicalize(grantSpec);
        return new GamePlayerOrderCatalogItem
        {
            ProductId = productId,
            OfferKey = offerKey,
            ProductType = productType,
            PurchaseKind = element.TryGetProperty(GamePlayerOrderCatalogFields.PurchaseKind, out _) ? ReadIdentifier(element, GamePlayerOrderCatalogFields.PurchaseKind, MaxIdentifierLength) : null,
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
            GrantDigest = GamePlayerOrderCanonicalJson.Sha256Hex(grantSpecJson)
        };
    }

    private static string ReadIdentifier(JsonElement element, string name, int maxLength)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            throw new GamePlayerOrderCatalogException("目录缺少字段：" + name);
        }

        var text = value.GetString() ?? string.Empty;
        if (text.Length == 0 || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw new GamePlayerOrderCatalogException("目录字段长度或字符非法：" + name);
        }

        return text;
    }

    private static bool ReadBoolean(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False))
        {
            throw new GamePlayerOrderCatalogException("目录缺少布尔字段：" + name);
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
            throw new GamePlayerOrderCatalogException("目录字段必须是数组：" + name);
        }

        return value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : string.Empty).ToList();
    }
}