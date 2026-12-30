namespace GameFrameX.Core.Enum.Errors;

/// <summary>声明枚举允许使用的三位号段。跨段枚举为每个子段各声明一次。</summary>
[AttributeUsage(AttributeTargets.Enum, AllowMultiple = true, Inherited = false)]
public sealed class ErrorSegmentAttribute : Attribute
{
    public ErrorSegmentAttribute(int segment, string module, string description)
    {
        Segment = segment;
        Module = module;
        Description = description;
    }

    public int Segment { get; }

    public string Module { get; }

    public string Description { get; }
}
