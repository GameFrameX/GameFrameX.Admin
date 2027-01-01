using GameFrameX.Core.Service;
using GameFrameX.Application.Audit.Logging.Dto;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Logging;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Log;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Audit.Logging;

[PlatformScoped]
public sealed class GlobalLogExceptionController : BaseController
{
    private readonly GlobalLogExceptionService _service;

    public GlobalLogExceptionController(GlobalLogExceptionService service)
    {
        _service = service;
    }

    /// <summary>导出异常日志</summary>
    /// <param name="input">导出参数</param>
    [ActionName("export")]
    [HttpPost]
    [DisplayName("导出异常日志")]
    [NonUnify]
    public Task<IActionResult> ExportLogExAsync([FromBody] LogRequest input)
    {
        return _service.ExportLogExAsync(input);
    }

    /// <summary>获取日志分页列表</summary>
    /// <param name="input">分页查询参数</param>
    [HttpPost]
    [DisplayName("获取日志分页列表")]
    [SuppressMonitor]
    public Task<SqlSugarPagedList<LogOperationFields>> PageAsync([FromBody] PageLogRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>清空当前入口内有来源读取权的日志；未知和其他范围记录保留。</summary>
    [HttpPost]
    [DisplayName("清空日志")]
    public Task<bool> ClearAsync()
    {
        return _service.ClearAsync();
    }
}
