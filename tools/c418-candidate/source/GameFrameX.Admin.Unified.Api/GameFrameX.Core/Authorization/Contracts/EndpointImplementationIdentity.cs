using System.Reflection;

namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>生成跨构建的实现身份，包含闭合类型、返回与参数签名、逐层虚槽和实际映射的接口槽。不使用程序集版本或元数据行号作为持久标识。</summary>
internal static class EndpointImplementationIdentity
{
    internal static IReadOnlyList<MethodInfo> Overrides(MethodInfo method)
    {
        var chain = new List<MethodInfo> { method };
        if (!method.IsVirtual) return chain;
        var root = method.GetBaseDefinition();
        for (var parent = method.DeclaringType?.BaseType; parent != null; parent = parent.BaseType)
        {
            var slot = parent.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .SingleOrDefault(candidate => candidate.IsVirtual && candidate.GetBaseDefinition() == root);
            if (slot != null) chain.Add(slot);
        }

        return chain;
    }

    internal static IEnumerable<MethodInfo> InterfaceSlots(Type concreteType, MethodInfo method)
    {
        var slots = new HashSet<MethodInfo>();
        foreach (var contract in concreteType.GetInterfaces())
        {
            var map = concreteType.GetInterfaceMap(contract);
            for (var i = 0; i < map.TargetMethods.Length; i++)
                if (map.TargetMethods[i] == method || (method.IsVirtual && map.TargetMethods[i].GetBaseDefinition() == method.GetBaseDefinition()))
                    slots.Add(map.InterfaceMethods[i]);
        }

        return slots.OrderBy(Signature, StringComparer.Ordinal);
    }

    internal static string Of(Type concreteType, MethodInfo method)
        => TypeName(concreteType) + "|" + string.Join(">", Overrides(method).Select(Signature))
           + "|" + string.Join("&", InterfaceSlots(concreteType, method).Select(Signature));

    internal static string Signature(MethodInfo method)
        => TypeName(method.DeclaringType!) + "::" + method.Name + "("
           + string.Join(",", method.GetParameters().Select(p => (p.IsOut ? "out " : p.IsIn ? "in " : "") + TypeName(p.ParameterType)))
           + ")->" + TypeName(method.ReturnType);

    private static string TypeName(Type type)
    {
        if (type.IsByRef) return TypeName(type.GetElementType()!) + "&";
        if (type.IsPointer) return TypeName(type.GetElementType()!) + "*";
        if (type.IsArray) return TypeName(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsGenericParameter) return (type.DeclaringMethod == null ? "!" : "!!") + type.GenericParameterPosition;
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        var name = definition.Assembly.GetName().Name + ":" + definition.FullName;
        return type.IsGenericType ? name + "<" + string.Join(",", type.GetGenericArguments().Select(TypeName)) + ">" : name;
    }
}
