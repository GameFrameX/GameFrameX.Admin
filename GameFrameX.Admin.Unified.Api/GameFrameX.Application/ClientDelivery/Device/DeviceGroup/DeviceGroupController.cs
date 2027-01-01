using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.Device.DeviceGroup.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.Device.DeviceGroup;

public sealed class DeviceGroupController : BaseController
{
    private readonly DeviceGroupService _service;

    public DeviceGroupController(DeviceGroupService service)
    {
        _service = service;
    }

    /// <summary>增加设备码分组</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("新增设备分组")]
    public Task<DeviceGroupResponse> AddAsync([FromBody] AddDeviceGroupRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>获取主库选择器列表。</summary>
    [HttpPost]
    [DisplayName("查询设备分组选项")]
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

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateDeviceGroupRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除</summary>
    [HttpPost]
    [DisplayName("删除")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<DeviceGroupResponse>> PageAsync([FromBody] DeviceGroupRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<DeviceGroupResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
