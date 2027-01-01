using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Const.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Application.Platform.Const;

public sealed class SystemConstController : BaseController
{
    private readonly SystemConstService _service;

    public SystemConstController(SystemConstService service)
    {
        _service = service;
    }

    /// <summary>获取所有常量列表</summary>
    [HttpGet]
    [DisplayName("获取所有常量列表")]
    [AuthenticatedOnly]
    public Task<List<ConstResponse>> ListAsync()
    {
        return _service.GetListAsync();
    }

    /// <summary>根据类名获取常量数据</summary>
    /// <param name="typeName"></param>
    [HttpGet("{typeName}")]
    [DisplayName("根据类名获取常量数据")]
    [AllowAnonymous]
    public Task<List<ConstResponse>> DataAsync([FromRoute] [Required] string typeName)
    {
        return _service.GetDataAsync(typeName);
    }
}
