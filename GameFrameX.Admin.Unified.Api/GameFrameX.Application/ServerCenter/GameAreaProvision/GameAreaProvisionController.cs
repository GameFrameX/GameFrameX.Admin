using GameFrameX.Core.Service;
using GameFrameX.Application.ServerCenter.GameAreaProvision.Dto;
using GameFrameX.Core.BaseInputOutput;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ServerCenter.GameAreaProvision;

public sealed class GameAreaProvisionController : BaseController
{
    private readonly GameAreaProvisionService _service;

    public GameAreaProvisionController(GameAreaProvisionService service)
    {
        _service = service;
    }

    /// <summary>获取可选模板（包含禁用行，但不包含已软删行）。</summary>
    [HttpGet]
    [DisplayName("开服模板")]
    public Task<List<GameAreaProvisionTemplateResponse>> TemplatesAsync()
    {
        return _service.TemplatesAsync();
    }

    /// <summary>预览显式克隆字段及必须填写的差异字段，不复制状态与运行时标识。</summary>
    [HttpGet]
    [DisplayName("预览开服配置")]
    public Task<GameAreaProvisionPreviewResponse> PreviewAsync([FromQuery] BaseIdRequest input)
    {
        return _service.PreviewAsync(input);
    }

    /// <summary>以新区服编号为幂等键创建禁用行；同编号但参数不同的请求拒绝覆盖。</summary>
    [HttpPost]
    [DisplayName("创建开服区服")]
    public Task<GameAreaProvisionStatusResponse> CreateAsync([FromBody] GameAreaProvisionCreateRequest input)
    {
        return _service.CreateAsync(input);
    }

    /// <summary>从尚未完成的步骤继续，失败保留已有事实，绝不提前启用。</summary>
    [HttpPost]
    [DisplayName("执行开服")]
    public Task<GameAreaProvisionStatusResponse> ExecuteAsync([FromBody] BaseIdRequest input)
    {
        return _service.ExecuteAsync(input);
    }

    /// <summary>从区服记录和 Online 日历查询四个步骤的事实状态。</summary>
    [HttpGet]
    [DisplayName("查询开服状态")]
    public Task<GameAreaProvisionStatusResponse> StatusAsync([FromQuery] BaseIdRequest input)
    {
        return _service.StatusAsync(input);
    }
}
