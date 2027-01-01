using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.DataBase.Dto;
using GameFrameX.Core.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.DataBase;

[PlatformScoped]
public sealed class SystemDatabaseController : BaseController
{
    private readonly SystemDatabaseService _service;

    public SystemDatabaseController(SystemDatabaseService service)
    {
        _service = service;
    }

    /// <summary>获取库列表</summary>
    [ActionName("list")]
    [HttpGet]
    [DisplayName("获取库列表")]
    public List<string> GetList()
    {
        return _service.GetList();
    }

    /// <summary>获取字段列表</summary>
    [ActionName("columnList")]
    [HttpGet]
    [DisplayName("获取字段列表")]
    public List<DbColumnResponse> GetColumnList([FromQuery] GetColumnListRequest input)
    {
        return _service.GetColumnList(input);
    }

    /// <summary>获取数据库数据类型列表</summary>
    /// <param name="configId"></param>
    [ActionName("dbTypeList")]
    [HttpGet("{configId}")]
    [DisplayName("获取数据库数据类型列表")]
    public List<string> GetDbTypeList([FromRoute] string configId = "main")
    {
        return _service.GetDbTypeList(configId);
    }

    /// <summary>增加列</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("增加列")]
    public void AddColumn([FromBody] DbColumnRequest input)
    {
        _service.AddColumn(input);
    }

    /// <summary>删除列</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("删除列")]
    public void DeleteColumn([FromBody] DeleteDbColumnRequest input)
    {
        _service.DeleteColumn(input);
    }

    /// <summary>编辑列</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("编辑列")]
    public void UpdateColumn([FromBody] UpdateDbColumnRequest input)
    {
        _service.UpdateColumn(input);
    }

    /// <summary>获取表列表</summary>
    /// <param name="configId">ConfigId</param>
    [ActionName("tableList")]
    [HttpGet("{configId}")]
    [DisplayName("获取表列表")]
    public List<DbTableInfo> GetTableList([FromRoute] string configId = "main")
    {
        return _service.GetTableList(configId);
    }

    /// <summary>增加表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("增加表")]
    public void AddTable([FromBody] DbTableRequest input)
    {
        _service.AddTable(input);
    }

    /// <summary>删除表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("删除表")]
    public void DeleteTable([FromBody] DeleteDbTableRequest input)
    {
        _service.DeleteTable(input);
    }

    /// <summary>编辑表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("编辑表")]
    public void UpdateTable([FromBody] UpdateDbTableRequest input)
    {
        _service.UpdateTable(input);
    }
}
