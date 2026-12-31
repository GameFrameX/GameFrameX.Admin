using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.File.Dto;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Business.ObjectStorage;
using GameFrameX.Core.Service.User;
using GameFrameX.Entity.Business.ObjectStorage;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Orm.Entity.Filter;
using GameFrameX.ObjectStorage.Abstract;
using Microsoft.AspNetCore.StaticFiles;

namespace GameFrameX.Core.Service.File;

/// <summary>
/// 系统文件服务。
/// <para>上传/下载/删除全部经由 <see cref="IObjectStorageAdapterFactory"/> 解析当前的对象存储配置。</para>
/// <para>业务规则：</para>
/// <list type="bullet">
/// <item>上传必须命中唯一启用的配置；未启用任何配置时直接报错，不做隐式 fallback。</item>
/// <item>下载/删除按文件记录的 <see cref="FileEntity.StorageConfigId"/> 精确解析（即使该配置已被禁用）。</item>
/// <item><see cref="FileEntity.StorageConfigId"/> 为 null 的历史记录按本地 legacy 行为兜底（wwwroot 下原 FilePath）。</item>
/// <item>大小限额直接按字节比较 <see cref="ObjectStorageConfigEntity.MaxFileSizeBytes"/>。</item>
/// <item>MD5 去重包含存储配置、范围、应用、个人所有者与来源模块，禁止跨应用或跨账号复用文件记录。</item>
/// <item>上传 Provider 失败 → 不写文件记录；删除 Provider 失败 → 保留记录并记录日志。</item>
/// </list>
/// </summary>
[ApiDescriptionSettings(Order = 410)]
public class FileService : IAdminApiController
{
    private readonly CurrentUserContext _currentUserContext;
    private readonly SqlSugarRepository<FileEntity> _systemFileRepository;
    private readonly SqlSugarRepository<ObjectStorageConfigEntity> _storageConfigRepository;
    private readonly IObjectStorageAdapterFactory _adapterFactory;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<FileService> _logger;

