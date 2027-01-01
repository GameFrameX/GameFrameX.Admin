using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.ChannelDefinition.Dto;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Export;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.ChannelDefinition;

public sealed class ChannelDefinitionController : BaseController
{
    private readonly ChannelDefinitionService _service;

    public ChannelDefinitionController(ChannelDefinitionService service)
    {
        _service = service;
    }

    /// <summary>获取当前用户可用渠道</summary>
    [HttpGet]
    [DisplayName("获取当前用户可用渠道")]
    public Task<List<AvailableChannelDefinitionResponse>> AvailableAsync([FromQuery] BaseSelectPageRequest input)
    {
        return _service.AvailableAsync(input);
    }

    /// <summary>
    /// 导出主库渠道定义。复用既有 BuildPageQuery，
    /// 仅导出请求列白名单中、未标记 GameFrameX.Core.Export.ExportSensitiveAttribute 的字段，
    /// 保留现有权限校验与导出行数限制。
    /// </summary>
    /// <param name="input">导出请求：查询条件 + 可见列白名单 + 范围（全量受 MaxExportRows 上限保护）。</param>
    [HttpPost]
    [DisplayName("导出业务渠道定义")]
    [NonUnify]
    public Task<IActionResult> ExportAsync([FromBody] DataExportRequest<PageChannelDefinitionRequest> input)
    {
        return _service.ExportAsync(input);
    }

    /// <summary>删除渠道</summary>
    [HttpPost]
    [DisplayName("删除渠道")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>获取选择器列表</summary>
    [HttpPost]
    [DisplayName("获取选择器列表")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>获取选择器列表（字符串 ID）</summary>
    [HttpPost]
    [DisplayName("获取选择器列表（字符串 ID）")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageStringResponse>> SelectStringAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectStringAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<ChannelDefinitionResponse> AddAsync([FromBody] AddChannelDefinitionRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateChannelDefinitionRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<ChannelDefinitionResponse>> PageAsync([FromBody] PageChannelDefinitionRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<ChannelDefinitionResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
