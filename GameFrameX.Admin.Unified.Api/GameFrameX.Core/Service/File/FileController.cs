using GameFrameX.Core.Service;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Service.File.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.File;

public sealed class FileController : BaseController
{
    private readonly FileService _service;

    public FileController(FileService service)
    {
        _service = service;
    }

    /// <summary>先按应用、文件名和时间窗缩小候选，复核审计工作簿的主体与来源权限后再统计并分页。</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取文件分页列表")]
    public Task<SqlSugarPagedList<FileResponse>> PageAsync([FromBody] PageFileRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>上传当前应用文件；平台自用文件必须显式选择范围并通过平台权限校验。</summary>
    /// <remarks>可选查询参数 fileScope 默认为 Application。选择 Platform 时单独验证平台权限。</remarks>
    /// <param name="file">待上传的文件。</param>
    /// <param name="path">可选的存储路径。</param>
    [HttpPost]
    [DisplayName("上传文件")]
    [MixedScoped]
    public Task<FileResponse> UploadFileAsync([Required] IFormFile file, [FromQuery] string? path)
    {
        return _service.UploadFileAsync(file, path);
    }

    /// <summary>从 Base64 上传文件，沿用与表单上传相同的范围、授权和去重边界。</summary>
    /// <remarks>可通过查询参数 fileScope 显式选择 Platform，默认使用当前应用。</remarks>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("上传文件Base64")]
    [MixedScoped]
    public Task<FileResponse> UploadFileFromBase64Async([FromBody] UploadFileFromBase64Request input)
    {
        return _service.UploadFileFromBase64Async(input);
    }

    /// <summary>批量上传同一范围的文件，所有新记录显式保留当前授权应用或平台归属。</summary>
    /// <remarks>批次内每个文件使用相同的 fileScope 查询参数。</remarks>
    [HttpPost]
    [DisplayName("上传多文件")]
    [MixedScoped]
    public Task<List<FileResponse>> UploadFilesAsync([Required] List<IFormFile> files)
    {
        return _service.UploadFilesAsync(files);
    }

    /// <summary>根据文件Id或Url下载</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("根据文件Id或Url下载")]
    public Task<IActionResult> DownloadFileAsync([FromBody] FileRequest input)
    {
        return _service.DownloadFileAsync(input);
    }

    /// <summary>平台文件入口只展示明确 Platform 且来源为文件模块的记录，未知与个人文件均不参与。</summary>
    [HttpPost]
    [DisplayName("查询平台文件")]
    [PlatformScoped]
    public Task<SqlSugarPagedList<FileResponse>> PlatformPageAsync([FromBody] PageFileRequest input)
    {
        return _service.PlatformPageAsync(input);
    }

    /// <summary>平台下载再次限定平台归属，不能凭全局文件权限下载应用文件。</summary>
    [HttpPost]
    [DisplayName("下载平台文件")]
    [PlatformScoped]
    public Task<IActionResult> PlatformDownloadAsync([FromBody] FileRequest input)
    {
        return _service.PlatformDownloadAsync(input);
    }

    /// <summary>删除文件</summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除文件")]
    [MixedScoped]
    public Task DeleteFileAsync([FromBody] DeleteFileRequest input)
    {
        return _service.DeleteFileAsync(input);
    }

    /// <summary>更新文件</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新文件")]
    [MixedScoped]
    public Task UpdateFileAsync([FromBody] FileRequest input)
    {
        return _service.UpdateFileAsync(input);
    }

    /// <summary>上传平台自用文件。</summary>
    [HttpPost]
    [DisplayName("上传平台文件")]
    [PlatformScoped]
    public Task<FileResponse> PlatformUploadFileAsync([Required] IFormFile file)
    {
        return _service.PlatformUploadFileAsync(file);
    }

    /// <summary>从 Base64 上传平台自用文件。</summary>
    [HttpPost]
    [DisplayName("上传平台 Base64 文件")]
    [PlatformScoped]
    public Task<FileResponse> PlatformUploadFileFromBase64Async([FromBody] UploadFileFromBase64Request input)
    {
        return _service.PlatformUploadFileFromBase64Async(input);
    }

    /// <summary>批量上传平台自用文件。</summary>
    [HttpPost]
    [DisplayName("批量上传平台文件")]
    [PlatformScoped]
    public Task<List<FileResponse>> PlatformUploadFilesAsync([Required] List<IFormFile> files)
    {
        return _service.PlatformUploadFilesAsync(files);
    }

    /// <summary>上传头像</summary>
    [HttpPost]
    [DisplayName("上传头像")]
    [AuthenticatedOnly]
    public Task<FileResponse> UploadAvatarAsync([Required] IFormFile file)
    {
        return _service.UploadAvatarAsync(file);
    }

    /// <summary>上传电子签名</summary>
    [HttpPost]
    [DisplayName("上传电子签名")]
    [AuthenticatedOnly]
    public Task<FileResponse> UploadSignatureAsync([Required] IFormFile file)
    {
        return _service.UploadSignatureAsync(file);
    }

    /// <summary>仅返回有效当前账号所引用且由本人持有的未删除签名；对象存储内容经服务端读流，不重定向到公共地址。</summary>
    [HttpGet]
    [DisplayName("读取本人电子签名")]
    [AuthenticatedOnly]
    public Task<IActionResult> SelfSignatureAsync()
    {
        return _service.SelfSignatureAsync();
    }

    /// <summary>
    /// 受控导出文件下载：每次重取均实时校验账号状态、目标应用成员身份、文件应用归属及来源模块读权与导出权。
    ///
    /// 适用于新生成导出文件及已迁移带明确应用归属的旧导出文件；缺少归属元数据（`FileScope!=Application`、
    /// `ApplicationId` 为空或跨应用、`SourceModule` 缺失或非业务导出源）的历史文件一律按不存在拒绝，禁止 fallback 放行。
    /// 仅撤销导出权限时返回 403 且不影响发货等其他动作；撤销应用授权返回 404；账号失效返回 401。
    /// </summary>
    [HttpGet]
    [DisplayName("下载导出文件")]
    [AuthenticatedOnly(ApplicationHeader = ApplicationHeaderRequirement.Required)]
    [NonUnify]
    public Task<IActionResult> ExportDownloadAsync([FromQuery] BaseIdRequest input)
    {
        return _service.ExportDownloadAsync(input);
    }
}
