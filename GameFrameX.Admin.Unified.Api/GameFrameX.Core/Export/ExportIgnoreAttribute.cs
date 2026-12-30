namespace GameFrameX.Core.Export;

/// <summary>允许页面读取，但不允许写入导出工作簿。</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class ExportIgnoreAttribute : Attribute
{
}
