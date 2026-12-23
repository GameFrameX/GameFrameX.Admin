using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class NoTupleSyntaxTests
{
    [Fact]
    public void BackendSource_DoesNotIntroduceNewTupleSyntax()
    {
        var root = GetRepositoryRoot();
        var hits = new List<string>();
        foreach (var file in SourceFiles(root))
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                if (node is TupleTypeSyntax or TupleExpressionSyntax
                    || node is IdentifierNameSyntax { Identifier.ValueText: "ValueTuple" }
                    || node is GenericNameSyntax generic && generic.Identifier.ValueText is "Tuple" or "ValueTuple"
                    || node is MemberAccessExpressionSyntax member && member.Name.Identifier.ValueText == "Create"
                        && member.Expression.GetLastToken().ValueText is "Tuple" or "ValueTuple")
                {
                    var line = tree.GetLineSpan(node.Span).StartLinePosition.Line + 1;
                    hits.Add($"{Path.GetRelativePath(root, file)}:{line}");
                }
            }
        }
        Assert.True(hits.Count == 0, "Use a named type for these tuples:" + Environment.NewLine + string.Join(Environment.NewLine, hits));
    }

    private static IEnumerable<string> SourceFiles(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*.cs")) { yield return file; }
        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            var name = Path.GetFileName(child);
            if (name is "bin" or "obj") { continue; }
            if (name == "gfx-doc" && new DirectoryInfo(child).LinkTarget != null) { continue; }
            foreach (var file in SourceFiles(child)) { yield return file; }
        }
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find GameFrameX.Admin.Unified.slnx.");
    }
}
