namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 文件错误码（段 310，见 <see cref="ErrorSegmentRegistry"/>；C265 自旧 D 码体系平移）。
/// </summary>
[ErrorSegment(310, "File", "Admin 文件")]
public enum FileErrorCode
{
    /// <summary>
    /// 文件不存在
    /// </summary>
    [ErrorText("文件不存在", "File does not exist")]
    FileNotFound = 31000001,

    /// <summary>
    /// 不允许的文件类型
    /// </summary>
    [ErrorText("不允许的文件类型", "File type is not allowed")]
    FileTypeNotAllowed = 31000002,

    /// <summary>
    /// 文件超过允许大小
    /// </summary>
    [ErrorText("文件超过允许大小", "File exceeds the allowed size")]
    FileSizeExceeded = 31000003,

    /// <summary>
    /// 文件后缀错误
    /// </summary>
    [ErrorText("文件后缀错误", "File extension is invalid")]
    FileExtensionInvalid = 31000004,

    /// <summary>上传路径不能为绝对路径</summary>
    [ErrorText("上传路径不能为绝对路径", "Upload paths must be relative")]
    AbsolutePathForbidden = 31000005,

    /// <summary>上传路径不能包含父级引用（..）</summary>
    [ErrorText("上传路径不能包含父级引用（..）", "Upload paths cannot contain parent references")]
    ParentPathForbidden = 31000006,

    /// <summary>不支持的存储提供商</summary>
    [ErrorText("不支持的存储提供商", "Unsupported storage provider")]
    ProviderUnsupported = 31000007,

    /// <summary>保存对象存储配置失败</summary>
    [ErrorText("保存对象存储配置失败", "Failed to save storage settings")]
    StorageSaveFailed = 31000008,

    /// <summary>存储提供商不可变更，如需切换请新建配置</summary>
    [ErrorText("存储提供商不可变更，如需切换请新建配置", "Create a new configuration to change providers")]
    ProviderImmutable = 31000009,

    /// <summary>对象存储配置不存在</summary>
    [ErrorText("对象存储配置不存在", "Storage configuration not found")]
    StorageNotFound = 31000010,

    /// <summary>对象存储配置异常：存在多个启用配置，请联系管理员仅保留一项</summary>
    [ErrorText("对象存储配置异常：存在多个启用配置，请联系管理员仅保留一项", "Enable only one storage configuration")]
    MultipleProvidersEnabled = 31000011,

    /// <summary>文件上传失败</summary>
    [ErrorText("文件上传失败", "File upload failed")]
    UploadFailed = 31000012,

    /// <summary>文件删除失败</summary>
    [ErrorText("文件删除失败", "File deletion failed")]
    DeletionFailed = 31000013,

    /// <summary>更新对象存储配置失败</summary>
    [ErrorText("更新对象存储配置失败", "Failed to update storage settings")]
    StorageUpdateFailed = 31000014,

    /// <summary>未启用对象存储配置，请联系管理员在「对象存储配置」中启用一项</summary>
    [ErrorText("未启用对象存储配置，请联系管理员在「对象存储配置」中启用一项", "Enable a storage configuration first")]
    StorageDisabled = 31000015,
}
