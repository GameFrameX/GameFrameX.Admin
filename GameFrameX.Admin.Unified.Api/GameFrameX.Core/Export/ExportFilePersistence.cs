using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Business.ObjectStorage;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.ObjectStorage.Abstract;
using Microsoft.Extensions.Logging;

namespace GameFrameX.Core.Export;

/// <summary>
/// 受控导出文件持久化助手。
/// <para>业务导出在完成应用归属与动作授权后，将生成的 Excel 落盘并登记为 <c>FileScope=Application</c> 的
/// <see cref="FileEntity"/>（不生成公开静态 URL），通过响应头返回受控文件标识与受控下载路径；
/// 后续重取统一由 <c>GET /api/file/exportDownload</c> 实时复验账号状态、应用归属与来源导出权限。</para>
/// </summary>
public static class ExportFilePersistence
{
    /// <summary>响应头：本次导出生成的受控文件标识。</summary>
    public const string ExportFileIdHeader = "X-Export-File-Id";

    /// <summary>响应头：本次导出对应的受控重取路径（相对路径，不含令牌或静态外链）。</summary>
    public const string ExportDownloadPathHeader = "X-Export-Download-Path";

    /// <summary>
    /// 在已授权应用导出请求中持久化导出文件，并写入防缓存与受控重取响应头。
    /// </summary>
    /// <param name="database">主库 SqlSugar 客户端。</param>
    /// <param name="sourceModule">来源业务路由段（如 gamePlayerOrder、channelDefinition、logOperation）。</param>
    /// <param name="payload">已生成的 Excel 二进制内容与文件名。</param>
    /// <returns>成功持久化时返回文件记录 Id；非应用上下文或精简测试环境未注册文件基础设施时返回 null。</returns>
    public static async Task<long?> TryPersistAsync(ISqlSugarClient database, string sourceModule, ExportedExcelPayload payload, string?[]? auditSources = null)
    {
        var httpContext = new HttpContextAccessor().HttpContext;
        if (httpContext == null || string.IsNullOrWhiteSpace(sourceModule) || payload.Bytes.Length == 0)
        {
            return null;
        }

        httpContext.Response.Headers.CacheControl = "no-store";
        httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";

        if (!httpContext.Items.TryGetValue(ApplicationMutationGuard.AuthorizedApplicationKey, out var appObj)
            || appObj is not long applicationId || applicationId <= 0)
        {
            return null;
        }

        var adapterFactory = httpContext.RequestServices?.GetService<IObjectStorageAdapterFactory>();
        if (adapterFactory == null)
        {
            return null;
        }

        var fileTable = database.EntityMaintenance.GetTableName<FileEntity>();
        if (string.IsNullOrWhiteSpace(fileTable) || !database.DbMaintenance.IsAnyTable(fileTable, false))
        {
            return null;
        }

        long.TryParse(httpContext.User.FindFirst(ClaimConst.UserId)?.Value, out var ownerUserId);
        var fileId = SnowFlakeIdHelper.Instance.NextId();
        var filePath = $"Export/{sourceModule}";
        var suffix = Path.GetExtension(payload.FileName);
        if (string.IsNullOrWhiteSpace(suffix))
        {
            suffix = ".xlsx";
        }

        var fileName = Path.GetFileNameWithoutExtension(payload.FileName);
        var objectKey = $"{filePath}/{fileId}{suffix}";
        var target = await ResolveStorageAsync(database, adapterFactory, filePath);

        try
        {
            using (var uploadStream = new MemoryStream(payload.Bytes, writable: false))
            {
                await target.Adapter.PutAsync(target.Context, uploadStream, objectKey, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", httpContext.RequestAborted);

                var entity = new FileEntity
                {
                    Id = fileId,
                    ApplicationId = applicationId,
                    FileScope = "Application",
                    SourceModule = sourceModule,
                    OwnerUserId = ownerUserId > 0 ? ownerUserId : null,
                    AuditSuperAdmin = auditSources == null ? null : new GameFrameX.Core.Service.User.CurrentUserContext(new HttpContextAccessor()).SuperAdmin,
                    AuditSources = auditSources == null || auditSources.Any(source => string.IsNullOrWhiteSpace(source) || !source.All(char.IsAsciiLetterOrDigit))
                        ? null : string.Join(",", auditSources.Order(StringComparer.Ordinal)),
                    Provider = target.Provider,
                    StorageConfigId = target.StorageConfigId,
                    BucketName = target.Context.Bucket ?? string.Empty,
                    FileName = fileName,
                    Suffix = suffix,
                    SizeKb = ((long)(payload.Bytes.Length / 1024.0)).ToString(),
                    FilePath = filePath,
                    FileMd5 = string.Empty,
                    // 导出文件绝不暴露静态直链或公共外链，仅经受控下载端点实时鉴权读取。
                    Url = string.Empty,
                    IsDeleted = false,
                };

                try
                {
                    await database.Insertable(entity).ExecuteCommandAsync();
                }
                catch
                {
                    try
                    {
                        await target.Adapter.DeleteAsync(target.Context, objectKey, default);
                    }
                    catch
                    {
                        // 忽略补偿删除次生异常，交由外层记录。
                    }

                    throw;
                }

                httpContext.Response.Headers[ExportFileIdHeader] = fileId.ToString();
                httpContext.Response.Headers[ExportDownloadPathHeader] = $"/api/file/exportDownload?id={fileId}";
                return fileId;
            }
        }
        catch (Exception ex)
        {
            var logger = httpContext.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger(nameof(ExportFilePersistence));
            logger?.LogWarning(ex, "导出文件持久化失败，本次导出仍返回受控响应流。SourceModule={SourceModule} ApplicationId={ApplicationId}", sourceModule, applicationId);
            return null;
        }
    }

    private static async Task<ResolvedStorageTarget> ResolveStorageAsync(ISqlSugarClient database, IObjectStorageAdapterFactory adapterFactory, string fallbackPath)
    {
        var configTable = database.EntityMaintenance.GetTableName<ObjectStorageConfigEntity>();
        if (!string.IsNullOrWhiteSpace(configTable) && database.DbMaintenance.IsAnyTable(configTable, false))
        {
            var activeConfigs = await database.Queryable<ObjectStorageConfigEntity>()
                .Where(item => item.IsEnabled == true && item.IsDeleted == false)
                .ToListAsync();
            if (activeConfigs.Count == 1)
            {
                var config = activeConfigs[0];
                var adapter = adapterFactory.Resolve(config.Provider);
                var context = adapterFactory.BuildContext(config.Provider, ObjectStorageConfigCrypto.DecryptConfigJson(config.Provider, config.ConfigJson), config.PathTemplate);
                return new ResolvedStorageTarget(adapter, context, config.Provider, config.Id);
            }
        }

        var localAdapter = adapterFactory.Resolve("local");
        var localContext = adapterFactory.BuildContext("local", "{}", fallbackPath);
        return new ResolvedStorageTarget(localAdapter, localContext, "local", null);
    }

    private sealed class ResolvedStorageTarget
    {
        public ResolvedStorageTarget(IObjectStorageAdapter adapter, ObjectStorageAdapterContext context, string provider, long? storageConfigId)
        {
            Adapter = adapter;
            Context = context;
            Provider = provider;
            StorageConfigId = storageConfigId;
        }

        public IObjectStorageAdapter Adapter { get; }
        public ObjectStorageAdapterContext Context { get; }
        public string Provider { get; }
        public long? StorageConfigId { get; }
    }
}
