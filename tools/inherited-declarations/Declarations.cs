using System.Reflection;
using System.Text.Json;
using GameFrameX.Core.Authorization;

namespace DeclarationInspection;

/// <summary>一处显式特性声明与当前动作之间的关系。</summary>
/// <remarks>Describes a single explicit declaration as consumed by an action.</remarks>
internal sealed record Declaration(string Level, string Owner, int Depth, string Role, string Attribute,
    string Arguments, bool Inherited, bool AllowMultiple, string State, string? Source);

/// <summary>两端均可定位的重申证据。</summary>
/// <remarks>Links the two source locations of an equivalent redeclaration.</remarks>
internal sealed record Pair(string Level, string Attribute, string Arguments, string Restated, string Upstream);

/// <summary>单个公开动作的分类与显式声明。</summary>
/// <remarks>Stores the classification and declarations for one exposed action.</remarks>
internal sealed record Finding(string Category, string[] Reasons, List<Declaration> Declarations, List<Pair> Pairs)
{
    public string Reason => string.Join("；", Reasons);
}

/// <summary>独立沿类层次和方法覆写槽比较同类型特性。</summary>
/// <remarks>Compares declarations separately along class and override chains.</remarks>
internal static class Declarations
{
    internal const string Candidate = "重复候选", Retain = "保留或无重复", Unknown = "不确定";
    internal static readonly Type[] Scope = [typeof(PlatformScopedAttribute), typeof(MixedScopedAttribute),
        typeof(AuthenticatedOnlyAttribute), typeof(ApplicationReadActionAttribute)];

    private static object Argument(CustomAttributeTypedArgument arg)
    {
        object? value = arg.Value switch
        {
            Type t => t.AssemblyQualifiedName,
            IEnumerable<CustomAttributeTypedArgument> array => array.Select(Argument).ToArray(),
            _ => arg.Value
        };
        return new { type = arg.ArgumentType.AssemblyQualifiedName, value };
    }

    private static string Arguments(CustomAttributeData attribute)
    {
        var ctor = attribute.Constructor.GetParameters().Select(p => p.ParameterType.AssemblyQualifiedName);
        var positional = attribute.ConstructorArguments.Select(Argument);
        var named = attribute.NamedArguments.OrderBy(n => n.MemberName, StringComparer.Ordinal)
            .Select(n => new { n.MemberName, n.IsField, value = Argument(n.TypedValue) });
        return JsonSerializer.Serialize(new { ctor, positional, named });
    }

