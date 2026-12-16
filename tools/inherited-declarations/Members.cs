using System.Reflection;

namespace DeclarationInspection;

/// <summary>按闭合类型与虚方法槽辨识成员，保留实际执行签名。</summary>
/// <remarks>Identifies closed members and their virtual slots.</remarks>
internal static class Members
{
    internal const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    internal static string Name(Type type)
    {
        if (type.IsByRef) return Name(type.GetElementType()!) + "&";
        if (type.IsArray) return Name(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsGenericParameter) return type.Name;
        if (!type.IsGenericType) return type.FullName ?? type.Name;
        return GenericName(type, Name, "<", ", ", ">", "+");
    }

    // CLR 嵌套类型携带外层的类型实参，每层只消费该层自己引入的元数。
    internal static string GenericName(Type type, Func<Type, string> format, string open, string separator, string close, string nested)
    {
        var levels = new Stack<Type>();
        for (var level = type; level != null; level = level.DeclaringType) levels.Push(level);
        var arguments = type.GetGenericArguments();
        var consumed = 0;
        var names = new List<string>();
        foreach (var level in levels)
        {
            var arity = level.GetGenericArguments().Length - consumed;
            var part = level.Name.Split('`')[0];
            if (arity > 0) part += open + string.Join(separator, arguments.Skip(consumed).Take(arity).Select(format)) + close;
            names.Add(part);
            consumed += arity;
        }
        return (type.Namespace == null ? "" : type.Namespace + ".") + string.Join(nested, names);
    }

    internal static string Signature(MethodInfo method) =>
        $"{Name(method.DeclaringType!)}.{method.Name}({string.Join(", ", method.GetParameters().Select(p => Name(p.ParameterType)))}) -> {Name(method.ReturnType)}";

    internal static IEnumerable<Type> Hierarchy(Type type)
    {
        for (Type? current = type; current != null && current != typeof(object); current = current.BaseType)
            yield return current;
    }

    internal static bool Same(MethodInfo left, MethodInfo right) =>
        left.DeclaringType == right.DeclaringType && left.HasSameMetadataDefinitionAs(right);

    /// <summary>沿同一虚方法槽从执行成员追溯至首次声明。</summary>
    /// <remarks>Walks the actual override chain from dispatch target to original declaration.</remarks>
    /// <param name="method">实际执行方法 / Dispatched method</param>
    /// <returns>由近及远的方法声明 / Method declarations from nearest to farthest</returns>
    internal static IEnumerable<MethodInfo> Chain(MethodInfo method)
    {
        // 同名隐藏和重载具有不同的槽根；直接继承只出现一次。
        var slot = method.GetBaseDefinition();
        return Hierarchy(method.DeclaringType!).SelectMany(t => t.GetMethods(Declared))
            .Where(m => Same(m.GetBaseDefinition(), slot));
    }

    /// <summary>读取闭合服务中确实映射到执行方法的接口成员。</summary>
    /// <remarks>Finds interface members mapped to the executing method on the closed type.</remarks>
    /// <param name="service">闭合服务类型 / Closed service type</param>
    /// <param name="method">执行方法 / Dispatched method</param>
    /// <returns>真实映射的接口方法 / Mapped interface methods</returns>
    internal static MethodInfo[] Contracts(Type service, MethodInfo method) =>
        service.GetInterfaces().Select(service.GetInterfaceMap)
            .SelectMany(map => map.TargetMethods.Select((target, i) => (target, contract: map.InterfaceMethods[i])))
            .Where(pair => Same(pair.target, method) || Same(pair.target.GetBaseDefinition(), method.GetBaseDefinition()))
            .Select(pair => pair.contract).Distinct().OrderBy(Signature, StringComparer.Ordinal).ToArray();
}
