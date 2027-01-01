using GameFrameX.Foundation.Json;
using System.Text.Json;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder;

public sealed class GamePlayerOrderCatalogService : ITransientDependency
{
    private readonly ISqlSugarClient database;

    public GamePlayerOrderCatalogService(ISqlSugarClient database)
    {
        this.database = database;
    }

    /// <summary>
    /// 读取已发布的目录版本行。
    /// </summary>
    /// <remarks>
    /// Reads a published catalog version row.
    /// </remarks>
    /// <param name="applicationId">应用主键 / Application primary key</param>
    /// <param name="catalogVersion">目录版本 / Catalog version</param>
    /// <returns>目录行；未发布返回 null / Catalog row, or null when not published</returns>
    public async Task<GamePlayerOrderCatalogEntity?> FindCatalogAsync(long applicationId, string catalogVersion)
    {
        return await database.Queryable<GamePlayerOrderCatalogEntity>()
            .Where(catalog => catalog.ApplicationId == applicationId && catalog.CatalogVersion == catalogVersion)
            .FirstAsync();
    }


    public async Task<GamePlayerOrderCatalogItem> ResolveItemAsync(GamePlayerOrderPolicyEntity policy, GamePlayerOrderIntent intent)
    {
        var catalog = await FindCatalogAsync(policy.ApplicationId, policy.CatalogVersion);
        if (catalog == null)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.NotConfigured);
        }

        if (catalog.Status != GamePlayerOrderCatalogStatus.Enabled)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
        }

        var document = GamePlayerOrderCatalogDocument.Parse(catalog.Content);
        if (!string.Equals(document.CatalogVersion, policy.CatalogVersion, StringComparison.Ordinal))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.NotConfigured);
        }

        var candidates = document.ItemsForProduct(intent.ProductId);
        if (candidates.Count != 1)
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
        }

        var item = candidates[0];
        if ((item.OncePerSeason && !item.SeasonRequired) || item.Status != "onSale" || item.ProductType == "subscription"
            || item.PurchaseKind is not (null or "oneTime")
            || (item.ProductType == "permanent" && (item.PurchaseKind != "oneTime" || item.Repeatable)))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.OfferUnavailable);
        }

        var allowedByPolicy = policy.AllowedChannels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(channel => string.Equals(channel, intent.Channel, StringComparison.OrdinalIgnoreCase));
        if (!allowedByPolicy || !item.AllowsChannel(intent.Channel))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.ChannelUnavailable);
        }

        var selectionKeys = intent.SelectionJson == null
            ? new List<string>()
            : JsonHelper.Deserialize<SortedDictionary<string, string>>(intent.SelectionJson, JsonSerializerOptions.Default)!.Keys.ToList();
        if (!item.SelectionKeys.OrderBy(key => key, StringComparer.Ordinal).SequenceEqual(selectionKeys.OrderBy(key => key, StringComparer.Ordinal)))
        {
            throw new GamePlayerOrderException(GamePlayerOrderErrorCode.InvalidRequest);
        }

        return item;
    }
}