using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GameFrameX.Core.Tests.Architecture;

/// <summary>
/// C406 D13 残留守护的判定规则（任务 345 起取代原白名单与位置钉两份 TSV 手工清单，文件已删除、不恢复、不转存）。
/// <para>R1 租户族：扫描范围内任何文件，命中行必须在注释位置带 <c>c406-keep</c>；字符串里的标记不算，标记只在同一行生效。</para>
/// <para>R2 AppId 族：只扫生产 C# 的声明与整体标识符字面量（Roslyn 语法树，只解析、不编译、不用语义模型），命中行必须带 <c>c406-keep</c>；成员使用不扫。</para>
/// <para>R3 守护自身源文件不参与扫描；R4 生成镜像不能携带注释，其租户族 token 必须在来源文件的已放行 token 集合里；R5 悬空标记判失败。</para>
/// </summary>
internal static class LegacyScopeResidualRules
{
    /// <summary>行内放行标记：必须出现在注释位置，且与扫描对象同一行。</summary>
    public const string KeepMarker = "c406-keep";

    /// <summary>诊断信息最多列出的条数（R9），防止超长压缩文件撑爆断言消息。</summary>
    public const int DiagnosticLimit = 200;

    private const string TestProjectPrefix = "GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/";
    private const string ErrorCodeSource = "GameFrameX.Admin.Unified.Api/GameFrameX.Core/Enum/Errors/OnlineErrorCode.cs";
    private const string ErrorCodesJson = "GameFrameX.Admin.Unified.Api/error-codes.json";
    private const string ErrorCodePagePrefix = "GameFrameX.Admin.Unified.Vue/src/i18n/pages/errors/";

    /// <summary>全部残留 token，先匹配最长 token（GameAppId 先于 AppId），GameApp* 其它产品名不命中。</summary>
    public static readonly Regex ResidualTokenRegex = new("AsTenant|ITenant|TenantTable|GameAppId|gameAppId|AppId|appId|app_id|tenant_|Tenant|tenant", RegexOptions.Compiled);

    /// <summary>C424 D7 固定回调路由形状：应用段 + 分包段 + Notify 接口名。</summary>
    public static readonly Regex FixedCallbackRouteRegex = new(@"^\{appId:long:min\(1\)\}/\{packageId:long:min\(1\)\}/Notify[A-Za-z]+$", RegexOptions.Compiled);

    private static readonly Regex TenantFamilyTokenRegex = new("^(?:AsTenant|ITenant|TenantTable|GameAppId|gameAppId|tenant_|Tenant|tenant)$", RegexOptions.Compiled);
    private static readonly Regex WholeIdentifierRegex = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
    private static readonly Regex HistoricalKeyNameRegex = new("^(?:AppId|appId)$", RegexOptions.Compiled);
    private static readonly Regex LineBreakRegex = new(@"\r\n|\n|\r", RegexOptions.Compiled);
    private static readonly string[] AppIdFragments = { "AppId", "appId", "app_id" };

    private static readonly string[] GuardSourceFileNames =
    {
        nameof(LegacyScopeResidualGuardTests) + ".cs",
        nameof(LegacyScopeResidualRules) + ".cs",
        nameof(LegacyScopeResidualRuleSelfTests) + ".cs",
        nameof(LegacyScopeFixedCallbackRouteClosureTests) + ".cs"
    };

    /// <summary>
    /// 生成镜像 → 来源（R4）。error-codes.json 由 ErrorCodeContractTests E1 从 OnlineErrorCode.cs 导出；
    /// Vue/src/i18n/pages/errors/*.ts 的 codes 段由 Vue/scripts/sync-error-codes.mjs 从 error-codes.json 同步。
    /// 顺序即校验顺序：先判 json，再判五个语言页（只接受已通过校验的 json token）。
    /// </summary>
    private static readonly KeyValuePair<string, string>[] MirrorChain =
    {
        KeyValuePair.Create(ErrorCodesJson, ErrorCodeSource),
        KeyValuePair.Create(ErrorCodePagePrefix + "zh-cn.ts", ErrorCodesJson),
        KeyValuePair.Create(ErrorCodePagePrefix + "zh-tw.ts", ErrorCodesJson),
        KeyValuePair.Create(ErrorCodePagePrefix + "en.ts", ErrorCodesJson),
        KeyValuePair.Create(ErrorCodePagePrefix + "ja.ts", ErrorCodesJson),
        KeyValuePair.Create(ErrorCodePagePrefix + "ko.ts", ErrorCodesJson)
    };

