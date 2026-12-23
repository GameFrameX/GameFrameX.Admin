using GameFrameX.Foundation.Json;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Client.Api.GamePurchaseOrder.Dto;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 校验并规范化建单请求。只做格式与长度校验，不访问数据库；任何覆盖金额、奖励或账号的字段都不在请求类型上，因此无法被接受。
/// </summary>
/// <remarks>
/// Validates and normalizes a create-order request. Performs format and length checks only, without database access;
/// amount, reward or account override fields are not part of the request type and therefore can never be accepted.
/// </remarks>
public static class PurchaseOrderIntentParser
{
    private const int MaxIdentifierLength = 256;
    private const int MaxOfferKeyLength = 128;
    private const int MaxChannelLength = 32;
    private const int MaxCatalogVersionLength = 64;
    private const int MaxSelectionEntries = 16;

    /// <summary>
    /// 解析并规范化建单请求。
    /// </summary>
    /// <remarks>
    /// Parses and normalizes a create-order request.
    /// </remarks>
    /// <param name="request">建单请求 / Create-order request</param>
    /// <returns>规范化后的购买意图 / Normalized purchase intent</returns>
    /// <exception cref="PurchaseOrderException">请求格式或协议版本非法时抛出 / Thrown when the request format or protocol version is invalid</exception>
    public static PurchaseOrderIntent Parse(CreatePurchaseOrderRequest request)
    {
        if (!string.Equals(request.ProtocolVersion, PurchaseOrderProtocolVersion.Current, StringComparison.Ordinal))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.ProtocolMismatch);
        }

        if (!Guid.TryParseExact(request.ClientRequestId, "D", out var requestKey))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var playerId = ReadCanonicalId(request.PlayerId);
        var areaId = ReadCanonicalId(request.AreaId);
        var productId = ReadToken(request.ProductId, MaxIdentifierLength);
        // 报价键允许为空：单一报价的商品可直接按商品编号解析，多报价商品由目录解析阶段判定缺少消歧。
        var offerKey = string.IsNullOrEmpty(request.OfferKey) ? string.Empty : ReadToken(request.OfferKey, MaxOfferKeyLength);
        var channel = ReadToken(request.Channel.ToLowerInvariant(), MaxChannelLength);
        if (channel.Any(character => character is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-'))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var catalogVersion = ReadToken(request.CatalogVersion, MaxCatalogVersionLength);
        string? seasonId = null;
        if (request.SeasonId != null)
        {
            seasonId = ReadToken(request.SeasonId, MaxIdentifierLength);
        }

        string? selectionJson = null;
        if (request.Selection is { Count: > 0 })
        {
            if (request.Selection.Count > MaxSelectionEntries)
            {
                throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
            }

            var selection = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in request.Selection)
            {
                var key = ReadToken(entry.Key, MaxIdentifierLength);
                if (!selection.TryAdd(key, ReadToken(entry.Value, MaxIdentifierLength)))
                {
                    throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
                }
            }

            selectionJson = PurchaseOrderCanonicalJson.Canonicalize(JsonSerializer.SerializeToElement(selection));
        }

        if (request.DisplayAmountMinor is < 0)
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        var digestInput = PurchaseOrderCanonicalJson.Canonicalize(JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            [PurchaseIntentFingerprintFields.ProtocolVersion] = request.ProtocolVersion,
            [PurchaseIntentFingerprintFields.ClientRequestIdentifier] = requestKey.ToString("D"),
            [PurchaseIntentFingerprintFields.PlayerIdentifier] = playerId.ToString(CultureInfo.InvariantCulture),
            [PurchaseIntentFingerprintFields.AreaIdentifier] = areaId.ToString(CultureInfo.InvariantCulture),
            [PurchaseIntentFingerprintFields.ProductIdentifier] = productId,
            [PurchaseIntentFingerprintFields.OfferKey] = offerKey,
            [PurchaseIntentFingerprintFields.Channel] = channel,
            [PurchaseIntentFingerprintFields.CatalogVersion] = catalogVersion,
            [PurchaseIntentFingerprintFields.SeasonIdentifier] = seasonId,
            [PurchaseIntentFingerprintFields.Selection] = selectionJson == null ? null : JsonHelper.Deserialize<JsonElement>(selectionJson, JsonSerializerOptions.Default),
        }));

        return new PurchaseOrderIntent
        {
            ProtocolVersion = int.Parse(request.ProtocolVersion, CultureInfo.InvariantCulture),
            ClientRequestId = requestKey.ToString("D"),
            PlayerId = playerId,
            AreaId = areaId,
            ProductId = productId,
            OfferKey = offerKey,
            Channel = channel,
            CatalogVersion = catalogVersion,
            SeasonId = seasonId,
            SelectionJson = selectionJson,
            DisplayAmountMinor = request.DisplayAmountMinor,
            Digest = PurchaseOrderCanonicalJson.Sha256Hex(digestInput),
        };
    }

    private static long ReadCanonicalId(string text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0 ||
            !string.Equals(text, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        return value;
    }

    private static string ReadToken(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw new PurchaseOrderException(PurchaseOrderErrorCode.InvalidRequest);
        }

        return text;
    }
}
