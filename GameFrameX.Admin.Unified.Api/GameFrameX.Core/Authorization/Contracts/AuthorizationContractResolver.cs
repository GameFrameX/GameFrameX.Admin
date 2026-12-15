using System.Reflection;
using GameFrameX.Core.Service.Base;

namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 按类型与标准操作契约解析端点授权描述的纯函数。
/// <para>输入只有实际 MVC 描述符提供的具体服务类型、动作方法、HTTP 方法与路由；输出是结构描述，不含用户、成员或最终允许结果。
/// 解析规则与运行期一致：标记沿类继承链与同一虚方法链生效，方法上的例外优先于类默认，接口上的声明不会沿实现继承。</para>
/// <para>本类不做任何 IO，也不读缓存；目录登记、请求期复核与只读对照都消费同一份描述。</para>
/// </summary>
public static class AuthorizationContractResolver
{
    /// <summary>诊断码：同一方法上声明了相互排斥的标记。</summary>
    public const string ConflictExclusiveMarkers = "AUTHZ-CONFLICT-EXCLUSIVE";

    /// <summary>诊断码：标准读动作同时声明了混合资源策略。</summary>
    public const string ConflictReadActionWithMixedScope = "AUTHZ-CONFLICT-READ-MIXED";

    /// <summary>诊断码：标记只声明在接口成员上，运行期不可见。</summary>
    public const string ConflictInterfaceDeclaration = "AUTHZ-CONFLICT-INTERFACE";

    /// <summary>诊断码：同一端点键被多个实际动作占用。</summary>
    public const string ConflictDuplicateKey = "AUTHZ-CONFLICT-DUPLICATE-KEY";

