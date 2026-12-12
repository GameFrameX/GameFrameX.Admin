namespace GameFrameX.Core.Export;

/// <summary>
/// 已生成的导出工作簿载荷（二进制内容与下载文件名），供响应流写出及受控文件持久化复用。
/// </summary>
public sealed class ExportedExcelPayload
{
    /// <summary>
    /// 初始化导出工作簿载荷。
    /// </summary>
    /// <param name="bytes">已生成的 Excel 二进制内容。</param>
    /// <param name="fileName">建议下载文件名（含 .xlsx 后缀）。</param>
    public ExportedExcelPayload(byte[] bytes, string fileName)
    {
        Bytes = bytes;
        FileName = fileName;
    }

    /// <summary>
    /// Excel 二进制内容。
    /// </summary>
    public byte[] Bytes { get; }

    /// <summary>
    /// 建议下载文件名（含 .xlsx 后缀）。
    /// </summary>
    public string FileName { get; }
}
