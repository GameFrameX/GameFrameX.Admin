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
}
