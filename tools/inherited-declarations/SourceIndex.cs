using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DeclarationInspection;

/// <summary>用同次构建的编译输入还原声明符号和特性源码位置。</summary>
/// <remarks>Resolves declaration locations against the compiler inputs from the inspected build.</remarks>
internal sealed class SourceIndex(string input, string capture)
{
    private readonly Dictionary<string, CSharpCompilation> compilations = new();

    internal CSharpCompilation Compilation(string assembly)
    {
        if (compilations.TryGetValue(assembly, out var existing)) return existing;
        var cwd = File.ReadAllText(Path.Combine(capture, assembly + ".cwd")).Trim();
        var args = CSharpCommandLineParser.Default.Parse(File.ReadLines(Path.Combine(capture, assembly + ".args")), cwd, null);
        if (args.SourceFiles.IsEmpty) throw new InvalidDataException("缺少编译器源文件清单：" + assembly);
        var trees = args.SourceFiles.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file.Path), args.ParseOptions, file.Path));
        var refs = args.MetadataReferences.Select(reference => MetadataReference.CreateFromFile(
            Path.GetFullPath(reference.Reference, cwd), reference.Properties));
        var compilation = CSharpCompilation.Create(assembly, trees, refs, args.CompilationOptions);
        compilations.Add(assembly, compilation);
        return compilation;
    }

    // CLR token 先还原开放声明，再用编译器文档标识匹配参数类型，防止把重载或不同闭合实例串错。
    private static string DocType(Type type)
    {
        if (type.IsGenericParameter)
            return (type.DeclaringMethod == null ? "`" : "``") + type.GenericParameterPosition;
        if (type.IsByRef) return DocType(type.GetElementType()!) + "@";
        if (type.IsArray) return DocType(type.GetElementType()!) +
            (type.IsSZArray ? "[]" : "[" + string.Join(",", Enumerable.Repeat("0:", type.GetArrayRank())) + "]");
        if (!type.IsGenericType) return type.FullName!.Replace('+', '.');
        return Members.GenericName(type, DocType, "{", ",", "}", ".");
    }

    private ISymbol? Symbol(MemberInfo owner)
    {
        var type = owner as Type ?? owner.DeclaringType!;
        if (type.IsGenericType) type = type.GetGenericTypeDefinition();
        var symbol = Compilation(type.Assembly.GetName().Name!).Assembly.GetTypeByMetadataName(type.FullName!);
        if (owner is Type || symbol == null) return symbol;
        var method = (MethodInfo)owner.Module.ResolveMethod(owner.MetadataToken)!;
        var parameters = method.GetParameters();
        var id = symbol.GetDocumentationCommentId()!.Replace("T:", "M:") + "." + method.Name +
            (method.IsGenericMethod ? "``" + method.GetGenericArguments().Length : "") +
            (parameters.Length == 0 ? "" : "(" + string.Join(",", parameters.Select(p => DocType(p.ParameterType))) + ")");
        var matches = symbol.GetMembers(method.Name).Where(member => member.GetDocumentationCommentId() == id).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>定位同次编译中成员或特性的唯一源码行。</summary>
    /// <remarks>Finds the unique source line for a member or attribute in this compilation.</remarks>
    /// <param name="owner">类型或方法 / Declaring type or method</param>
    /// <param name="attribute">待定位的特性，空值表示成员本身 / Attribute type, or null for the member</param>
    /// <returns>相对路径、行、列，无法唯一定位时为空 / Relative path, line and column, or null if ambiguous</returns>
    internal string? Locate(MemberInfo owner, Type? attribute)
    {
        var symbol = Symbol(owner);
        if (symbol == null) return null;
        var locations = attribute == null ? symbol.Locations.Where(l => l.IsInSource).ToArray() :
            symbol.GetAttributes().Where(a => a.AttributeClass is { } type && type.GetDocumentationCommentId() == "T:" + attribute.FullName!.Replace('+', '.') &&
                type.ContainingAssembly.Identity.Name == attribute.Assembly.GetName().Name)
            .Select(a => a.ApplicationSyntaxReference?.GetSyntax().GetLocation()).OfType<Location>().ToArray();
        if (locations.Length != 1) return null;
        var span = locations[0].GetLineSpan();
        var relative = Path.GetRelativePath(input, span.Path);
        if (relative.StartsWith(".." + Path.DirectorySeparatorChar) || Path.IsPathRooted(relative)) return null;
        return $"{relative}:{span.StartLinePosition.Line + 1}:{span.StartLinePosition.Character + 1}";
    }
}
