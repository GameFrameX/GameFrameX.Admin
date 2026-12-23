using MiniExcelLibs;
using MiniExcelLibs.Attributes;

namespace GameFrameX.Application.Audit.Logging.Dto;

/// <summary>
/// 导出日志数据
/// </summary>
public class ExportLogResponse
{
    [ExcelColumn(Name = "记录器类别名称")] public string LogName { get; set; } = string.Empty;

    [ExcelColumn(Name = "日志级别")] public string LogLevel { get; set; } = string.Empty;

    [ExcelColumn(Name = "事件Id")] public string EventId { get; set; } = string.Empty;

    [ExcelColumn(Name = "日志消息")] public string Message { get; set; } = string.Empty;

    [ExcelColumn(Name = "异常对象")] public string Exception { get; set; } = string.Empty;

    [ExcelColumn(Name = "当前状态值")] public string State { get; set; } = string.Empty;

    /// <summary>生成审计簿时保存行的真实来源，用于下载时逐源复核。</summary>
    [ExcelIgnore] public string? SourceModule { get; set; }

    [ExcelIgnore] public long? LogDateTime { get; set; }

    /// <summary>
    /// 日志记录时间（本地时间字符串，供 Excel 导出展示）。
    /// </summary>
    [ExcelColumn(Name = "日志记录时间")]
    public string LogDateTimeText
    {
        get { return TimerHelper.TimestampSecondsToDateTime(LogDateTime, true) is { } value ? value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : string.Empty; }
    }

    [ExcelColumn(Name = "线程Id")] public int ThreadId { get; set; }

    [ExcelColumn(Name = "请求跟踪Id")] public string TraceId { get; set; } = string.Empty;

    /// <summary>
    /// 将日志数据导出为 Excel 文件结果；当为应用级导出且传入主库与来源路由段时同步持久化受控导出文件记录。
    /// </summary>
    public static async Task<IActionResult> ExportAsExcelAsync(List<ExportLogResponse> logList, string fileNameSuffix, ISqlSugarClient? database = null, string? sourceModule = null)
    {
        using (var stream = new MemoryStream())
        {
            await stream.SaveAsAsync(logList, excelType: ExcelType.XLSX);
            var payload = new GameFrameX.Core.Export.ExportedExcelPayload(stream.ToArray(), DateTime.Now.ToString("yyyyMMddHHmm") + fileNameSuffix + ".xlsx");
            if (database != null && !string.IsNullOrWhiteSpace(sourceModule))
            {
                await GameFrameX.Core.Export.ExportFilePersistence.TryPersistAsync(database, sourceModule, payload, logList.Select(row => row.SourceModule).Distinct().ToArray());
            }

            return GameFrameX.Core.Export.DataExportHelper.BuildFileStreamResult(payload);
        }
    }
}