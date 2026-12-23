using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace GameFrameX.MutationGenerator;

/// <summary>只为直接返回共享写前策略的实现补全分部方法声明。授权标志由实际调用生成。</summary>
[Generator]
public sealed class StandardMutationGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor ExplicitMarker = new(
        "GFXAUTH001", "授权来源由实际调用生成", "请直接调用共享写前策略，不能手工声明执行证明",
        "Authorization", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var authoredMarkers = context.SyntaxProvider.ForAttributeWithMetadataName(
            "GameFrameX.Core.Authorization.Contracts.ExecutedMutationPolicyAttribute",
            static (_, _) => true,
            static (syntax, _) => syntax.TargetNode.GetLocation());
        context.RegisterSourceOutput(authoredMarkers, static (output, location) =>
            output.ReportDiagnostic(Diagnostic.Create(ExplicitMarker, location)));

        var proofs = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is MethodDeclarationSyntax { ExpressionBody: not null } method
                                && method.Modifiers.Any(SyntaxKind.VirtualKeyword),
            static (syntax, ct) => ProveForwarder(syntax, ct));
        context.RegisterSourceOutput(proofs.Where(static entry => entry != null).Collect(), static (output, entries) =>
        {
            if (entries.IsEmpty) { return; }
            const string proof = @"namespace GameFrameX.Core.Authorization.Contracts
{
    internal static class ExecutedMutationProof
    {
        internal static bool Exists(global::System.Reflection.MethodInfo action)
            => action.IsDefined(typeof(ExecutedMutationPolicyAttribute), inherit: false);
    }
}";
            output.AddSource("ExecutedMutationProof.g.cs", proof + "\n" + string.Join("\n", entries.OrderBy(entry => entry, StringComparer.Ordinal)));
        });
    }

    private static string? ProveForwarder(GeneratorSyntaxContext syntax, CancellationToken ct)
    {
        var method = (MethodDeclarationSyntax)syntax.Node;
        var model = syntax.SemanticModel;
        var policyOwner = model.Compilation.GetTypeByMetadataName("GameFrameX.Core.Service.Base.BaseService`1");
        if (model.GetDeclaredSymbol(method, ct) is not IMethodSymbol action || action.Parameters.Length != 1
            || method.Parent is not ClassDeclarationSyntax owner || !action.IsVirtual
            || model.GetOperation(method.ExpressionBody!.Expression, ct) is not IInvocationOperation call
            || call.TargetMethod.Name != "ExecuteMutationAsync" || call.TargetMethod.IsVirtual
            || !SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType.OriginalDefinition, policyOwner)
            || call.Instance is not IInstanceReferenceOperation || call.Arguments.Length != 3)
            { return null; }

        // 参数求值也不能执行用户代码。只允许原始入参、与路由相同的常量、以及绑定到当前实例的私有方法组。
        if (call.Arguments[0].Value is not IParameterReferenceOperation input
            || !SymbolEqualityComparer.Default.Equals(input.Parameter, action.Parameters[0])
            || call.Arguments[1].Value.ConstantValue is not { HasValue: true, Value: string route }
            || call.Arguments[2].Value is not IDelegateCreationOperation
               { Target: IMethodReferenceOperation { Instance: IInstanceReferenceOperation, Method.DeclaredAccessibility: Accessibility.Private } })
            { return null; }

        var post = model.Compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.HttpPostAttribute");
        if (!action.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, post)
            && a.ConstructorArguments.Length == 1 && Equals(a.ConstructorArguments[0].Value, route)))
            { return null; }

        var type = action.ContainingType;
        var parameter = action.Parameters[0];
        var format = SymbolDisplayFormat.FullyQualifiedFormat;
        var ns = type.ContainingNamespace.ToDisplayString();
        return $"namespace {ns}\n{{\npublic partial class {owner.Identifier.Text}{owner.TypeParameterList}\n{{\n"
            + "    [global::GameFrameX.Core.Authorization.Contracts.ExecutedMutationPolicy]\n"
            + $"    public virtual partial {action.ReturnType.ToDisplayString(format)} {method.Identifier.Text}"
            + $"({parameter.Type.ToDisplayString(format)} {method.ParameterList.Parameters[0].Identifier.Text});\n}}\n}}\n";
    }
}
