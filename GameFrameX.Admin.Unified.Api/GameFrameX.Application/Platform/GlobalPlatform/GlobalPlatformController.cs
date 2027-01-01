using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.GlobalPlatform;

[PlatformScoped]
public sealed class GlobalPlatformController : BaseController
{
    private readonly GlobalPlatformService _service;

    public GlobalPlatformController(GlobalPlatformService service)
    {
        _service = service;
    }

    /// <summary>获取平台选择器列表</summary>
    [HttpPost]
    [DisplayName("获取平台选择器列表")]
    [SelectionPermission]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>获取平台选择器列表（字符串 ID）</summary>
    [HttpPost]
    [DisplayName("获取平台选择器列表（字符串 ID）")]
    [SelectionPermission]
    public Task<List<BaseSelectPageStringResponse>> SelectStringAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectStringAsync(input);
    }
}
