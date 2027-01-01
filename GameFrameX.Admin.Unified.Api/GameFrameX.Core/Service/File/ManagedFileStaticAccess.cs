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

    private static readonly string[] ProtectedDirectoryPrefixes =
    {
        "/upload/", "/uploads/", "/export/", "/exports/", "/protected/", "/private/", "/files/"
    };

    private static readonly HashSet<string> ProtectedDocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xlsx", ".xls", ".csv", ".tsv", ".zip", ".tar", ".gz", ".pdf", ".doc", ".docx", ".txt", ".json", ".log", ".bak", ".sql"
    };

    /// <summary>
    /// 校验静态路径是否允许匿名直接提供服务。
    /// <para>旧版导出文件、缺失元数据/未知归属文件、旧主机 URL 记录、托管上传/导出目录下文件及文档类后缀一律拒绝，
    /// 仅显式标记为 <c>FileScope=Self</c>、<c>SourceModule=avatar</c>、无应用归属、有效所有者且未软删的头像，
    /// 以及非托管目录的纯静态品牌资源（如 <c>/images/logo.png</c>）允许静态服务。</para>
    /// </summary>
    public static async Task<bool> CanServeAsync(ISqlSugarClient database, string path, string absoluteUrl)
    {
        var normalized = NormalizePath(path);
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        var trimmed = normalized.TrimStart('/');
        var name = Path.GetFileNameWithoutExtension(normalized);
        var generated = long.TryParse(name, out var id) && id > 0;
        var suffix = Path.GetExtension(normalized);

        var candidates = await database.Queryable<FileEntity>().ClearFilter()
            .Where(file => file.Url == path || file.Url == normalized || file.Url == trimmed || file.Url == absoluteUrl
                           || (generated && file.Id == id)
                           || (file.Url != null && file.Url.EndsWith(normalized))
                           || (file.FileName == name && (file.Suffix == suffix || string.IsNullOrEmpty(suffix))))
            .ToListAsync();
        var files = candidates.Where(file => MatchesPath(file, path, normalized, trimmed, absoluteUrl, generated, id)).ToList();
        if (files.Count == 0)
        {
            if (generated)
            {
                return false;
            }

            if (ProtectedDirectoryPrefixes.Any(prefix => normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(suffix) && ProtectedDocumentExtensions.Contains(suffix))
            {
                return false;
            }

            return true;
        }

        // 同一物理对象若存在多份归属记录，只有全部为明确的公开头像素材才允许静态服务。
        return files.All(file => file.IsDeleted == false && file.ApplicationId == null
                                                         && file.FileScope == "Self" && file.OwnerUserId > 0 && file.SourceModule == "avatar");
    }

    private static string NormalizePath(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return string.Empty;
        }

        var withoutQuery = rawPath.Split('?', '#')[0];
        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(withoutQuery);
        }
        catch
        {
            decoded = withoutQuery;
        }

        var normalized = decoded.Replace('\\', '/').Trim();
        while (normalized.Contains("//", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("//", "/", StringComparison.Ordinal);
        }

        return normalized.StartsWith('/') ? normalized : "/" + normalized;
    }

    private static bool MatchesPath(FileEntity file, string rawPath, string normalized, string trimmed, string absoluteUrl, bool generated, long id)
    {
        if (generated && file.Id == id)
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(file.Url))
        {
            if (string.Equals(file.Url, rawPath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(file.Url, normalized, StringComparison.OrdinalIgnoreCase)
                || string.Equals(file.Url, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(file.Url, absoluteUrl, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (Uri.TryCreate(file.Url, UriKind.Absolute, out var uri)
                && string.Equals(NormalizePath(uri.AbsolutePath), normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(NormalizePath(file.Url), normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var directory = (file.FilePath ?? string.Empty).Replace('\\', '/').Trim('/');
        var fileSuffix = file.Suffix ?? string.Empty;
        var idPath = string.IsNullOrEmpty(directory) ? $"/{file.Id}{fileSuffix}" : $"/{directory}/{file.Id}{fileSuffix}";
        if (string.Equals(idPath, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(file.FileName))
        {
            var namedPath = string.IsNullOrEmpty(directory) ? $"/{file.FileName}{fileSuffix}" : $"/{directory}/{file.FileName}{fileSuffix}";
            if (string.Equals(namedPath, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}