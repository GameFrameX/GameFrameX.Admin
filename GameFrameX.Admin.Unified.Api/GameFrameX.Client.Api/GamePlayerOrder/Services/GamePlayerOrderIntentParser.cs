using GameFrameX.Application.CommerceCenter.GamePlayerOrder;
using System.Globalization;
using System.Text.Json;
using GameFrameX.Client.Api.GamePlayerOrder.Dto;

namespace GameFrameX.Client.Api.GamePlayerOrder.Services;

/// <summary>
/// 校验并规范化建单请求。只做格式与长度校验，不访问数据库；任何覆盖金额或奖励的字段都不在请求类型上，因此无法被接受。
/// </summary>
/// <remarks>
/// Validates and normalizes a create-order request. Performs format and length checks only, without database access;
/// amount or reward override fields are not part of the request type and therefore can never be accepted.
/// </remarks>
public static class GamePlayerOrderIntentParser
{
    private const int MaxIdentifierLength = 256;
    private const int MaxChannelLength = 32;
    private const int MaxSelectionEntries = 16;

    /// <summary>
    /// 解析并规范化建单请求。
    /// </summary>
    /// <remarks>
    /// Parses and normalizes a create-order request.
    /// </remarks>
    /// <param name="request">建单请求 / Create-order request</param>
    /// <returns>规范化后的购买意图 / Normalized purchase intent</returns>
    /// <exception cref="GamePlayerOrderException">请求格式非法时抛出 / Thrown when the request format is invalid</exception>
    public static GamePlayerOrderIntent Parse(GamePlayerOrderCreateRequest request)
    {
        if (request.AppId <= 0)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        var accountId = ReadCanonicalId(request.AccountId);
        var playerId = ReadCanonicalId(request.PlayerId);
        var areaId = ReadCanonicalId(request.AreaId);
        var productId = ReadToken(request.ProductId, MaxIdentifierLength);
        var channel = ReadToken(request.Channel, MaxChannelLength).ToLowerInvariant();
        if (channel.Any(character => character is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-'))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        string? selectionJson = null;
        if (request.Selection is { Count: > 0 })
        {
            if (request.Selection.Count > MaxSelectionEntries)
            {
                throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
            }

            var selection = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in request.Selection)
            {
                var key = ReadToken(entry.Key, MaxIdentifierLength);
                if (!selection.TryAdd(key, ReadToken(entry.Value, MaxIdentifierLength)))
                {
                    throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
                }
            }

            selectionJson = GamePlayerOrderCanonicalJson.Canonicalize(JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(selection, JsonSerializerOptions.Default)));
        }

        return new GamePlayerOrderIntent
        {
            ApplicationId = request.AppId,
            AccountId = accountId,
            PlayerId = playerId,
            AreaId = areaId,
            ProductId = productId,
            Channel = channel,
            SelectionJson = selectionJson,
        };
    }

    private static long ReadCanonicalId(string text)
    {
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0 ||
            !string.Equals(text, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        return value;
    }

    private static string ReadToken(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length > maxLength || text.Any(char.IsControl))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        return text;
    }
}