    /// <summary>一次扫描的命中：1 基行号与列号、token 文本、对象种类（租户族 / 声明种类 / 字面量）。</summary>
    internal readonly record struct ResidualSite(int Line, int Column, string Token, string Kind);

    /// <summary>单个文件的扫描结果；AnchorLines 是允许携带标记的行（R1 / R2 对象，或非生产 C# 文件里的 AppId 族 token 行），MarkerLines 是真实注释位置带标记的行。</summary>
    internal sealed record FileScan(
        string RelativePath,
        IReadOnlyList<ResidualSite> TenantSites,
        IReadOnlyList<ResidualSite> AppIdSites,
        IReadOnlySet<int> AnchorLines,
        IReadOnlySet<int> MarkerLines);

    internal sealed record GuardReport(IReadOnlyList<string> Violations, IReadOnlyList<string> Dangling, IReadOnlyList<string> MirrorOverflow)
    {
        public int Total => Violations.Count + Dangling.Count + MirrorOverflow.Count;

        public string Describe()
        {
            var lines = Violations.Concat(Dangling).Concat(MirrorOverflow).Order(StringComparer.Ordinal).ToList();
            return $"未标记残留 {Violations.Count} 处、悬空标记 {Dangling.Count} 处、镜像越界 {MirrorOverflow.Count} 处；最多显示 {DiagnosticLimit} 条：\n"
                   + string.Join("\n", lines.Take(DiagnosticLimit));
        }
    }

    public static bool IsGuardSource(string relativePath)
    {
        return GuardSourceFileNames.Any(name => relativePath.EndsWith("/" + name, StringComparison.Ordinal));
    }

    public static bool IsProductionCSharp(string relativePath)
    {
        return relativePath.EndsWith(".cs", StringComparison.Ordinal) && !relativePath.StartsWith(TestProjectPrefix, StringComparison.Ordinal);
    }

    public static bool ContainsAppIdRouteSegment(string route)
    {
        return route.Contains("{appId", StringComparison.Ordinal);
    }

    public static bool IsTenantFamilyToken(string token)
    {
        return TenantFamilyTokenRegex.IsMatch(token);
    }

    /// <summary>R1 / R2 / R3 / R4 / R5 的整体判定。输入为扫描范围内全部文件（仓内相对路径用 / 分隔）。</summary>
    public static GuardReport Evaluate(IEnumerable<(string RelativePath, string Text)> files)
    {
        var scans = new List<FileScan>();
        foreach (var (relativePath, text) in files)
        {
            if (!IsGuardSource(relativePath))
            {
                scans.Add(ScanFile(relativePath, text));
            }
        }

        var violations = new List<string>();
        var dangling = new List<string>();
        var mirrorOverflow = new List<string>();
        var allowedTenantTokens = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var scan in scans)
        {
            var allowed = new HashSet<string>(StringComparer.Ordinal);
            allowedTenantTokens[scan.RelativePath] = allowed;
            var isMirror = MirrorChain.Any(mirror => mirror.Key == scan.RelativePath);
            foreach (var site in scan.TenantSites)
            {
                if (scan.MarkerLines.Contains(site.Line))
                {
                    allowed.Add(site.Token);
                }
                else if (!isMirror)
                {
                    violations.Add(Format(scan.RelativePath, site));
                }
            }

            foreach (var site in scan.AppIdSites)
            {
                if (!scan.MarkerLines.Contains(site.Line))
                {
                    violations.Add(Format(scan.RelativePath, site) + " [" + site.Kind + "]");
                }
            }

            foreach (var line in scan.MarkerLines)
            {
                if (!scan.AnchorLines.Contains(line))
                {
                    dangling.Add($"{scan.RelativePath}:{line}: 悬空 {KeepMarker}");
                }
            }
        }

