using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Dictionary.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Dictionary;

[PlatformScoped]
public sealed class GlobalDictionaryTypeController : BaseController
{
    private readonly GlobalDictionaryTypeService _service;

    public GlobalDictionaryTypeController(GlobalDictionaryTypeService service)
    {
        _service = service;
    }

    /// <summary>获取字典类型分页列表</summary>
    [HttpPost]
    [DisplayName("获取字典类型分页列表")]
    public Task<SqlSugarPagedList<GlobalDictionaryTypeResponse>> PageAsync([FromBody] PageDictionaryTypeRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>获取字典类型列表</summary>
    [ActionName("list")]
    [HttpGet]
    [DisplayName("获取字典类型列表")]
    public Task<List<GlobalDictionaryTypeResponse>> GetListAsync()
    {
        return _service.GetListAsync();
    }

    /// <summary>获取字典类型-值列表</summary>
    [ActionName("dataList")]
    [HttpGet]
    [DisplayName("获取字典类型-值列表")]
    [AllowAnonymous]
    public Task<List<GlobalDictionaryDataResponse>> GetDataListAsync([FromQuery] GetDataDictionaryTypeRequest input)
    {
        return _service.GetDataListAsync(input);
    }

    /// <summary>添加字典类型</summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("添加字典类型")]
    public Task AddDictionaryTypeAsync([FromBody] AddDictionaryTypeRequest input)
    {
        return _service.AddDictionaryTypeAsync(input);
    }

    /// <summary>更新字典类型</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新字典类型")]
    public Task UpdateDictionaryTypeAsync([FromBody] UpdateDictionaryTypeRequest input)
    {
        return _service.UpdateDictionaryTypeAsync(input);
    }

    /// <summary>删除字典类型</summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除字典类型")]
    public Task DeleteDictionaryTypeAsync([FromBody] DeleteDictionaryTypeRequest input)
    {
        return _service.DeleteDictionaryTypeAsync(input);
    }

    /// <summary>获取字典类型详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取字典类型详情")]
    public Task<GlobalDictionaryTypeResponse> GetDetailAsync([FromQuery] DictionaryTypeRequest input)
    {
        return _service.GetDetailAsync(input);
    }

    /// <summary>修改字典类型状态</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("修改字典类型状态")]
    public Task SetStatusAsync([FromBody] DictionaryTypeRequest input)
    {
        return _service.SetStatusAsync(input);
    }

    /// <summary>获取所有字典集合</summary>
    [ActionName("allDictionaryList")]
    [HttpGet]
    [DisplayName("获取所有字典集合")]
    [AuthenticatedOnly]
    public Task<List<GlobalDictionaryTypeResponse>> GetAllDictionaryListAsync()
    {
        return _service.GetAllDictionaryListAsync();
    }
}
