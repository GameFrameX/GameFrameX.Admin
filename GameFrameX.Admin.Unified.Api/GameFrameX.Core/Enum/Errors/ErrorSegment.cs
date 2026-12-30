namespace GameFrameX.Core.Enum.Errors;

/// <summary>从枚举声明生成的有效号段及其归属。</summary>
public sealed record ErrorSegment(int Segment, ErrorDomain Domain, string Module, Type EnumType, string Description);