        foreach (var mirror in MirrorChain)
        {
            var scan = scans.FirstOrDefault(item => item.RelativePath == mirror.Key);
            if (scan == null)
            {
                continue;
            }

            var sourceAllowed = allowedTenantTokens.GetValueOrDefault(mirror.Value) ?? new HashSet<string>(StringComparer.Ordinal);
            var accepted = new HashSet<string>(StringComparer.Ordinal);
            foreach (var site in scan.TenantSites)
            {
                if (sourceAllowed.Contains(site.Token))
                {
                    accepted.Add(site.Token);
                }
                else
                {
                    mirrorOverflow.Add($"{Format(mirror.Key, site)}（镜像越界：来源 {mirror.Value} 未放行该 token）");
                }
            }

            allowedTenantTokens[mirror.Key] = accepted;
        }

        return new GuardReport(violations.Order(StringComparer.Ordinal).ToList(), dangling.Order(StringComparer.Ordinal).ToList(), mirrorOverflow.Order(StringComparer.Ordinal).ToList());
    }

    public static FileScan ScanFile(string relativePath, string text)
    {
        var lines = LineBreakRegex.Split(text);
        var isCSharp = relativePath.EndsWith(".cs", StringComparison.Ordinal);
        var isProductionCSharp = IsProductionCSharp(relativePath);
        var tenantSites = new List<ResidualSite>();
        var anchors = new HashSet<int>();
        var appIdAnchorLines = new HashSet<int>();
        for (var index = 0; index < lines.Length; index++)
        {
            foreach (Match match in ResidualTokenRegex.Matches(lines[index]))
            {
                if (TenantFamilyTokenRegex.IsMatch(match.Value))
                {
                    tenantSites.Add(new ResidualSite(index + 1, match.Index + 1, match.Value, "租户族"));
                    anchors.Add(index + 1);
                }
                else if (!isProductionCSharp)
                {
                    appIdAnchorLines.Add(index + 1);
                }
            }
        }

        var appIdSites = isProductionCSharp ? FindAppIdDeclarations(relativePath, text) : Array.Empty<ResidualSite>();
        anchors.UnionWith(appIdAnchorLines);
        anchors.UnionWith(appIdSites.Select(site => site.Line));
        IReadOnlySet<int> markerLines = new HashSet<int>();
        if (text.Contains(KeepMarker, StringComparison.Ordinal))
        {
            markerLines = isCSharp ? CSharpMarkerLines(text, relativePath) : TextMarkerLines(text);
        }

        return new FileScan(relativePath, tenantSites, appIdSites, anchors, markerLines);
    }

    /// <summary>R2：生产 C# 里名字含 AppId / appId / app_id 的声明，以及整体就是一个标识符的字符串字面量（列名、凭据字段名、字典键）。</summary>
    public static IReadOnlyList<ResidualSite> FindAppIdDeclarations(string relativePath, string text)
    {
        var sites = new List<ResidualSite>();
        if (!AppIdFragments.Any(fragment => text.Contains(fragment, StringComparison.Ordinal)))
        {
            return sites;
        }

        var root = CSharpSyntaxTree.ParseText(text, path: relativePath).GetRoot();
        foreach (var node in root.DescendantNodes())
        {
            var identifier = DeclarationIdentifier(node);
            if (identifier is { } token && ContainsAppIdFragment(token.ValueText))
            {
                sites.Add(Site(token, node.Kind().ToString()));
            }
        }

        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                continue;
            }

            var value = literal.Token.ValueText;
            if (WholeIdentifierRegex.IsMatch(value) && ContainsAppIdFragment(value))
            {
                sites.Add(Site(literal.Token, "StringLiteral"));
            }
        }

        return sites;
    }

    /// <summary>C# 注释位置（// 与 /* */ 与 XML 文档注释）带标记的行号；字符串里的标记是字面量，不计入。</summary>
    public static IReadOnlySet<int> CSharpMarkerLines(string text, string relativePath)
    {
        var markerLines = new HashSet<int>();
        if (!text.Contains(KeepMarker, StringComparison.Ordinal))
        {
            return markerLines;
        }

        var compilation = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(text, path: relativePath).GetRoot();
        foreach (var trivia in compilation.DescendantTokens().SelectMany(token => token.LeadingTrivia.Concat(token.TrailingTrivia))
                     .Concat(compilation.EndOfFileToken.LeadingTrivia).Concat(compilation.EndOfFileToken.TrailingTrivia))
        {
            if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && !trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)
                                                                   && !trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) && !trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
            {
                continue;
            }

            var pieces = trivia.ToFullString().Split('\n');
            var startLine = trivia.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            for (var offset = 0; offset < pieces.Length; offset++)
            {
                if (pieces[offset].Contains(KeepMarker, StringComparison.Ordinal))
                {
                    markerLines.Add(startLine + offset);
                }
            }
        }

        return markerLines;
    }

    /// <summary>非 C# 文本（ts / vue / json / yml 等）里注释位置带标记的行号；行内字符串与跨行块注释都按注释 / 字符串状态区分。</summary>
    public static IReadOnlySet<int> TextMarkerLines(string text)
    {
        var markerLines = new HashSet<int>();
        var lines = LineBreakRegex.Split(text);
        var inBlockComment = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var commentRanges = new List<(int Start, int End)>();
            var inString = false;
            var quote = '\0';
            var commentStart = inBlockComment ? 0 : -1;
            for (var position = 0; position < line.Length; position++)
            {
                var current = line[position];
                var next = position + 1 < line.Length ? line[position + 1] : '\0';
                if (inBlockComment)
                {
                    if (current == '*' && next == '/')
                    {
                        commentRanges.Add((commentStart, position + 2));
                        inBlockComment = false;
                        commentStart = -1;
                        position++;
                    }

                    continue;
                }

                if (inString)
                {
                    if (current == '\\')
                    {
                        position++;
                    }
                    else if (current == quote)
                    {
                        inString = false;
                    }

                    continue;
                }

                if (current == '/' && next == '/')
                {
                    commentRanges.Add((position, line.Length));
                    break;
                }

                if (current == '/' && next == '*')
                {
                    inBlockComment = true;
                    commentStart = position;
                    position++;
                    continue;
                }

                if (current == '"' || current == '\'' || current == '`')
                {
                    inString = true;
                    quote = current;
                }
            }

            if (inBlockComment)
            {
                commentRanges.Add((commentStart, line.Length));
            }

            if (commentRanges.Any(range => line.IndexOf(KeepMarker, range.Start, StringComparison.Ordinal) is var marker && marker >= 0 && marker < range.End))
            {
                markerLines.Add(index + 1);
            }
        }

        return markerLines;
    }

    /// <summary>R6：JsonMigration 历史样本里名为 appId / AppId 的匿名对象键、赋值目标与声明必须是 string（右侧必须是字符串字面量），字节类型保护不写行号钉与数量钉。</summary>
    public static IReadOnlyList<string> HistoricalSampleViolations(string relativePath, string text)
    {
        var root = CSharpSyntaxTree.ParseText(text, path: relativePath).GetRoot();
        var violations = new List<string>();
        foreach (var node in root.DescendantNodes())
        {
            if (node is PropertyDeclarationSyntax property && HistoricalKeyNameRegex.IsMatch(property.Identifier.ValueText) && !IsStringType(property.Type))
            {
                violations.Add(Describe(property, relativePath, $"属性 {property.Identifier.ValueText} 的类型必须是 string"));
            }

            if (node is FieldDeclarationSyntax field && !IsStringType(field.Declaration.Type))
            {
                foreach (var variable in field.Declaration.Variables.Where(variable => HistoricalKeyNameRegex.IsMatch(variable.Identifier.ValueText)))
                {
                    violations.Add(Describe(variable, relativePath, $"字段 {variable.Identifier.ValueText} 的类型必须是 string"));
                }
            }

            if (node is AnonymousObjectMemberDeclaratorSyntax { NameEquals: not null } anonymous
                && HistoricalKeyNameRegex.IsMatch(anonymous.NameEquals.Name.Identifier.ValueText)
                && !IsStringLiteral(anonymous.Expression))
            {
                violations.Add(Describe(anonymous, relativePath, $"匿名对象键 {anonymous.NameEquals.Name.Identifier.ValueText} 的右侧必须是字符串字面量"));
            }

            if (node is AssignmentExpressionSyntax assignment && assignment.IsKind(SyntaxKind.SimpleAssignmentExpression)
                                                              && TryGetHistoricalKeyName(assignment.Left, out var targetName) && !IsStringLiteral(assignment.Right))
            {
                violations.Add(Describe(assignment, relativePath, $"{targetName} 的赋值右侧必须是字符串字面量"));
            }

            if (node is ImplicitElementAccessSyntax elementAccess && TryGetHistoricalKeyName(elementAccess, out var elementName)
                                                                  && !IsStringKeyedContainer(elementAccess, out var containerDescription))
            {
                violations.Add(Describe(elementAccess, relativePath, $"键 {elementName} 所在容器必须是 {containerDescription}"));
            }

            if (node is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
                                                        && HistoricalKeyNameRegex.IsMatch(literal.Token.ValueText)
                                                        && literal.Parent is InitializerExpressionSyntax { } initializer && initializer.IsKind(SyntaxKind.ArrayInitializerExpression)
                                                        && !IsStringElementArray(initializer, out var arrayDescription))
            {
                violations.Add(Describe(literal, relativePath, $"元素 \"{literal.Token.ValueText}\" 所在数组必须是 string[]（现为 {arrayDescription}）"));
            }
        }

        return violations;
    }

    /// <summary>R7：含 {appId 段的运行时路由集合必须恰好等于声明的 C424 D7 固定回调集合，且每个都符合固定形状。</summary>
    public static IReadOnlyList<string> FixedCallbackRouteDifferences(IEnumerable<string> appIdRoutes, IEnumerable<string> declaredFixedCallbacks)
    {
        var actual = appIdRoutes.ToHashSet(StringComparer.Ordinal);
        var declared = declaredFixedCallbacks.ToHashSet(StringComparer.Ordinal);
        var differences = new List<string>();
        foreach (var route in actual.Except(declared).Order(StringComparer.Ordinal))
        {
            differences.Add($"含 {{appId 段但不是声明的固定回调：{route}");
        }

        foreach (var route in declared.Except(actual).Order(StringComparer.Ordinal))
        {
            differences.Add($"声明的固定回调缺少 {{appId 应用段：{route}");
        }

        foreach (var route in actual.Where(route => !FixedCallbackRouteRegex.IsMatch(route)).Order(StringComparer.Ordinal))
        {
            differences.Add($"固定回调路由形状不符（应为 {{appId:long:min(1)}}/{{packageId:long:min(1)}}/NotifyXxx）：{route}");
        }

        return differences;
    }

    private static string Format(string relativePath, ResidualSite site)
    {
        return $"{relativePath}:{site.Line}:{site.Column}: {site.Token}";
    }

    private static string Describe(SyntaxNode node, string relativePath, string message)
    {
        var span = node.GetLocation().GetLineSpan();
        return $"{relativePath}:{span.StartLinePosition.Line + 1}:{span.StartLinePosition.Character + 1}: {message}";
    }

    private static ResidualSite Site(SyntaxToken token, string kind)
    {
        var span = token.GetLocation().GetLineSpan();
        return new ResidualSite(span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1, token.ValueText, kind);
    }

    private static bool ContainsAppIdFragment(string value)
    {
        return AppIdFragments.Any(fragment => value.Contains(fragment, StringComparison.Ordinal));
    }

    private static SyntaxToken? DeclarationIdentifier(SyntaxNode node)
    {
        return node switch
        {
            TypeDeclarationSyntax type => type.Identifier,
            EnumDeclarationSyntax enumeration => enumeration.Identifier,
            EnumMemberDeclarationSyntax member => member.Identifier,
            DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration.Identifier,
            MethodDeclarationSyntax method => method.Identifier,
            ConstructorDeclarationSyntax constructor => constructor.Identifier,
            DestructorDeclarationSyntax destructor => destructor.Identifier,
            LocalFunctionStatementSyntax localFunction => localFunction.Identifier,
            PropertyDeclarationSyntax property => property.Identifier,
            EventDeclarationSyntax eventDeclaration => eventDeclaration.Identifier,
            ParameterSyntax parameter => parameter.Identifier,
            VariableDeclaratorSyntax variable => variable.Identifier,
            ForEachStatementSyntax forEach => forEach.Identifier,
            SingleVariableDesignationSyntax designation => designation.Identifier,
            AnonymousObjectMemberDeclaratorSyntax { NameEquals: not null } anonymous => anonymous.NameEquals.Name.Identifier,
            _ => null
        };
    }

    private static bool TryGetHistoricalKeyName(ExpressionSyntax expression, out string name)
    {
        switch (expression)
        {
            case IdentifierNameSyntax identifier when HistoricalKeyNameRegex.IsMatch(identifier.Identifier.ValueText):
            {
                name = identifier.Identifier.ValueText;
                return true;
            }

            case MemberAccessExpressionSyntax { Name: var member } when HistoricalKeyNameRegex.IsMatch(member.Identifier.ValueText):
            {
                name = member.Identifier.ValueText;
                return true;
            }

            case ImplicitElementAccessSyntax { ArgumentList.Arguments.Count: 1 } implicitElement
                when implicitElement.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax implicitKey && IsHistoricalStringLiteral(implicitKey):
            {
                name = implicitKey.Token.ValueText;
                return true;
            }

            case ElementAccessExpressionSyntax { ArgumentList.Arguments.Count: 1 } element
                when element.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax elementKey && IsHistoricalStringLiteral(elementKey):
            {
                name = elementKey.Token.ValueText;
                return true;
            }

            default:
            {
                name = string.Empty;
                return false;
            }
        }
    }

    private static bool IsHistoricalStringLiteral(LiteralExpressionSyntax literal)
    {
        return literal.IsKind(SyntaxKind.StringLiteralExpression) && HistoricalKeyNameRegex.IsMatch(literal.Token.ValueText);
    }

    private static bool IsStringLiteral(ExpressionSyntax expression)
    {
        return expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression);
    }

    private static bool IsStringType(TypeSyntax type)
    {
        return type switch
        {
            PredefinedTypeSyntax predefined => predefined.Keyword.IsKind(SyntaxKind.StringKeyword),
            NullableTypeSyntax { ElementType: TypeSyntax element } => IsStringType(element),
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText is "String",
            _ => false
        };
    }

    private static bool IsStringElementType(TypeSyntax type)
    {
        return type is ArrayTypeSyntax array ? IsStringType(array.ElementType) : IsStringType(type);
    }

    private static bool IsStringKeyedContainer(SyntaxNode node, out string expectedDescription)
    {
        expectedDescription = "Dictionary<string, string> 之类的全 string 泛型容器";
        var initializer = node.Ancestors().OfType<InitializerExpressionSyntax>().FirstOrDefault();
        var creation = initializer?.Parent;
        var type = creation switch
        {
            ObjectCreationExpressionSyntax objectCreation => objectCreation.Type,
            ImplicitObjectCreationExpressionSyntax => null,
            _ => null
        };
        if (type == null)
        {
            return true;
        }

        if (type is not GenericNameSyntax generic)
        {
            return false;
        }

        return generic.TypeArgumentList.Arguments.All(IsStringType);
    }

    private static bool IsStringElementArray(InitializerExpressionSyntax initializer, out string description)
    {
        switch (initializer.Parent)
        {
            case ImplicitArrayCreationExpressionSyntax:
            {
                description = "new[] 推导";
                return true;
            }

            case ArrayCreationExpressionSyntax array:
            {
                description = array.Type.ElementType.ToString();
                return IsStringElementType(array.Type.ElementType);
            }

            case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } }:
            {
                description = declaration.Type.ToString();
                return declaration.Type is ArrayTypeSyntax declaredArray && IsStringType(declaredArray.ElementType);
            }

            case StackAllocArrayCreationExpressionSyntax stackAlloc:
            {
                description = stackAlloc.Type.ToString();
                return IsStringElementType(stackAlloc.Type);
            }

            case ImplicitStackAllocArrayCreationExpressionSyntax:
            {
                description = "stackalloc[] 推导";
                return true;
            }

            default:
            {
                description = initializer.Parent?.GetType().Name ?? "未知容器";
                return false;
            }
        }
    }
}