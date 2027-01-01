using System.Collections.Frozen;
using GameFrameX.Core.DependencyInjection;

namespace GameFrameX.Core.Enum.Errors;

/// <summary>首次访问时一次性扫描项目中标记了号段的枚举。全部校验通过后才发布号段及文案。</summary>
public static class ErrorSegmentRegistry
{
    public static FrozenDictionary<int, ErrorSegment> Segments { get; }

    internal static FrozenDictionary<int, ErrorTextAttribute> Texts { get; }

    static ErrorSegmentRegistry()
    {
        var declarations = ProjectTypeCatalog.EffectiveTypes
            .Where(type => type.IsEnum)
            .Select(type => (Type: type, Attributes: type.GetCustomAttributes<ErrorSegmentAttribute>().ToArray()))
            .Where(item => item.Attributes.Length > 0);
        (Segments, Texts) = Build(declarations);
    }

    /// <summary>查找已注册的业务号段，未分配及保留号段返回 null。</summary>
    public static ErrorSegment? Find(int segment)
    {
        return Segments.GetValueOrDefault(segment);
    }

    internal static (FrozenDictionary<int, ErrorSegment> Segments, FrozenDictionary<int, ErrorTextAttribute> Texts)
        Build(IEnumerable<(Type Type, ErrorSegmentAttribute[] Attributes)> declarations)
    {
        var segments = new Dictionary<int, ErrorSegment>();
        var texts = new Dictionary<int, ErrorTextAttribute>();
        foreach (var (type, attributes) in declarations)
        {
            if (global::System.Enum.GetUnderlyingType(type) != typeof(int))
            {
                throw new InvalidOperationException($"{type.Name} 必须是 int 枚举。");
            }

            foreach (var attribute in attributes)
            {
                var segment = attribute.Segment;
                var module = attribute.Module;
                if (string.IsNullOrWhiteSpace(module) || string.IsNullOrWhiteSpace(attribute.Description))
                {
                    throw new InvalidOperationException($"{type.Name} 的号段 {segment} 缺少模块名或说明。");
                }

                var entry = new ErrorSegment(segment, ResolveDomain(segment), module, type, attribute.Description);
                if (!segments.TryAdd(segment, entry))
                {
                    throw new InvalidOperationException($"号段 {segment} 重复登记于 {segments[segment].EnumType.Name} 和 {type.Name}。");
                }
            }

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var code = (int)field.GetRawConstantValue()!;
                if (code is < 10000000 or > 99999999 || !segments.TryGetValue(code / 100000, out var owner) || owner.EnumType != type)
                {
                    throw new InvalidOperationException($"{type.Name}.{field.Name} 的错误码 {code} 必须为本枚举声明号段内的八位数字。");
                }

                var text = field.GetCustomAttribute<ErrorTextAttribute>();
                if (text == null || string.IsNullOrWhiteSpace(text.ZhCN) || string.IsNullOrWhiteSpace(text.EnUS))
                {
                    throw new InvalidOperationException($"{type.Name}.{field.Name} 缺少中英文错误文案。");
                }

                if (!texts.TryAdd(code, text))
                {
                    throw new InvalidOperationException($"{type.Name}.{field.Name} 重复使用错误码 {code}。");
                }
            }
        }

        return (segments.ToFrozenDictionary(), texts.ToFrozenDictionary());
    }

    private static ErrorDomain ResolveDomain(int segment)
    {
        if (global::System.Enum.IsDefined((ReservedErrorSegment)segment))
        {
            throw new InvalidOperationException($"号段 {segment} 已预留或退役。");
        }

        return segment switch
        {
            >= 100 and < 200 => ErrorDomain.System,
            >= 200 and < 300 => ErrorDomain.Protocol,
            >= 300 and < 600 => ErrorDomain.AdminBusiness,
            >= 600 and < 700 => ErrorDomain.GameData,
            >= 700 and < 800 => ErrorDomain.GameTrade,
            _ => throw new InvalidOperationException($"号段 {segment} 不在允许的业务号段范围内。")
        };
    }
}