    private static readonly Type AllowAnonymousType = typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute);

    private static readonly Type AuthenticatedOnlyType = typeof(AuthenticatedOnlyAttribute);

    private static readonly Type PlatformScopedType = typeof(PlatformScopedAttribute);

    private static readonly Type MixedScopedType = typeof(MixedScopedAttribute);

    private static readonly Type ReadActionType = typeof(ApplicationReadActionAttribute);

    /// <summary>
    /// 解析一个实际动作。可选的 <paramref name="methodDeclarationMask"/> 按方法屏蔽方法级声明，
    /// 只用于证明某个声明可被其余契约独立替代；生产调用不传。
    /// </summary>
    /// <param name="input">来自真实描述符的动作输入。</param>
    /// <param name="methodDeclarationMask">返回 true 表示忽略该方法上直接声明的标记。</param>
    public static EndpointAuthorizationDescription Resolve(AuthorizationActionInput input, Func<MethodInfo, bool>? methodDeclarationMask = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var concreteType = input.ConcreteType;
        var methodChain = VirtualChain(input.Action);
        var classChain = ClassChain(concreteType);
        var sources = new List<AuthorizationDeclaration>();
        var reasons = new List<string>();
        var conflicts = new List<AuthorizationConflict>();

        var methodMarkers = new Dictionary<AuthorizationMarker, List<string>>();
        foreach (var method in methodChain)
        {
            if (methodDeclarationMask != null && methodDeclarationMask(method))
            {
                continue;
            }

            foreach (var marker in DeclaredMarkers(method))
            {
                var source = Name(method);
                Add(methodMarkers, marker, source);
                sources.Add(new AuthorizationDeclaration(marker, AuthorizationDeclarationLevel.Method, source));
            }
        }

        var classMarkers = new Dictionary<AuthorizationMarker, List<string>>();
        foreach (var type in classChain)
        {
            foreach (var marker in DeclaredMarkers(type))
            {
                var source = type.FullName!;
                Add(classMarkers, marker, source);
                sources.Add(new AuthorizationDeclaration(marker, AuthorizationDeclarationLevel.Class, source));
            }
        }

        // 接口声明：同一接口成员经菱形路径出现只计一次；接口标记不进入运行期生效集合。
        var interfaceDeclarations = InterfaceDeclarations(concreteType, input.Action);
        var unseenInterfaceMarkers = new List<string>();
        foreach (var declaration in interfaceDeclarations)
        {
            sources.Add(declaration);
            unseenInterfaceMarkers.Add(declaration.Source);
        }

        if (unseenInterfaceMarkers.Count > 0)
        {
            conflicts.Add(new AuthorizationConflict(ConflictInterfaceDeclaration,
                "标记只声明在接口成员上，不会沿实现继承，运行期不可见；须改到实现方法或基类上声明。", unseenInterfaceMarkers));
        }

        CollectMethodExclusiveConflicts(methodChain, methodDeclarationMask, conflicts);
        CollectClassExclusiveConflicts(classChain, conflicts);

        var identity = ResolveIdentity(methodMarkers, classMarkers, reasons);
        var scope = ResolveScope(methodMarkers, classMarkers, reasons);
        var readAction = methodMarkers.ContainsKey(AuthorizationMarker.ApplicationReadAction);
        if (readAction)
        {
            reasons.Add("read-action=true 由方法链声明：" + string.Join("、", methodMarkers[AuthorizationMarker.ApplicationReadAction]));
        }
        else
        {
            reasons.Add("read-action=false：方法链未声明应用纯读动作");
        }

        if (readAction && scope == AuthorizationScope.Mixed)
        {
            var involved = methodMarkers[AuthorizationMarker.ApplicationReadAction]
                .Concat(methodMarkers.GetValueOrDefault(AuthorizationMarker.MixedScoped) ?? new List<string>())
                .ToList();
            conflicts.Add(new AuthorizationConflict(ConflictReadActionWithMixedScope,
                "标准读动作同时声明了混合资源策略，缺少对应的额外资源策略。", involved));
        }

        if (sources.Count == 0)
        {
            var standardSource = StandardMutationSource(input);
            if (standardSource != null)
            {
                sources.Add(standardSource);
                scope = AuthorizationScope.Application;
                reasons.Add("标准写方法按闭合实体归属复核当前应用：" + standardSource.Source);
            }
            else
            {
                reasons.Add("无声明来源，须由启动校验核对独立策略或遗留实现。");
            }
        }

        return new EndpointAuthorizationDescription
        {
            HttpMethod = ApiEndpointIdentity.NormalizeHttpMethod(input.HttpMethod),
            RoutePath = ApiEndpointIdentity.NormalizeRoutePath(input.RoutePath),
            ConcreteType = concreteType.FullName ?? concreteType.Name,
            ActionMethod = input.Action.Name,
            Identity = identity,
            Scope = scope,
            IsReadAction = readAction,
            Sources = sources.OrderBy(s => s.Source, StringComparer.Ordinal).ThenBy(s => s.Level).ThenBy(s => s.Marker).ToList(),
            Reasons = reasons,
            Conflicts = conflicts,
        };
    }

    /// <summary>
    /// 解析一批实际动作：逐键生成描述，重复键保留首次出现并产生阻断诊断。结果按键排序。
    /// </summary>
    public static AuthorizationCatalogResolution ResolveCatalog(IEnumerable<AuthorizationActionInput> actions)
    {
        var descriptions = new List<EndpointAuthorizationDescription>();
        var conflicts = new List<AuthorizationConflict>();
        var byKey = new Dictionary<string, EndpointAuthorizationDescription>(StringComparer.OrdinalIgnoreCase);
        var duplicateSources = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in actions)
        {
            var description = Resolve(input);
            conflicts.AddRange(description.Conflicts.Select(c => c with { Message = description.Key + "：" + c.Message }));
            if (byKey.TryGetValue(description.Key, out var first))
            {
                var list = duplicateSources.TryGetValue(description.Key, out var existing) ? existing : new List<string> { SourceOf(first) };
                list.Add(SourceOf(description));
                duplicateSources[description.Key] = list;
                continue;
            }

            byKey[description.Key] = description;
            descriptions.Add(description);
        }

        foreach (var pair in duplicateSources)
        {
            conflicts.Add(new AuthorizationConflict(ConflictDuplicateKey, pair.Key + "：同一端点键被多个实际动作占用。", pair.Value));
        }

        return new AuthorizationCatalogResolution
        {
            Descriptions = descriptions.OrderBy(d => d.HttpMethod, StringComparer.Ordinal).ThenBy(d => d.RoutePath, StringComparer.Ordinal).ToList(),
            Conflicts = conflicts.OrderBy(c => c.Message, StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>
    /// 枚举一个闭合具体服务上全部可作为动作的公共实例方法（含继承），规则与 MVC 的动作判定一致：公共、非静态、非泛型方法定义、未标 NonAction、非 object 成员。
    /// 开放泛型不是具体服务，返回空集合，不生成任何端点。
    /// </summary>
    public static IReadOnlyList<MethodInfo> ActionMethods(Type concreteType)
    {
        if (concreteType.ContainsGenericParameters)
        {
            return Array.Empty<MethodInfo>();
        }

        return concreteType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                           .Where(m => m.DeclaringType != typeof(object))
                           .Where(m => !m.IsDefined(typeof(Microsoft.AspNetCore.Mvc.NonActionAttribute), true))
                           .Where(m => !m.IsGenericMethodDefinition)
                           .ToList();
    }

    private static string SourceOf(EndpointAuthorizationDescription description) => description.ConcreteType + "::" + description.ActionMethod;

    private static void CollectClassExclusiveConflicts(IEnumerable<Type> types, List<AuthorizationConflict> conflicts)
    {
        foreach (var type in types)
        {
            var markers = DeclaredMarkers(type);
            if (markers.Contains(AuthorizationMarker.AllowAnonymous) && markers.Contains(AuthorizationMarker.AuthenticatedOnly))
            {
                conflicts.Add(new AuthorizationConflict(ConflictExclusiveMarkers, "同一类型同时声明匿名与仅需登录。", new[] { type.FullName! }));
            }
        }
    }

    private static void CollectMethodExclusiveConflicts(IEnumerable<MethodInfo> methods, Func<MethodInfo, bool>? mask, List<AuthorizationConflict> conflicts)
    {
        foreach (var method in methods)
        {
            if (mask != null && mask(method))
            {
                continue;
            }

            var markers = DeclaredMarkers(method);
            if (markers.Contains(AuthorizationMarker.AllowAnonymous) && markers.Contains(AuthorizationMarker.AuthenticatedOnly))
            {
                conflicts.Add(new AuthorizationConflict(ConflictExclusiveMarkers, "同一方法同时声明匿名与仅需登录。", new[] { Name(method) }));
            }

            if (markers.Contains(AuthorizationMarker.PlatformScoped) && markers.Contains(AuthorizationMarker.MixedScoped))
            {
                conflicts.Add(new AuthorizationConflict(ConflictExclusiveMarkers, "同一方法同时声明平台与混合资源。", new[] { Name(method) }));
            }
        }
    }

    private static AuthorizationIdentity ResolveIdentity(IReadOnlyDictionary<AuthorizationMarker, List<string>> methodMarkers, IReadOnlyDictionary<AuthorizationMarker, List<string>> classMarkers, List<string> reasons)
    {
        if (methodMarkers.TryGetValue(AuthorizationMarker.AllowAnonymous, out var methodAnonymous))
        {
            reasons.Add("identity=Anonymous 由方法例外决定：" + string.Join("、", methodAnonymous));
            return AuthorizationIdentity.Anonymous;
        }

        if (methodMarkers.TryGetValue(AuthorizationMarker.AuthenticatedOnly, out var methodAuthenticatedOnly))
        {
            reasons.Add("identity=AuthenticatedOnly 由方法例外决定：" + string.Join("、", methodAuthenticatedOnly));
            return AuthorizationIdentity.AuthenticatedOnly;
        }

        if (classMarkers.TryGetValue(AuthorizationMarker.AllowAnonymous, out var classAnonymous))
        {
            reasons.Add("identity=Anonymous 由类默认决定：" + string.Join("、", classAnonymous));
            return AuthorizationIdentity.Anonymous;
        }

        if (classMarkers.TryGetValue(AuthorizationMarker.AuthenticatedOnly, out var classAuthenticatedOnly))
        {
            reasons.Add("identity=AuthenticatedOnly 由类默认决定：" + string.Join("、", classAuthenticatedOnly));
            return AuthorizationIdentity.AuthenticatedOnly;
        }

        reasons.Add("identity=Authenticated：未声明匿名或仅需登录，须持有有效登录态");
        return AuthorizationIdentity.Authenticated;
    }

    private static AuthorizationScope ResolveScope(IReadOnlyDictionary<AuthorizationMarker, List<string>> methodMarkers, IReadOnlyDictionary<AuthorizationMarker, List<string>> classMarkers, List<string> reasons)
    {
        if (methodMarkers.TryGetValue(AuthorizationMarker.MixedScoped, out var methodMixed))
        {
            reasons.Add("scope=Mixed 由方法例外决定，优先于类默认：" + string.Join("、", methodMixed));
            return AuthorizationScope.Mixed;
        }

        if (methodMarkers.TryGetValue(AuthorizationMarker.PlatformScoped, out var methodPlatform))
        {
            reasons.Add("scope=Platform 由方法声明决定：" + string.Join("、", methodPlatform));
            return AuthorizationScope.Platform;
        }

        if (classMarkers.TryGetValue(AuthorizationMarker.PlatformScoped, out var classPlatform))
        {
            reasons.Add("scope=Platform 由类默认决定：" + string.Join("、", classPlatform));
            return AuthorizationScope.Platform;
        }

        if (methodMarkers.Count == 0 && classMarkers.Count == 0) return AuthorizationScope.Unclassified;
        reasons.Add("非平台或混合声明按既有应用入口判定，保留原动作及服务复核。");
        return AuthorizationScope.Application;
    }

    private static void Add(Dictionary<AuthorizationMarker, List<string>> map, AuthorizationMarker marker, string source)
    {
        if (!map.TryGetValue(marker, out var list))
        {
            list = new List<string>();
            map[marker] = list;
        }

        if (!list.Contains(source))
        {
            list.Add(source);
        }
    }

    private static string Name(MethodInfo method) => method.DeclaringType!.FullName + "::" + method.Name;

    private static readonly MethodInfo[] StandardMutationMethods =
    {
        typeof(BaseService<>).GetMethod("DeleteAsync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!,
        typeof(GenericCrudService<,,,,>).GetMethod("AddAsync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!,
        typeof(GenericCrudService<,,,,>).GetMethod("UpdateAsync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)!,
    };

    private static AuthorizationDeclaration? StandardMutationSource(AuthorizationActionInput input)
    {
        var method = input.Action;
        var declaring = method.DeclaringType;
        if (declaring?.IsConstructedGenericType != true || !declaring.IsAssignableFrom(input.ConcreteType)
            || !string.Equals(input.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase)
            || !StandardMutationMethods.Any(method.HasSameMetadataDefinitionAs)) return null;

        var entity = declaring.GenericTypeArguments[0];
        if (!ApplicationMutationOwnership.IsSupported(entity)) return null;
        return new AuthorizationDeclaration(AuthorizationMarker.StandardApplicationMutation, AuthorizationDeclarationLevel.Method,
            EndpointImplementationIdentity.Signature(method));
    }

    /// <summary>从最派生的声明逐层枚举同一虚槽，保留中间覆写。</summary>
    internal static IReadOnlyList<MethodInfo> VirtualChain(MethodInfo action)
        => EndpointImplementationIdentity.Overrides(action);

    /// <summary>类继承链，从具体服务到最基类；不含 object。</summary>
    internal static IReadOnlyList<Type> ClassChain(Type concreteType)
    {
        var chain = new List<Type>();
        for (var type = concreteType; type != null && type != typeof(object); type = type.BaseType)
        {
            chain.Add(type);
        }

        return chain;
    }

    /// <summary>方法上直接声明的标记（不含继承）。</summary>
    internal static IReadOnlyList<AuthorizationMarker> DeclaredMarkers(MethodInfo method)
    {
        var markers = new List<AuthorizationMarker>(5);
        if (method.IsDefined(AllowAnonymousType, false)) markers.Add(AuthorizationMarker.AllowAnonymous);
        if (method.IsDefined(AuthenticatedOnlyType, false)) markers.Add(AuthorizationMarker.AuthenticatedOnly);
        if (method.IsDefined(PlatformScopedType, false)) markers.Add(AuthorizationMarker.PlatformScoped);
        if (method.IsDefined(MixedScopedType, false)) markers.Add(AuthorizationMarker.MixedScoped);
        if (method.IsDefined(ReadActionType, false)) markers.Add(AuthorizationMarker.ApplicationReadAction);
        return markers;
    }

    /// <summary>类型上直接声明的标记（不含继承）。</summary>
    internal static IReadOnlyList<AuthorizationMarker> DeclaredMarkers(Type type)
    {
        var markers = new List<AuthorizationMarker>(3);
        if (type.IsDefined(AllowAnonymousType, false)) markers.Add(AuthorizationMarker.AllowAnonymous);
        if (type.IsDefined(AuthenticatedOnlyType, false)) markers.Add(AuthorizationMarker.AuthenticatedOnly);
        if (type.IsDefined(PlatformScopedType, false)) markers.Add(AuthorizationMarker.PlatformScoped);
        return markers;
    }

    /// <summary>实际接口映射中指向本动作的接口成员声明；菱形路径上的同一接口成员只计一次。</summary>
    internal static IReadOnlyList<AuthorizationDeclaration> InterfaceDeclarations(Type concreteType, MethodInfo action)
    {
        var results = new List<AuthorizationDeclaration>();
        var seen = new HashSet<string>();
        foreach (var interfaceType in concreteType.GetInterfaces())
        {
            if (interfaceType.ContainsGenericParameters)
            {
                continue;
            }

            InterfaceMapping map;
            try
            {
                map = concreteType.GetInterfaceMap(interfaceType);
            }
            catch (ArgumentException)
            {
                continue;
            }

            for (var index = 0; index < map.TargetMethods.Length; index++)
            {
                var target = map.TargetMethods[index];
                if (target == null || target.MethodHandle != action.MethodHandle)
                {
                    continue;
                }

                var interfaceMethod = map.InterfaceMethods[index];
                foreach (var marker in DeclaredMarkers(interfaceMethod))
                {
                    var source = interfaceMethod.DeclaringType!.FullName + "::" + interfaceMethod.Name;
                    if (seen.Add(marker + "|" + source))
                    {
                        results.Add(new AuthorizationDeclaration(marker, AuthorizationDeclarationLevel.Interface, source));
                    }
                }
            }
        }

        return results;
    }
}