    /// <summary>检查闭合服务动作消费的显式声明，并保留可证明的重申对。</summary>
    /// <remarks>Classifies declarations and records proven redeclaration pairs.</remarks>
    /// <param name="service">闭合服务类型 / Closed service type</param>
    /// <param name="method">实际执行方法 / Executing method</param>
    /// <param name="contracts">真实接口映射 / Mapped interface members</param>
    /// <param name="scope">待检查特性类型 / Inspected attribute types</param>
    /// <param name="locate">源码位置解析器 / Source location resolver</param>
    /// <returns>单个动作的证据和分类 / Evidence and classification for the action</returns>
    internal static Finding Inspect(Type service, MethodInfo method, MethodInfo[] contracts,
        Type[] scope, Func<MemberInfo, Type?, string?> locate)
    {
        var rows = new List<Declaration>();
        var pairs = new List<Pair>();
        var gaps = new SortedSet<string>(StringComparer.Ordinal);
        var differences = new SortedSet<string>(StringComparer.Ordinal);
        if (contracts.Length > 1) gaps.Add("同一目标对应多个接口契约，需复核契约语义");
        foreach (var contract in contracts)
            if (contract.CustomAttributes.Any(a => scope.Contains(a.AttributeType)))
                gaps.Add("接口有显式声明；CLR 不沿接口映射继承方法特性");
        Collect("class", Members.Hierarchy(service));
        Collect("method", Members.Chain(method));
        foreach (var contract in contracts)
            Collect("interface", new[] { contract });
        // 不推导四种标记的业务优先级。多个不同范围标记同时有效时，交由维护者判断。
        var effective = rows.Where(r => r.State == "effective").Select(r => r.Attribute).ToHashSet();
        string[] scopes = [typeof(PlatformScopedAttribute).FullName!, typeof(MixedScopedAttribute).FullName!, typeof(AuthenticatedOnlyAttribute).FullName!];
        if (scopes.Count(effective.Contains) > 1) gaps.Add("多个作用域标记同时有效，无法从声明确定优先级");
        if (effective.Contains(typeof(MixedScopedAttribute).FullName!) && effective.Contains(typeof(ApplicationReadActionAttribute).FullName!))
            gaps.Add("混合资源写入口与应用纯读声明同时有效");
        if (gaps.Count > 0) return new(Unknown, gaps.ToArray(), rows, []);
        if (pairs.Count > 0) return new(Candidate, ["同层级同一继承链的独立重申，与可继承的最近上游声明类型及参数一致"], rows, pairs);
        if (differences.Count > 0) return new(Retain, differences.ToArray(), rows, []);
        if (rows.Count == 0) return new(Retain, ["类层次及实际方法覆写链均无四类显式声明"], rows, []);
        var reasons = rows.Select(r => r.Level == "class" ?
            (r.Depth == 0 ? "具体服务类唯一声明" : "从基类取得类级声明") :
            (r.Depth > 0 ? "从上游覆写链继承，执行成员未重申" :
             method.DeclaringType != service ? "直接执行基类方法，服务未重申" : "执行方法唯一显式声明"))
            .Distinct().ToArray();
        return new(Retain, reasons, rows, []);

        void Collect(string level, IEnumerable<MemberInfo> chain)
        {
            var active = new Dictionary<Type, Declaration>();
            var adjacent = new Dictionary<Type, Declaration>();
            var depth = -1;
            foreach (var owner in chain)
            {
                depth++;
                foreach (var attribute in owner.CustomAttributes.Where(a => scope.Contains(a.AttributeType)))
                {
                    var type = attribute.AttributeType;
                    var usage = type.GetCustomAttribute<AttributeUsageAttribute>(true) ?? new AttributeUsageAttribute(AttributeTargets.All);
                    var source = locate(owner, type);
                    if (source == null) gaps.Add("无法唯一定位特性源码：" + type.FullName);
                    var inherited = depth == 0 || usage.Inherited;
                    var state = level == "interface" ? "contract-only" : !inherited ? "not-inherited" :
                        active.ContainsKey(type) && !usage.AllowMultiple ? "shadowed" : "effective";
                    var role = owner is Type ? (depth == 0 ? "service-class" : "base-class") :
                        level == "interface" ? "interface-contract" : depth == 0 ? "executing-method" : "override-ancestor";
                    var row = new Declaration(level, owner is Type t ? Members.Name(t) : Members.Signature((MethodInfo)owner),
                        depth, role, type.FullName!, Arguments(attribute), usage.Inherited, usage.AllowMultiple, state, source);
                    rows.Add(row);
                    if (level == "interface") continue;
                    if (usage.AllowMultiple) gaps.Add("允许叠加的特性需要逐项判断重复应用的语义");
                    if (!inherited) { differences.Add("上游特性禁止继承"); continue; }
                    if (active.TryAdd(type, row)) { adjacent[type] = row; continue; }

                    // 只连接从有效声明向上连续等价的相邻来源；中间参数变化会截断等价链。
                    if (adjacent.TryGetValue(type, out var nearer))
                    {
                        if (row.Depth == nearer.Depth) gaps.Add("同一成员有多处同类型声明");
                        else if (row.Arguments != nearer.Arguments)
                        {
                            differences.Add("同一链最近声明的参数不同");
                            adjacent.Remove(type);
                        }
                        else if (source != null && nearer.Source != null)
                        {
                            pairs.Add(new(level, type.FullName!, row.Arguments, nearer.Source, source));
                            adjacent[type] = row;
                        }
                    }
                }
            }
        }
    }
}
