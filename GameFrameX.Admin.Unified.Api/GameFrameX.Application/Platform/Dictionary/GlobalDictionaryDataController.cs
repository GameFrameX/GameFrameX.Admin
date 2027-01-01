using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Dictionary.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Dictionary;

[PlatformScoped]
public sealed class GlobalDictionaryDataController : BaseController
{
    private readonly GlobalDictionaryDataService _service;

    public GlobalDictionaryDataController(GlobalDictionaryDataService service)
    {
        _service = service;
    }

    /// <summary>获取字典值分页列表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取字典值分页列表")]
    public Task<SqlSugarPagedList<GlobalDictionaryDataResponse>> PageAsync([FromBody] PageDictionaryDataRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>获取字典值列表</summary>
    [ActionName("list")]
    [HttpGet]
    [DisplayName("获取字典值列表")]
    public Task<List<GlobalDictionaryDataResponse>> GetListAsync([FromQuery] GetDataDictionaryDataRequest input)
    {
        return _service.GetListAsync(input);
    }

    /// <summary>增加字典值</summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("增加字典值")]
    public Task AddDictionaryDataAsync([FromBody] AddDictionaryDataRequest input)
    {
        return _service.AddDictionaryDataAsync(input);
    }

    /// <summary>更新字典值</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新字典值")]
    public Task UpdateDictionaryDataAsync([FromBody] UpdateDictionaryDataRequest input)
    {
        return _service.UpdateDictionaryDataAsync(input);
    }

    /// <summary>删除字典值</summary>
    /// <param name="input"></param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除字典值")]
    public Task DeleteDictionaryDataAsync([FromBody] DeleteDictionaryDataRequest input)
    {
        return _service.DeleteDictionaryDataAsync(input);
    }

    /// <summary>获取字典值详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取字典值详情")]
    public Task<GlobalDictionaryDataResponse> GetDetailAsync([FromQuery] DictionaryDataRequest input)
    {
        return _service.GetDetailAsync(input);
    }

    /// <summary>修改字典值状态</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("修改字典值状态")]
    public Task SetStatusAsync([FromBody] DictionaryDataRequest input)
    {
        return _service.SetStatusAsync(input);
    }

    /// <summary>根据字典类型编码获取字典值集合</summary>
    /// <param name="code"></param>
    [ActionName("dataList")]
    [HttpGet("{code}", Name = "GlobalDictionaryDataListByCodeGet")]
    [DisplayName("根据字典类型编码获取字典值集合")]
    [AllowAnonymous]
    public Task<List<GlobalDictionaryDataResponse>> GetDataListAsync([FromRoute] string code)
    {
        return _service.GetDataListAsync(code);
    }

    /// <summary>根据查询条件获取字典值集合</summary>
    [ActionName("dataList")]
    [HttpGet]
    [DisplayName("根据查询条件获取字典值集合")]
    [AllowAnonymous]
    public Task<List<GlobalDictionaryDataResponse>> GetDataListAsync([FromQuery] QueryDictionaryDataRequest input)
    {
        return _service.GetDataListAsync(input);
    }
}