    public FileService(CurrentUserContext currentUserContext,
        SqlSugarRepository<FileEntity> systemFileRepository,
        SqlSugarRepository<ObjectStorageConfigEntity> storageConfigRepository,
        IObjectStorageAdapterFactory adapterFactory,
        IServiceProvider serviceProvider,
        ILogger<FileService> logger)
    {
        _currentUserContext = currentUserContext;
        _systemFileRepository = systemFileRepository;
        _storageConfigRepository = storageConfigRepository;
        _adapterFactory = adapterFactory;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// 先按应用、文件名和时间窗缩小候选，复核审计工作簿的主体与来源权限后再统计并分页。
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("获取文件分页列表")]
    [ApiDescriptionSettings(Name = "Page")]
    public async Task<SqlSugarPagedList<FileResponse>> PageAsync(PageFileRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_systemFileRepository.Context, "api/file/page");
        var name = input.FileName?.Trim() ?? string.Empty;
        var start = input.StartTime ?? 0;
        var end = input.EndTime ?? long.MaxValue;
        var candidates = _systemFileRepository.AsQueryable()
            .Where(file => file.FileScope == "Application" && file.ApplicationId == applicationId && file.IsDeleted == false)
            .WhereIF(name.Length > 0, file => (file.FileName ?? string.Empty).Contains(name))
            .WhereIF(input.StartTime.HasValue && input.EndTime.HasValue, file => file.CreatedTime >= start && file.CreatedTime <= end);
        var sources = await candidates.Clone().Select(file => file.SourceModule).Distinct().ToListAsync();
        var allowed = await MixedScopeReadGuard.ReadableSourcesAsync(_systemFileRepository.Context, applicationId, sources!);
        var workbooks = await candidates.Clone()
            .Where(file => allowed.Contains(file.SourceModule!) && (file.SourceModule!.ToLower() == "logoperation" || file.SourceModule.ToLower() == "logexception")
                && file.OwnerUserId == _currentUserContext.UserId && file.AuditSuperAdmin == _currentUserContext.SuperAdmin && file.AuditSources != null)
            .Select(file => new FileEntity { Id = file.Id, SourceModule = file.SourceModule, AuditSources = file.AuditSources }).ToListAsync();
        var readable = await MixedScopeReadGuard.ReadableSourcesAsync(_systemFileRepository.Context, applicationId,
            workbooks.SelectMany(file => Sources(file)));
        var visible = new List<long>();
        foreach (var group in workbooks.GroupBy(file => file.SourceModule))
        {
            try { await MixedScopeReadGuard.RequireSourceAsync(_systemFileRepository.Context, applicationId, group.Key, true); }
            catch (GameFrameX.Core.Exceptions.BusinessException) { continue; }
            visible.AddRange(group.Where(file => Sources(file).All(readable.Contains)).Select(file => file.Id));
        }
        var page = await candidates
                                   .Where(file => allowed.Contains(file.SourceModule!)
                                       && ((file.SourceModule!.ToLower() != "logoperation" && file.SourceModule.ToLower() != "logexception") || visible.Contains(file.Id)))
                                   .OrderBy(u => u.CreatedTime, OrderByType.Desc)
                                   .Select<FileResponse>()
                                   .ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in page.Items) { item.Url = string.Empty; }
        return page;
    }

    /// <summary>
    /// 上传当前应用文件；平台自用文件必须显式选择范围并通过平台权限校验。
    /// </summary>
    /// <param name="file"></param>
    /// <param name="path"></param>
    /// <remarks>可选查询参数 fileScope 默认为 Application。选择 Platform 时单独验证平台权限。</remarks>
    /// <returns></returns>
    [DisplayName("上传文件")]
    [ApiDescriptionSettings(Name = "UploadFile")]
    [MixedScoped]
    public async Task<FileResponse> UploadFileAsync([Required] IFormFile file, [FromQuery] string? path)
    {
        return await UploadScopedFileAsync(file, path, await AuthorizeUploadAsync("uploadFile"));
    }

    private async Task<FileResponse> UploadScopedFileAsync(IFormFile file, string? path, UploadOwner owner)
    {
        var systemFile = await HandleUploadFileAsync(file, path, owner);
        return new FileResponse
        {
            Id = systemFile.Id,
            Provider = systemFile.Provider ?? string.Empty,
            StorageConfigId = systemFile.StorageConfigId,
            BucketName = systemFile.BucketName,
            Url = systemFile.FileScope == "Self" && systemFile.SourceModule == "avatar" ? systemFile.Url ?? string.Empty
                : systemFile.FileScope == "Self" && systemFile.SourceModule == "signature" ? "/api/file/selfSignature" : string.Empty,
            SizeKb = systemFile.SizeKb ?? string.Empty,
            Suffix = systemFile.Suffix ?? string.Empty,
            FilePath = systemFile.FilePath ?? string.Empty,
            FileName = systemFile.FileName ?? string.Empty,
        };
    }

    /// <summary>
    /// 上传文件Base64
    /// </summary>
    /// <param name="strBase64"></param>
    /// <param name="fileName"></param>
    /// <param name="contentType"></param>
    /// <param name="path"></param>
    /// <returns></returns>
    private async Task<FileResponse> UploadFileFromBase64Async(string strBase64, string fileName, string contentType, string? path, UploadOwner owner)
    {
        if (string.IsNullOrWhiteSpace(strBase64))
        {
            throw BusinessError.Oh(FileErrorCode.FileNotFound);
        }

        var fileData = Convert.FromBase64String(strBase64);
        using (var ms = new MemoryStream(fileData, writable: false))
        {
            if (string.IsNullOrEmpty(fileName))
            {
                fileName = $"{SnowFlakeIdHelper.Instance.NextId()}.jpg";
            }

            if (string.IsNullOrEmpty(contentType))
            {
                contentType = "image/jpg";
            }

            IFormFile formFile = new FormFile(ms, 0, fileData.Length, "file", fileName)
            {
                Headers = new HeaderDictionary(),
                ContentType = contentType,
            };
            return await UploadScopedFileAsync(formFile, path, owner);
        }
    }

    /// <summary>
    /// 从 Base64 上传文件，沿用与表单上传相同的范围、授权和去重边界。
    /// </summary>
    /// <param name="input"></param>
    /// <remarks>可通过查询参数 fileScope 显式选择 Platform，默认使用当前应用。</remarks>
    /// <returns></returns>
    [DisplayName("上传文件Base64")]
    [HttpPost]
    [ApiDescriptionSettings(Name = "UploadFileFromBase64")]
    [MixedScoped]
    public async Task<FileResponse> UploadFileFromBase64Async(UploadFileFromBase64Request input)
    {
        return await UploadFileFromBase64Async(input.FileDataBase64, input.FileName, input.ContentType, input.Path, await AuthorizeUploadAsync("uploadFileFromBase64"));
    }

    /// <summary>
    /// 批量上传同一范围的文件，所有新记录显式保留当前授权应用或平台归属。
    /// </summary>
    /// <param name="files"></param>
    /// <remarks>批次内每个文件使用相同的 fileScope 查询参数。</remarks>
    /// <returns></returns>
    [DisplayName("上传多文件")]
    [ApiDescriptionSettings(Name = "UploadFiles")]
    [MixedScoped]
    public async Task<List<FileResponse>> UploadFilesAsync([Required] List<IFormFile> files)
    {
        return await UploadBatchAsync(files, await AuthorizeUploadAsync("uploadFiles"));
    }

    private async Task<List<FileResponse>> UploadBatchAsync(List<IFormFile> files, UploadOwner owner)
    {
        var filelist = new List<FileResponse>();
        foreach (var file in files)
        {
            filelist.Add(await UploadScopedFileAsync(file, "", owner));
        }

        return filelist;
    }

    /// <summary>
    /// 根据文件Id或Url下载
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [DisplayName("根据文件Id或Url下载")]
    [ApiDescriptionSettings(Name = "DownloadFile")]
    public async Task<IActionResult> DownloadFileAsync(FileRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(_systemFileRepository.Context, "api/file/downloadFile");
        if (input == null || (input.Id <= 0 && string.IsNullOrWhiteSpace(input.Url)))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var file = await _systemFileRepository.AsQueryable()
            .Where(row => row.FileScope == "Application" && row.ApplicationId == applicationId && row.IsDeleted == false)
            .WhereIF(input.Id > 0, row => row.Id == input.Id)
            .WhereIF(input.Id <= 0, row => row.Url == input.Url).FirstAsync()
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        await RequireAuditWorkbookAsync(file, applicationId);
        await MixedScopeReadGuard.RequireSourceAsync(_systemFileRepository.Context, applicationId, file.SourceModule, true);

        var resolved = await ResolveForExistingFileAsync(file);
        var adapter = resolved.Adapter;
        var context = resolved.Context;
        var objectKey = BuildObjectKey(file);
        var stream = await adapter.OpenReadAsync(context, objectKey, default);
        ApplyNoStoreHeaders();
        var fileName = HttpUtility.UrlEncode(file.FileName, Encoding.GetEncoding("UTF-8"));
        return new FileStreamResult(stream, "application/octet-stream") { FileDownloadName = fileName + file.Suffix, };
    }

    /// <summary>平台文件入口只展示明确 Platform 且来源为文件模块的记录，未知与个人文件均不参与。</summary>
    [PlatformScoped]
    [DisplayName("查询平台文件")]
    [HttpPost("platformPage")]
    [ApiDescriptionSettings(Name = "PlatformPage")]
    public async Task<SqlSugarPagedList<FileResponse>> PlatformPageAsync(PageFileRequest input)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_systemFileRepository.Context, "api/file/platformPage");
        var page = await _systemFileRepository.AsQueryable()
            .Where(file => file.FileScope == "Platform" && file.ApplicationId == null && file.SourceModule == "file" && file.IsDeleted == false)
            .WhereIF(!string.IsNullOrWhiteSpace(input.FileName), file => file.FileName!.Contains(input.FileName!.Trim()))
            .WhereIF(input.StartTime.HasValue, file => file.CreatedTime >= input.StartTime)
            .WhereIF(input.EndTime.HasValue, file => file.CreatedTime <= input.EndTime)
            .OrderBy(file => file.CreatedTime, OrderByType.Desc).Select<FileResponse>().ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in page.Items) { item.Url = string.Empty; }
        return page;
    }

    /// <summary>平台下载再次限定平台归属，不能凭全局文件权限下载应用文件。</summary>
    [PlatformScoped]
    [DisplayName("下载平台文件")]
    [HttpPost("platformDownload")]
    [ApiDescriptionSettings(Name = "PlatformDownload")]
    public async Task<IActionResult> PlatformDownloadAsync(FileRequest input)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_systemFileRepository.Context, "api/file/platformDownload");
        if (input == null || (input.Id <= 0 && string.IsNullOrWhiteSpace(input.Url)))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var file = await _systemFileRepository.AsQueryable()
            .Where(row => row.FileScope == "Platform" && row.ApplicationId == null && row.SourceModule == "file" && row.IsDeleted == false)
            .WhereIF(input.Id > 0, row => row.Id == input.Id)
            .WhereIF(input.Id <= 0, row => row.Url == input.Url).FirstAsync()
            ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var resolved = await ResolveForExistingFileAsync(file);
        var stream = await resolved.Adapter.OpenReadAsync(resolved.Context, BuildObjectKey(file), default);
        ApplyNoStoreHeaders();
        return new FileStreamResult(stream, "application/octet-stream") { FileDownloadName = file.FileName + file.Suffix };
    }

    /// <summary>
    /// 删除文件
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    [DisplayName("删除文件")]
    [MixedScoped]
    public async Task DeleteFileAsync(DeleteFileRequest input)
    {
        var file = await _systemFileRepository.GetFirstAsync(u => u.Id == input.Id)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        await RequireFileWriteAsync(file, "api/file/delete");

        // 删除对象存储对象；Provider 失败时保留记录并记录日志，不删除 DB 行。
        try
        {
            var resolved = await ResolveForExistingFileAsync(file);
            var adapter = resolved.Adapter;
            var context = resolved.Context;
            var objectKey = BuildObjectKey(file);
            await adapter.DeleteAsync(context, objectKey, default);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "删除对象存储文件失败，保留文件记录。FileId={FileId} StorageConfigId={StorageConfigId}", file.Id, file.StorageConfigId);
            throw BusinessError.Oh(FileErrorCode.DeletionFailed);
        }

        await _systemFileRepository.DeleteAsync(file);
    }

    /// <summary>
    /// 更新文件
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [ApiDescriptionSettings(Name = "Update")]
    [HttpPost]
    [DisplayName("更新文件")]
    [MixedScoped]
    public async Task UpdateFileAsync(FileRequest input)
    {
        var file = await _systemFileRepository.GetFirstAsync(u => u.Id == input.Id)
                   ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        await RequireFileWriteAsync(file, "api/file/update");

        await _systemFileRepository.UpdateAsync(u => new FileEntity { FileName = input.FileName, }, u => u.Id == input.Id);
    }

    /// <summary>
    /// 获取文件
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    private async Task<FileEntity> GetFileAsync([FromQuery] FileRequest input)
    {
        var file = await _systemFileRepository.GetFirstAsync(u => u.Id == input.Id);
        return file ?? throw BusinessError.Oh(FileErrorCode.FileNotFound);
    }

    /// <summary>上传平台自用文件。</summary>
    [PlatformScoped, HttpPost("platformUploadFile"), DisplayName("上传平台文件")]
    [ApiDescriptionSettings(Name = "PlatformUploadFile")]
    public async Task<FileResponse> PlatformUploadFileAsync([Required] IFormFile file)
    {
        return await UploadScopedFileAsync(file, null, await AuthorizeUploadAsync("uploadFile", true));
    }

    /// <summary>从 Base64 上传平台自用文件。</summary>
    [PlatformScoped, HttpPost("platformUploadFileFromBase64"), DisplayName("上传平台 Base64 文件")]
    [ApiDescriptionSettings(Name = "PlatformUploadFileFromBase64")]
    public async Task<FileResponse> PlatformUploadFileFromBase64Async(UploadFileFromBase64Request input)
    {
        var owner = await AuthorizeUploadAsync("uploadFileFromBase64", true);
        return await UploadFileFromBase64Async(input.FileDataBase64, input.FileName, input.ContentType, input.Path, owner);
    }

    /// <summary>批量上传平台自用文件。</summary>
    [PlatformScoped, HttpPost("platformUploadFiles"), DisplayName("批量上传平台文件")]
    [ApiDescriptionSettings(Name = "PlatformUploadFiles")]
    public async Task<List<FileResponse>> PlatformUploadFilesAsync([Required] List<IFormFile> files)
    {
        return await UploadBatchAsync(files, await AuthorizeUploadAsync("uploadFiles", true));
    }

    private sealed record UploadOwner(string Scope, long? ApplicationId, long? UserId);

    private async Task<UploadOwner> AuthorizeUploadAsync(string action, bool platformEndpoint = false)
    {
        var query = new HttpContextAccessor().HttpContext?.Request.Query;
        var scope = platformEndpoint ? "Platform" : "Application";
        if (query != null && query.TryGetValue("fileScope", out var scopes))
        {
            if (scopes.Count != 1 || scopes[0] is not ("Application" or "Platform")
                || platformEndpoint && scopes[0] != "Platform")
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
            scope = scopes[0]!;
        }
        if (scope == "Application")
            { return new UploadOwner(scope, await ApplicationMutationGuard.RequireAsync(_systemFileRepository.Context, "api/file/" + action), null); }

        // Both the historic fileScope query and the domain-specific route keep the platform-only boundary.
        if (!_currentUserContext.SuperAdmin)
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        if (platformEndpoint)
            { await MixedScopeReadGuard.RequirePlatformAsync(_systemFileRepository.Context, "api/file/platform" + char.ToUpperInvariant(action[0]) + action[1..]); }
        else
            { BindPlatformAuditScope(); }
        return new UploadOwner(scope, null, null);
    }

    private UploadOwner PersonalUploadOwner()
    {
        if (_currentUserContext.UserId <= 0)
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        BindPlatformAuditScope();
        return new UploadOwner("Self", null, _currentUserContext.UserId);
    }

    private async Task<FileEntity> HandleUploadFileAsync(IFormFile file, string? savePath, UploadOwner owner)
    {
        var fileScope = owner.Scope;
        var ownerUserId = owner.UserId;
        var applicationId = owner.ApplicationId;
        var personal = owner.Scope == "Self";
        var sourceModule = personal ? (savePath == "Upload/Avatar" ? "avatar" : "signature") : "file";
        if (file == null)
        {
            throw BusinessError.Oh(FileErrorCode.FileNotFound);
        }

        // 必须存在唯一启用的对象存储配置。命中 0 条 → 未配置；命中 ≥2 条 → 配置异常（不变量违反）。
        // 两者都明确报错，不 fallback、不静默取首条（spec-review P1：Resolver 遇多条视为配置错误）。
        var activeConfigs = await _storageConfigRepository.AsQueryable().Where(c => c.IsEnabled == true).ToListAsync();
        var config = EnsureSingleActiveConfig(activeConfigs);

        // 大小限额直接按字节比较，避免历史 KB/字节混用导致的 1024 倍偏差。
        if (file.Length > config.MaxFileSizeBytes)
        {
            throw BusinessError.Oh(FileErrorCode.FileSizeExceeded);
        }

        // 内容类型校验：AllowedContentTypesJson 为空表示不限制。
        if (!IsContentTypeAllowed(config, file.ContentType))
        {
            throw BusinessError.Oh(FileErrorCode.FileTypeNotAllowed);
        }

        var suffix = ResolveSuffix(file);
        if (string.IsNullOrWhiteSpace(suffix))
        {
            throw BusinessError.Oh(FileErrorCode.FileExtensionInvalid);
        }

        var sizeKb = ((long)(file.Length / 1024.0)).ToString();
        var path = ResolveUploadPath(savePath, config.PathTemplate);

        // 去重不跨应用、个人所有者和来源模块。
        var fileMd5 = string.Empty;
        if (config.EnableMd5)
        {
            using (var md5Stream = file.OpenReadStream())
            {
                fileMd5 = ComputeMd5(md5Stream);
            }

            var dup = await _systemFileRepository.GetFirstAsync(u => u.StorageConfigId == config.Id
                                                              && u.FileMd5 == fileMd5
                                                              && u.FileScope == fileScope && u.ApplicationId == applicationId
                                                              && u.OwnerUserId == ownerUserId && u.SourceModule == sourceModule
                                                              && u.SizeKb == sizeKb);
            if (dup != null)
            {
                return dup;
            }
        }

        var newFile = new FileEntity
        {
            ApplicationId = applicationId,
            FileScope = fileScope,
            OwnerUserId = ownerUserId,
            SourceModule = sourceModule,
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Provider = config.Provider,
            BucketName = string.Empty,
            FileName = Path.GetFileNameWithoutExtension(file.FileName),
            Suffix = suffix,
            SizeKb = sizeKb,
            FilePath = path,
            FileMd5 = fileMd5,
            StorageConfigId = config.Id,
        };

        var finalName = newFile.Id + suffix;
        var objectKey = string.IsNullOrEmpty(path) ? finalName : path + "/" + finalName;

        // 上传 Provider 失败 → 不写文件记录。ConfigJson 敏感字段解密走进程级缓存（禁止每请求 PBKDF2 派生）
        var adapter = _adapterFactory.Resolve(config.Provider);
        var context = _adapterFactory.BuildContext(config.Provider, ObjectStorageConfigCrypto.DecryptConfigJson(config.Provider, config.ConfigJson), config.PathTemplate);
        try
        {
            using (var uploadStream = file.OpenReadStream())
            {
                await adapter.PutAsync(context, uploadStream, objectKey, file.ContentType, default);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "上传对象存储文件失败。Provider={Provider} StorageConfigId={StorageConfigId}", config.Provider, config.Id);
            throw BusinessError.Oh(FileErrorCode.UploadFailed);
        }

        newFile.BucketName = context.Bucket;
        newFile.Url = fileScope == "Self" && sourceModule == "signature"
            ? "/api/file/selfSignature" : adapter.BuildPublicUrl(context, objectKey);

        // DB 插入若在 Provider 上传成功后失败，必须补偿删除已上传对象，避免孤儿数据（spec-review 执行提示）。
        // 补偿失败时留下不含凭证的运维线索（objectKey + StorageConfigId），不能对调用方报告上传成功。
        try
        {
            await _systemFileRepository.AsInsertable(newFile).ExecuteCommandAsync();
        }
        catch (Exception dbEx)
        {
            try
            {
                await adapter.DeleteAsync(context, objectKey, default);
            }
            catch (Exception compEx)
            {
                _logger.LogError(compEx, "对象存储补偿删除失败，存在孤儿对象。objectKey={ObjectKey} StorageConfigId={StorageConfigId}", objectKey, config.Id);
            }

            _logger.LogError(dbEx, "对象存储文件记录插入失败，已尝试补偿删除。objectKey={ObjectKey} StorageConfigId={StorageConfigId}", objectKey, config.Id);
            throw BusinessError.Oh(FileErrorCode.UploadFailed);
        }

        return newFile;
    }

    /// <summary>
    /// 上传头像
    /// </summary>
    /// <param name="file"></param>
    /// <returns></returns>
    [DisplayName("上传头像")]
    [ApiDescriptionSettings(Name = "UploadAvatar")]
    [AuthenticatedOnly]
    public async Task<FileResponse> UploadAvatarAsync([Required] IFormFile file)
    {
        return _currentUserContext.SuperAdmin
            ? await SaveUserAvatarAsync<SystemUserEntity>(file)
            : await SaveUserAvatarAsync<UserEntity>(file);
    }

    /// <summary>
    /// 上传电子签名
    /// </summary>
    /// <param name="file"></param>
    /// <returns></returns>
    [DisplayName("上传电子签名")]
    [ApiDescriptionSettings(Name = "UploadSignature")]
    [AuthenticatedOnly]
    public Task<FileResponse> UploadSignatureAsync([Required] IFormFile file)
    {
        return _currentUserContext.SuperAdmin
            ? SaveUserSignatureAsync<SystemUserEntity>(file)
            : SaveUserSignatureAsync<UserEntity>(file);
    }

    /// <summary>仅返回有效当前账号所引用且由本人持有的未删除签名；对象存储内容经服务端读流，不重定向到公共地址。</summary>
    [AuthenticatedOnly]
    [DisplayName("读取本人电子签名")]
    [HttpGet("selfSignature")]
    [ApiDescriptionSettings(Name = "SelfSignature")]
    public async Task<IActionResult> SelfSignatureAsync()
    {
        var http = new HttpContextAccessor().HttpContext;
        var database = _systemFileRepository.Context;
        if (http?.User.Identity?.IsAuthenticated != true
            || !await AuthenticatedSubjectValidator.IsActiveAsync(database, http.User))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(401); }
        var signature = _currentUserContext.SuperAdmin
            ? await database.Queryable<SystemUserEntity>().Where(user => user.Id == _currentUserContext.UserId).Select(user => user.Signature).FirstAsync()
            : await database.Queryable<UserEntity>().Where(user => user.Id == _currentUserContext.UserId).Select(user => user.Signature).FirstAsync();
        if (!long.TryParse(Path.GetFileNameWithoutExtension(signature), out var fileId))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        var file = await database.Queryable<FileEntity>().ClearFilter()
            .Where(row => row.Id == fileId && row.FileScope == "Self" && row.ApplicationId == null
                && row.SourceModule == "signature" && row.OwnerUserId == _currentUserContext.UserId && row.IsDeleted == false)
            .FirstAsync() ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        BindPlatformAuditScope();
        var resolved = await ResolveForExistingFileAsync(file);
        var stream = await resolved.Adapter.OpenReadAsync(resolved.Context, BuildObjectKey(file), http.RequestAborted);
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return new FileStreamResult(stream, "application/octet-stream");
    }

    /// <summary>
    /// 受控导出文件下载：每次重取均实时校验账号状态、目标应用成员身份、文件应用归属及来源模块读权与导出权。
    /// <para>适用于新生成导出文件及已迁移带明确应用归属的旧导出文件；缺少归属元数据（<c>FileScope!=Application</c>、
    /// <c>ApplicationId</c> 为空或跨应用、<c>SourceModule</c> 缺失或非业务导出源）的历史文件一律按不存在拒绝，禁止 fallback 放行。
    /// 仅撤销导出权限时返回 403 且不影响发货等其他动作；撤销应用授权返回 404；账号失效返回 401。</para>
    /// </summary>
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Required)]
    [NonUnify]
    [DisplayName("下载导出文件")]
    [HttpGet("exportDownload")]
    [ApiDescriptionSettings(Name = "ExportDownload")]
    public async Task<IActionResult> ExportDownloadAsync([FromQuery] BaseIdRequest input)
    {
        var http = new HttpContextAccessor().HttpContext;
        var database = _systemFileRepository.Context;
        if (http?.User.Identity?.IsAuthenticated != true
            || !await AuthenticatedSubjectValidator.IsActiveAsync(database, http.User)
            || !long.TryParse(http.User.FindFirst(ClaimConst.UserId)?.Value, out var userId)
            || userId <= 0)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(401);
        }

        var requestedApplicationId = ApplicationAuthorizationService.ReadRequestedApplicationId(http.Request);
        if (requestedApplicationId is not > 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var authorization = new ApplicationAuthorizationService(database);
        await authorization.RequireMemberRolesAsync(userId, requestedApplicationId.Value);

        if (input == null || input.Id <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var file = await database.Queryable<FileEntity>().ClearFilter()
            .Where(row => row.Id == input.Id
                && row.IsDeleted == false
                && row.FileScope == "Application"
                && row.ApplicationId == requestedApplicationId.Value)
            .FirstAsync();
        if (file == null
            || string.IsNullOrWhiteSpace(file.SourceModule)
            || string.Equals(file.SourceModule, "file", StringComparison.OrdinalIgnoreCase)
            || string.Equals(file.SourceModule, "avatar", StringComparison.OrdinalIgnoreCase)
            || string.Equals(file.SourceModule, "signature", StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        await RequireAuditWorkbookAsync(file, requestedApplicationId.Value);
        await MixedScopeReadGuard.RequireSourceAsync(database, requestedApplicationId.Value, file.SourceModule, true);

        http.Items[ApplicationMutationGuard.AuthorizedApplicationKey] = requestedApplicationId.Value;
        http.Items[ApplicationMutationGuard.SourceModuleKey] = file.SourceModule;
        http.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.PlatformActionKey);

        var resolved = await ResolveForExistingFileAsync(file);
        var stream = await resolved.Adapter.OpenReadAsync(resolved.Context, BuildObjectKey(file), http.RequestAborted);
        ApplyNoStoreHeaders();
        var downloadName = string.IsNullOrWhiteSpace(file.FileName) ? $"{file.Id}{file.Suffix}" : $"{file.FileName}{file.Suffix}";
        return new FileStreamResult(stream, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
        {
            FileDownloadName = downloadName,
        };
    }

    private static void ApplyNoStoreHeaders()
    {
        var http = new HttpContextAccessor().HttpContext;
        if (http == null) { return; }
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private async Task<FileResponse> SaveUserSignatureAsync<TUser>(IFormFile file) where TUser : SystemUserBase, new()
    {
        var repository = _serviceProvider.GetRequiredService<SqlSugarRepository<TUser>>();
        var user = await repository.GetFirstAsync(u => u.Id == _currentUserContext.UserId)
                   ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);

        var response = await UploadScopedFileAsync(file, "Upload/Signature", PersonalUploadOwner());
        var signature = $"{response.FilePath}/{response.Name}";
        await repository.UpdateAsync(u => new TUser { Signature = signature, }, u => u.Id == user.Id);

        var previousSignature = user.Signature;
        if (previousSignature != signature && previousSignature?.EndsWith(".png", StringComparison.OrdinalIgnoreCase) == true
            && long.TryParse(Path.GetFileNameWithoutExtension(previousSignature), out var previousFileId))
        {
            // 同一份上传内容可能命中去重，同时被两个身份表中的账号使用。
            var database = repository.Context;
            var usedByPlatform = await database.Queryable<SystemUserEntity>().ClearFilter<ISafeEnabledFilter>()
                                               .AnyAsync(u => u.Signature == previousSignature);
            var usedByBusiness = await database.Queryable<UserEntity>().ClearFilter<ISafeEnabledFilter>()
                                               .AnyAsync(u => u.Signature == previousSignature);
            var previous = await _systemFileRepository.GetFirstAsync(item => item.Id == previousFileId);
            if (!usedByPlatform && !usedByBusiness && previous?.FileScope == "Self" && previous.OwnerUserId == _currentUserContext.UserId)
            {
                await DeleteFileAsync(new DeleteFileRequest { Id = previousFileId, });
            }
        }

        return response;
    }

    /// <summary>本人头像仅写当前账号，旧文件清理仍核对个人所有者。</summary>
    private async Task<FileResponse> SaveUserAvatarAsync<TUser>(IFormFile file) where TUser : SystemUserBase, new()
    {
        var repository = _serviceProvider.GetRequiredService<SqlSugarRepository<TUser>>();
        var user = await repository.GetFirstAsync(item => item.Id == _currentUserContext.UserId)
                   ?? throw BusinessError.Oh(SystemUserErrorCode.AccountNotFound);
        var response = await UploadScopedFileAsync(file, "Upload/Avatar", PersonalUploadOwner());
        await repository.UpdateAsync(item => new TUser { Avatar = $"{response.FilePath}/{response.Name}" }, item => item.Id == user.Id);
        if (long.TryParse(Path.GetFileNameWithoutExtension(user.Avatar), out var previousId) && previousId != response.Id)
        {
            var previous = await _systemFileRepository.GetFirstAsync(item => item.Id == previousId);
            if (previous?.FileScope == "Self" && previous.OwnerUserId == _currentUserContext.UserId)
                { await DeleteFileAsync(new DeleteFileRequest { Id = previousId }); }
        }
        return response;
    }

    /// <summary>在对象存储副作用之前核对文件真实范围，未知历史文件不可操作。</summary>
    private async Task RequireFileWriteAsync(FileEntity file, string route)
    {
        if (file.FileScope == "Self")
        {
            if (file.OwnerUserId != _currentUserContext.UserId || _currentUserContext.UserId <= 0)
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
            BindPlatformAuditScope();
            return;
        }
        if (file.FileScope == "Platform" && file.ApplicationId == null)
        {
            if (!_currentUserContext.SuperAdmin)
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
            BindPlatformAuditScope();
            return;
        }
        var applicationId = await ApplicationMutationGuard.RequireAsync(_systemFileRepository.Context, route);
        ApplicationMutationGuard.RequireSameApplication(applicationId, file.ApplicationId);
        if (file.FileScope != "Application" || file.SourceModule != "file")
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
    }

    private static void BindPlatformAuditScope()
    {
        var context = new HttpContextAccessor().HttpContext;
        if (context == null) { return; }
        context.Items[GameFrameX.Core.Service.Application.ApplicationMutationGuard.PlatformActionKey] = true;
        context.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.AuthorizedApplicationKey);
        context.Items.Remove(GameFrameX.Core.Service.Application.ApplicationMutationGuard.SourceModuleKey);
    }

    /// <summary>
    /// 解析既有文件的 Adapter + Context：StorageConfigId 命中则按精确配置（即使已禁用）；
    /// 无配置的本地导出记录使用写入时的文件路径。
    /// </summary>
    private async Task<ResolvedFileAdapter> ResolveForExistingFileAsync(FileEntity file)
    {
        if (file.StorageConfigId.HasValue && file.StorageConfigId.Value > 0)
        {
            var config = await _storageConfigRepository.GetFirstAsync(c => c.Id == file.StorageConfigId.Value);
            if (config != null)
            {
                var adapter = _adapterFactory.Resolve(config.Provider);
                var context = _adapterFactory.BuildContext(config.Provider, ObjectStorageConfigCrypto.DecryptConfigJson(config.Provider, config.ConfigJson), config.PathTemplate);
                return new ResolvedFileAdapter(adapter, context);
            }
        }

        // 导出服务允许显式本地存储。配置失效时禁止改用相同路径的本地文件。
        if (file.StorageConfigId.HasValue || !string.Equals(file.Provider, "local", StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var localAdapter = _adapterFactory.Resolve("local");
        var localContext = _adapterFactory.BuildContext("local", "{}", file.FilePath ?? "Upload");
        return new ResolvedFileAdapter(localAdapter, localContext);
    }

    private static string BuildObjectKey(FileEntity file)
    {
        var finalName = file.Id + (file.Suffix ?? string.Empty);
        return string.IsNullOrEmpty(file.FilePath) ? finalName : file.FilePath + "/" + finalName;
    }

    private static string ResolveUploadPath(string? savePath, string pathTemplate)
    {
        var path = savePath;
        if (string.IsNullOrWhiteSpace(savePath))
        {
            path = string.IsNullOrWhiteSpace(pathTemplate) ? "Upload" : pathTemplate;
            var reg = new Regex(@"(\{.+?})");
            foreach (Match match in reg.Matches(path))
            {
                var str = DateTime.Now.ToString(match.Value.Substring(1, match.Value.Length - 2));
                path = path.Replace(match.Value, str);
            }
        }

        // 路径安全：上传路径必须受控相对路径，禁止绝对路径与跨根 ".."，防止逃逸对象存储根。
        // path 至此必非 null：savePath 非空时由 savePath 直接赋值，savePath 空白时由 pathTemplate 或 "Upload" 兜底。
        path ??= "Upload";
        EnsureSafeRelativePath(path);
        return path;
    }

    /// <summary>
    /// 校验存在且仅存在一条启用的对象存储配置。
    /// <para>命中 0 条：上传明确报错“未配置”，不 fallback 到平台/本地。</para>
    /// <para>命中 ≥2 条：视为唯一活动配置不变量被违反（并发竞态/回填 bug/手工改库），明确报错，不静默取首条。</para>
    /// </summary>
    /// <param name="activeConfigs">启用的配置列表。</param>
    /// <returns>唯一启用配置。</returns>
    internal static ObjectStorageConfigEntity EnsureSingleActiveConfig(List<ObjectStorageConfigEntity> activeConfigs)
    {
        if (activeConfigs == null || activeConfigs.Count == 0)
        {
            throw BusinessError.Oh(FileErrorCode.StorageDisabled);
        }

        if (activeConfigs.Count > 1)
        {
            throw BusinessError.Oh(FileErrorCode.MultipleProvidersEnabled);
        }

        return activeConfigs[0];
    }

    /// <summary>
    /// 校验上传路径为受控相对路径：拒绝绝对路径、拒绝跨根 ".." 段。
    /// <para>P0 安全红线：用户可通过 UploadFileAsync 的 path 参数传入任意值，未校验会导致对象键逃逸 wwwroot 根目录。</para>
    /// </summary>
    /// <param name="path"></param>
    private static void EnsureSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (Path.IsPathRooted(path))
        {
            throw BusinessError.Oh(FileErrorCode.AbsolutePathForbidden);
        }

        var segments = path.Replace('\\', '/').Split(new[] { '/', }, StringSplitOptions.None);
        foreach (var segment in segments)
        {
            if (segment == "..")
            {
                throw BusinessError.Oh(FileErrorCode.ParentPathForbidden);
            }
        }
    }

    private static string ResolveSuffix(IFormFile file)
    {
        var suffix = Path.GetExtension(file.FileName).ToLower();
        if (string.IsNullOrWhiteSpace(suffix))
        {
            var contentTypeProvider = new FileExtensionContentTypeProvider();
            suffix = contentTypeProvider.Mappings.FirstOrDefault(u => u.Value == file.ContentType).Key;
            // 修改 image/jpeg 类型返回的 .jpe 后缀
            if (suffix == ".jpe")
            {
                suffix = ".jpg";
            }
        }

        return suffix ?? string.Empty;
    }

    private static bool IsContentTypeAllowed(ObjectStorageConfigEntity config, string contentType)
    {
        if (string.IsNullOrWhiteSpace(config.AllowedContentTypesJson))
        {
            return true;
        }

        try
        {
            var allowed = JsonHelper.Deserialize<List<string>>(config.AllowedContentTypesJson, JsonSerializerOptions.Default);
            if (allowed == null || allowed.Count == 0)
            {
                return true;
            }

            return allowed.Contains(contentType);
        }
        catch
        {
            // 配置 JSON 非法时不误杀上传，交由上层其它规则处理。
            return true;
        }
    }

    private static string ComputeMd5(Stream stream)
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
        {
            var hash = md5.ComputeHash(stream);
            stream.Position = 0;
            return Convert.ToBase64String(hash);
        }
    }
    private static string[] Sources(FileEntity file) => file.AuditSources == string.Empty ? Array.Empty<string>() : file.AuditSources!.Split(',');

    /// <summary>复核工作簿生成者、行级可见性和全部来源权限；未能证明整簿可见时在打开对象流前拒绝。</summary>
    private async Task RequireAuditWorkbookAsync(FileEntity file, long applicationId)
    {
        if (file.SourceModule?.ToLowerInvariant() is not ("logoperation" or "logexception")) { return; }
        if (file.OwnerUserId != _currentUserContext.UserId || file.AuditSuperAdmin != _currentUserContext.SuperAdmin || file.AuditSources == null)
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        var sources = Sources(file);
        var readable = await MixedScopeReadGuard.ReadableSourcesAsync(_systemFileRepository.Context, applicationId, sources);
        if (!sources.All(readable.Contains))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
    }

}
