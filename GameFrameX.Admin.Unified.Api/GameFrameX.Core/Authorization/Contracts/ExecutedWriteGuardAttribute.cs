using System.Reflection;
using System.Runtime.CompilerServices;

namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>由构建器从方法体生成的写复核证据，限定实际方法、参数类型与原始路由。</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class ExecutedWriteGuardAttribute : Attribute
{
    private static readonly ConditionalWeakTable<Assembly, HashSet<(MethodInfo Method, string Route)>> Proofs = new();
    private readonly Type _owner;
    private readonly string _method;
    private readonly string _route;
    private readonly Type[] _parameters;

    public ExecutedWriteGuardAttribute(Type owner, string method, string route, params Type[] parameters)
        => (_owner, _method, _route, _parameters) = (owner, method, route, parameters);

    internal static AuthorizationDeclaration? Source(AuthorizationActionInput input)
    {
        var method = input.Action;
        if (method.DeclaringType != input.ConcreteType || !string.Equals(input.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
            || method.Module.Assembly.GetName().Name != "GameFrameX.Application")
            return null;

        var route = ApiEndpointIdentity.NormalizeRoutePath(input.RoutePath);
        if (!Proofs.GetValue(method.Module.Assembly, ReadProofs).Contains((method, route))) return null;
        return new AuthorizationDeclaration(AuthorizationMarker.AwaitedApplicationMutation, AuthorizationDeclarationLevel.Method,
            EndpointImplementationIdentity.Signature(method) + " -> ApplicationMutationGuard::RequireAsync(POST " + route + ")");
    }

    private static HashSet<(MethodInfo, string)> ReadProofs(Assembly assembly)
    {
        var rows = new HashSet<(MethodInfo, string)>();
        foreach (var proof in assembly.GetCustomAttributes<ExecutedWriteGuardAttribute>())
        {
            if (proof._owner.Assembly != assembly) continue;
            var method = proof._owner.GetMethod(proof._method, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                null, proof._parameters, null);
            if (method != null) rows.Add((method, ApiEndpointIdentity.NormalizeRoutePath(proof._route)));
        }
        return rows;
    }
}
