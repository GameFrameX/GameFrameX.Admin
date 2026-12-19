using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Client.Api.GamePurchaseOrder.Services;

/// <summary>
/// 发布权威商品目录：同一应用的同一版本只能发布一次，同版本不同内容视为冲突；重复发布相同内容幂等。
/// </summary>
/// <remarks>
/// Publishes the authoritative catalog. A version of an application is published once; different content for an existing version is a conflict,
/// while republishing identical content is idempotent.
/// </remarks>
public sealed class PurchaseOrderCatalogPublisher
{
    private readonly ISqlSugarClient _database;

    /// <summary>
    /// 以主库连接创建发布器。
    /// </summary>
    /// <remarks>
    /// Creates the publisher with the main database connection.
    /// </remarks>
    /// <param name="database">主库连接 / Main database connection</param>
    public PurchaseOrderCatalogPublisher(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <summary>
    /// 发布目录正文并返回规范化摘要。
    /// </summary>
    /// <remarks>
    /// Publishes the catalog content and returns the canonical digest.
    /// </remarks>
    /// <param name="applicationId">所属应用 / Owning application</param>
    /// <param name="contentJson">目录 JSON 原文 / Raw catalog JSON</param>
    /// <returns>目录摘要 / Catalog digest</returns>
    /// <exception cref="PurchaseOrderCatalogException">文档不合法或同版本内容冲突时抛出 / Thrown when the document is malformed or the version content conflicts</exception>
    public async Task<string> PublishAsync(long applicationId, string contentJson)
    {
        var document = PurchaseOrderCatalogDocument.Parse(contentJson);
        await _database.Ado.BeginTranAsync();
        try
        {
            var existing = await _database.Queryable<GameOrderCatalogEntity>()
                .Where(row => row.ApplicationId == applicationId && row.CatalogVersion == document.CatalogVersion)
                .FirstAsync();
            if (existing != null)
            {
                await _database.Ado.CommitTranAsync();
                if (existing.Digest != document.Digest)
                {
                    throw new PurchaseOrderCatalogException("目录版本 " + document.CatalogVersion + " 已发布且内容不同，已发布版本不可变更");
                }

                return existing.Digest;
            }

            await _database.Insertable(new GameOrderCatalogEntity
            {
                ApplicationId = applicationId,
                CatalogVersion = document.CatalogVersion,
                Digest = document.Digest,
                Content = contentJson,
                Status = PurchaseOrderCatalogStatus.Enabled,
            }).ExecuteCommandAsync();
            await _database.Ado.CommitTranAsync();
            return document.Digest;
        }
        catch
        {
            await _database.Ado.RollbackTranAsync();
            throw;
        }
    }
}
