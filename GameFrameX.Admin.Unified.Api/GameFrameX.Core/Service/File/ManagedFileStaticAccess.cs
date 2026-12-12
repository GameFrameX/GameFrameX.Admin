using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace GameFrameX.Core.Service.File;

/// <summary>本地托管文件的静态访问防线；应用和未知归属文件必须经下载动作实时授权。</summary>
public static class ManagedFileStaticAccess
{
    /// <summary>在静态文件中间件之前拒绝受保护对象，不写入响应正文或文件存在性细节。</summary>
    public static IApplicationBuilder UseManagedFileStaticAccess(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
            var path = context.Request.Path.Value ?? string.Empty;
            var physical = environment.WebRootFileProvider.GetFileInfo(path);
            if (physical.Exists && !physical.IsDirectory)
            {
                var database = context.RequestServices.GetRequiredService<ISqlSugarClient>();
                if (!await CanServeAsync(database, path, context.Request.Scheme + "://" + context.Request.Host + path))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    context.Response.ContentLength = 0;
                    return;
                }
            }
            await next();
        });
    }

    /// <summary>平台与个人静态素材必须有明确范围；生成文件名缺少记录时也不能退化为公开资源。</summary>
    public static async Task<bool> CanServeAsync(ISqlSugarClient database, string path, string absoluteUrl)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var generated = long.TryParse(name, out var id) && id > 0;
        var files = await database.Queryable<FileEntity>().ClearFilter()
            .Where(file => file.Url == path || file.Url == absoluteUrl || generated && file.Id == id).ToListAsync();
        if (files.Count == 0) return !generated;
        // 同一物理对象若存在多份归属记录，只有全部为明确的公开素材才允许静态服务。
        return files.All(file => file.IsDeleted == false && file.ApplicationId == null
            && file.FileScope == "Self" && file.OwnerUserId > 0 && file.SourceModule == "avatar");
    }
}
