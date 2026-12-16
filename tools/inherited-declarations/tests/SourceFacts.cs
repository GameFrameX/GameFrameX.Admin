using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DeclarationInspection;

/// <summary>从独立编译的 PE 成员标识和源码符号重建验收事实。</summary>
/// <remarks>Reconstructs source evidence from emitted metadata and Roslyn symbols for acceptance.</remarks>
internal sealed class SourceFacts(string input, string capture, Type[]? scope = null)
{
    private readonly SourceIndex inputs = new(input, capture);
    private readonly Dictionary<Assembly, IAssemblySymbol> binaries = new();

    private ISymbol Binary(MemberInfo member)
    {
        var type = member as Type ?? member.DeclaringType!;
        var assembly = type.Assembly;
        if (!binaries.TryGetValue(assembly, out var binary))
        {
            var reference = MetadataReference.CreateFromFile(assembly.Location);
            var view = CSharpCompilation.Create("ReviewMetadata",
                references: inputs.Compilation(assembly.GetName().Name!).References.Append(reference),
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
            binaries[assembly] = binary = (IAssemblySymbol)view.GetAssemblyOrModuleSymbol(reference)!;
        }
        var open = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        var owner = binary.GetTypeByMetadataName(open.FullName!)!;
        return member is Type ? owner : owner.GetMembers().Single(m => m.MetadataToken == member.MetadataToken);
    }

    private ISymbol Source(ISymbol symbol)
    {
        var assembly = symbol.ContainingAssembly.Identity.Name;
        var id = symbol.OriginalDefinition.GetDocumentationCommentId()!;
        return DocumentationCommentId.GetSymbolsForDeclarationId(id, inputs.Compilation(assembly))
            .Single(s => s.ContainingAssembly.Identity.Name == assembly && s.Locations.Any(l => l.IsInSource));
    }

    private string? Position(Location[] locations)
    {
        if (locations.Length != 1) return null;
        var span = locations[0].GetLineSpan();
        return $"{Path.GetRelativePath(input, span.Path)}:{span.StartLinePosition.Line + 1}:{span.StartLinePosition.Character + 1}";
    }

    private static Type RuntimeType(ITypeSymbol symbol)
    {
        if (symbol is IArrayTypeSymbol array)
            return array.Rank == 1 ? RuntimeType(array.ElementType).MakeArrayType() : RuntimeType(array.ElementType).MakeArrayType(array.Rank);
        if (symbol is not INamedTypeSymbol named)
            throw new InvalidDataException("不支持的特性类型参数：" + symbol);
        var levels = new Stack<INamedTypeSymbol>();
        for (var t = named; t != null; t = t.ContainingType) levels.Push(t);
        var prefix = named.ContainingNamespace.IsGlobalNamespace ? "" : named.ContainingNamespace.ToDisplayString() + ".";
        var metadataName = prefix + string.Join("+", levels.Select(t => t.MetadataName));
        var definition = Assembly.Load(named.ContainingAssembly.Identity.Name).GetType(metadataName, true)!;
        if (!definition.IsGenericTypeDefinition || named.IsUnboundGenericType) return definition;
        return definition.MakeGenericType(levels.SelectMany(t => t.TypeArguments).Select(RuntimeType).ToArray());
    }

    private static object Argument(TypedConstant value) => new
    {
        type = RuntimeType(value.Type!).AssemblyQualifiedName,
        value = value.IsNull ? null : value.Kind == TypedConstantKind.Array ? (object)value.Values.Select(Argument).ToArray() :
            value.Value is ITypeSymbol type ? RuntimeType(type).AssemblyQualifiedName : value.Value
    };

    /// <summary>以派发目标和源码语义模型重建单动作的声明事实。</summary>
    /// <remarks>Collects source-bound facts without consulting a generated report.</remarks>
    /// <param name="endpoint">独立枚举的动作 / Independently enumerated endpoint</param>
    /// <returns>包含所属成员、覆盖关系与源码坐标的事实 / Member, override and source evidence</returns>
    internal object For(Endpoint endpoint)
    {
        var (_, service, method) = endpoint;
        var declarations = new List<object>();
        var links = new List<object>();
        var hierarchy = Members.Hierarchy(service).ToArray();
        var classDepth = 0;
        foreach (var owner in hierarchy)
            Read(Source(Binary(owner)), "class", classDepth++, Members.Name(owner));

        // 槽关系由编译器的 OverriddenMethod 提供。仅在该槽已确定后将开放符号映回具体执行签名。
        var implementations = hierarchy.SelectMany(t => t.GetMethods(Members.Declared)).Where(m => m.Name == method.Name)
            .ToDictionary(m => (m.Module.Assembly.GetName().Name!, Binary(m).GetDocumentationCommentId()!));
        var depth = 0;
        for (var slot = (IMethodSymbol)Source(Binary(method)); slot != null; slot = slot.OverriddenMethod)
        {
            var declaration = Source(slot);
            var member = implementations[(declaration.ContainingAssembly.Identity.Name, declaration.GetDocumentationCommentId()!)];
            string signature = Members.Signature(member);
            links.Add(new { Member = signature, Source = Position(declaration.Locations.Where(l => l.IsInSource).ToArray()) });
            Read(declaration, "method", depth++, signature);
        }
        var contracts = Members.Contracts(service, method);
        foreach (var contract in contracts) Read(Source(Binary(contract)), "interface", 0, Members.Signature(contract));
        return new { endpoint.Key, Service = Members.Name(service), Method = Members.Signature(method),
            endpoint.Family, RouteDeclaration = endpoint.RouteSource is {} origin ? new { Member = Members.Signature(origin),
                Source = Position(Source(Binary(origin)).Locations.Where(l => l.IsInSource).ToArray()) } : null,
            ClassChain = hierarchy.Select(Members.Name), Chain = links, Contracts = contracts.Select(Members.Signature),
            Direct = service == method.DeclaringType, Declarations = declarations };

        void Read(ISymbol owner, string level, int depth, string signature)
        {
            foreach (var a in owner.GetAttributes())
            {
                var type = a.AttributeClass!;
                var inspected = (scope ?? Declarations.Scope).SingleOrDefault(t => "T:" + t.FullName!.Replace('+', '.') == type.GetDocumentationCommentId() &&
                    t.Assembly.GetName().Name == type.ContainingAssembly.Identity.Name);
                if (inspected == null) continue;
                var usage = type.GetAttributes().SingleOrDefault(u => u.AttributeClass?.ToDisplayString() == typeof(AttributeUsageAttribute).FullName);
                var flags = usage?.NamedArguments.ToDictionary(p => p.Key, p => (bool)p.Value.Value!) ?? [];
                var arguments = new { ctor = a.AttributeConstructor!.Parameters.Select(p => RuntimeType(p.Type).AssemblyQualifiedName),
                    positional = a.ConstructorArguments.Select(Argument),
                    named = a.NamedArguments.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new { MemberName = p.Key,
                        IsField = type.GetMembers(p.Key).Single() is IFieldSymbol, value = Argument(p.Value) }) };
                var syntax = a.ApplicationSyntaxReference?.GetSyntax();
                declarations.Add(new { Level = level, Owner = signature, Depth = depth, Attribute = inspected.FullName,
                    Arguments = JsonSerializer.Serialize(arguments), Inherited = flags.GetValueOrDefault("Inherited", true),
                    AllowMultiple = flags.GetValueOrDefault("AllowMultiple"), Source = syntax == null ? null : Position([syntax.GetLocation()]) });
            }
        }
    }

    internal static void Export(string input, string output, string capture)
    {
        var oracle = new SourceFacts(input, capture);
        var (_, services) = Inventory.Discover();
        var facts = services.SelectMany(Inventory.Independent).OrderBy(e => e.Key, StringComparer.Ordinal).Select(oracle.For);
        File.WriteAllText(Path.Combine(output, "facts.json"), JsonSerializer.Serialize(facts, Report.Json));
        var samples = new SourceFacts(File.ReadAllText(Path.Combine(capture, "Inspect.cwd")).Trim(), capture, Samples.SampleScope);
        File.WriteAllText(Path.Combine(output, "fixture-facts.json"), JsonSerializer.Serialize(Samples.ReviewCases().Select(samples.For), Report.Json));
    }
}
