using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace GameFrameX.MutationGenerator;

/// <summary>只记录实际方法无条件等待原动作写复核的调用。记录不参与执行或授予。</summary>
[Generator]
public sealed class AwaitedWriteGuardGenerator : IIncrementalGenerator
{
    private const string ProofAttribute = "GameFrameX.Core.Authorization.Contracts.ExecutedWriteGuardAttribute";

    private static readonly DiagnosticDescriptor ManualProof = new("GFXAUTH002", "写复核证明由编译器生成",
        "不能手工指定写复核证明", "Authorization", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var manual = context.SyntaxProvider.ForAttributeWithMetadataName(ProofAttribute, static (_, _) => true,
            static (syntax, _) => syntax.Attributes.First().ApplicationSyntaxReference!.GetSyntax().GetLocation());
        context.RegisterSourceOutput(manual, static (output, location) =>
            output.ReportDiagnostic(Diagnostic.Create(ManualProof, location)));

        var records = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is MethodDeclarationSyntax { Body.Statements.Count: > 0 } m
                                && m.Modifiers.Any(SyntaxKind.PublicKeyword) && m.Modifiers.Any(SyntaxKind.AsyncKeyword),
            static (syntax, ct) => Describe(syntax, ct)).Where(static record => record != null);
        context.RegisterSourceOutput(records.Collect(), static (output, rows) =>
        {
            if (rows.Length > 0)
                { output.AddSource("ExecutedWriteGuards.g.cs", string.Join("\n", rows.OrderBy(row => row, StringComparer.Ordinal))); }
        });
    }

    private static string? Describe(GeneratorSyntaxContext syntax, CancellationToken ct)
    {
        var method = (MethodDeclarationSyntax)syntax.Node;
        var model = syntax.SemanticModel;
        if (model.GetDeclaredSymbol(method, ct) is not { IsGenericMethod: false, IsStatic: false } action
            || action.ContainingType.IsGenericType || action.Parameters.Any(parameter => parameter.RefKind != RefKind.None)
            || !IsPostAction(action, model.Compilation))
            { return null; }

        var body = method.Body!;
        var expression = body.Statements[0] switch
        {
            LocalDeclarationStatementSyntax { Declaration.Variables.Count: 1 } local => local.Declaration.Variables[0].Initializer?.Value,
            ExpressionStatementSyntax statement => statement.Expression,
            _ => null
        };
        if (expression is not AwaitExpressionSyntax awaited || model.GetOperation(awaited.Expression, ct) is not IInvocationOperation call)
            { return null; }

        var guard = model.Compilation.GetTypeByMetadataName("GameFrameX.Core.Service.Application.ApplicationMutationGuard");
        if (guard?.ContainingAssembly.Name != "GameFrameX.Core"
            || !SymbolEqualityComparer.Default.Equals(guard, call.TargetMethod.ContainingType)
            || call.TargetMethod.GetDocumentationCommentId() !=
               "M:GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(SqlSugar.ISqlSugarClient,System.String,System.Nullable{System.Int64},System.Nullable{System.Int64})"
            || call.Arguments.Length != 4 || call.Arguments[0].Parameter?.Ordinal != 0
            || call.Arguments[1].Parameter?.Ordinal != 1 || !call.Arguments[2].IsImplicit || !call.Arguments[3].IsImplicit
            || call.Arguments[1].Value.ConstantValue is not { HasValue: true, Value: string route }
            || !UsesInstanceDatabase(call.Arguments[0].Value, model.Compilation))
            { return null; }

        var format = SymbolDisplayFormat.FullyQualifiedFormat;
        var types = action.Parameters.Select(p => "typeof(" + p.Type.ToDisplayString(format) + ")");
        var parameters = string.Concat(types.Select(t => ", " + t));
        return $"[assembly: global::{ProofAttribute}(typeof({action.ContainingType.ToDisplayString(format)}), "
               + $"{SymbolDisplay.FormatLiteral(action.MetadataName, true)}, {SymbolDisplay.FormatLiteral(route, true)}{parameters})]";
    }

    private static bool IsPostAction(IMethodSymbol method, Compilation compilation)
    {
        var post = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.HttpPostAttribute");
        var nonAction = compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.NonActionAttribute");
        bool hasPost = false;
        for (IMethodSymbol? slot = method; slot != null; slot = slot.OverriddenMethod)
        {
            foreach (var attribute in slot.GetAttributes())
            {
                if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, nonAction)) { return false; }
                hasPost |= SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, post);
            }
        }
        return hasPost;
    }

    private static bool UsesInstanceDatabase(IOperation value, Compilation compilation)
    {
        // 两种表示都须以当前实例的只读字段为根。拒绝任意 getter、工厂调用或调用方数据库参数。
        if (value is IFieldReferenceOperation { Field.IsReadOnly: true, Instance: IInstanceReferenceOperation } direct)
            { return SymbolEqualityComparer.Default.Equals(direct.Field.Type, compilation.GetTypeByMetadataName("SqlSugar.ISqlSugarClient")); }

        return value is IPropertyReferenceOperation
               {
                   Property.Name: "Context",
                   Instance: IFieldReferenceOperation { Field.IsReadOnly: true, Instance: IInstanceReferenceOperation } field
               } property
               && SymbolEqualityComparer.Default.Equals(property.Property.ContainingType.OriginalDefinition, compilation.GetTypeByMetadataName("SqlSugar.SimpleClient`1"))
               && SymbolEqualityComparer.Default.Equals(field.Field.Type.OriginalDefinition, compilation.GetTypeByMetadataName("GameFrameX.Core.SqlSugar.SqlSugarRepository`1"));
    }
}
