namespace GameFrameX.Core.Export;

/// <summary>
/// 仅允许导出标记 <see cref="ExportableAttribute"/> 的属性。
/// 对于无法在响应类上标记的继承属性，使用 nameof 在响应类上单独授权。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class ExplicitExportAttribute : Attribute
{
    public ExplicitExportAttribute(params string[] inheritedProperties)
    {
        InheritedProperties = inheritedProperties;
    }

    public IReadOnlyList<string> InheritedProperties { get; }
}
