namespace GameFrameX.Core.Export;

/// <summary>显式授权模式下允许导出该属性。忽略、敏感和类型限制始终优先。</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class ExportableAttribute : Attribute
{
}
