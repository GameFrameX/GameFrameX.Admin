namespace GameFrameX.Core.Tests.Architecture;

/// <summary>
/// LegacyScopeResidualRules 的机制自测（R8）：用 Roslyn 解析代码片段作为合成输入，每个正反例成对，不依赖仓库内容。
/// </summary>
public sealed class LegacyScopeResidualRuleSelfTests
{
    private const string Production = "GameFrameX.Admin.Unified.Api/GameFrameX.Core/Probe.cs";
    private const string ProductionPayment = "GameFrameX.Admin.Unified.Api/Payment/GameFrameX.Payment.Wechat/Probe.cs";
    private const string ProductionMarkedDirectory = "GameFrameX.Admin.Unified.Api/c406-keep/Probe.cs";
    private const string TestFile = "GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/Probe.cs";
    private const string TypeScript = "GameFrameX.Admin.Unified.Vue/src/probe.ts";
    private const string ErrorCodeSource = "GameFrameX.Admin.Unified.Api/GameFrameX.Core/Enum/Errors/OnlineErrorCode.cs";
    private const string ErrorCodesJson = "GameFrameX.Admin.Unified.Api/error-codes.json";
    private const string EnglishPage = "GameFrameX.Admin.Unified.Vue/src/i18n/pages/errors/en.ts";

    private static LegacyScopeResidualRules.GuardReport Evaluate(params (string RelativePath, string Text)[] files)
    {
        return LegacyScopeResidualRules.Evaluate(files);
    }

    private static IReadOnlyList<string> Historical(string source)
    {
        return LegacyScopeResidualRules.HistoricalSampleViolations(TestFile, source);
    }

    // ============ R1 租户族：同一行注释位置的 c406-keep 才放行 ============

    [Fact]
    public void R1_LineCommentMarker_AllowsTenantToken()
    {
        Assert.Equal(0, Evaluate((Production, "var tenant = 1; // c406-keep（探针）")).Total);
    }

    [Fact]
    public void R1_BlockCommentMarker_AllowsTenantToken()
    {
        Assert.Equal(0, Evaluate((Production, "var tenant = 1; /* c406-keep（探针） */")).Total);
        Assert.Equal(0, Evaluate((Production, "/* c406-keep（探针） */ var tenant = 1;")).Total);
    }

    [Fact]
    public void R1_NoMarker_Fails()
    {
        var report = Evaluate((Production, "var tenant = 1;"));
        Assert.Equal(Production + ":1:5: tenant", Assert.Single(report.Violations));
    }

    [Fact]
    public void R1_MarkerInsideString_Fails()
    {
        var report = Evaluate((Production, "var tenant = \"// c406-keep（探针）\";"));
        Assert.Single(report.Violations);
        Assert.Empty(report.Dangling);
    }

    [Fact]
    public void R1_MarkerOnPreviousLine_DoesNotCount()
    {
        var report = Evaluate((Production, "// c406-keep（探针）\nvar tenant = 1;"));
        Assert.Equal(Production + ":2:5: tenant", Assert.Single(report.Violations));
        Assert.Single(report.Dangling);
    }

    [Fact]
    public void R1_FileHeaderComment_DoesNotExemptOtherLines()
    {
        var report = Evaluate((Production, "// c406-keep（探针）\n// 文件头说明\nvar tenant = 1;"));
        Assert.Equal(Production + ":3:5: tenant", Assert.Single(report.Violations));
        Assert.Single(report.Dangling);
    }

    [Fact]
    public void R1_TextFile_OnlyCommentPositionMarkerCounts()
    {
        Assert.Equal(0, Evaluate((TypeScript, "const tenant = 1; // c406-keep")).Total);
        Assert.Equal(0, Evaluate((TypeScript, "const tenant = 1; /* c406-keep */")).Total);
        Assert.Equal(0, Evaluate((TypeScript, "const tenant = 1; /* c406-keep\n   跨行块注释 */")).Total);
        var previousLine = Evaluate((TypeScript, "/* c406-keep\n   跨行块注释 */\nconst tenant = 1;"));
        Assert.Equal(TypeScript + ":3:7: tenant", Assert.Single(previousLine.Violations));
        Assert.Single(previousLine.Dangling);
        Assert.Single(Evaluate((TypeScript, "const tenant = '// c406-keep';")).Violations);
        Assert.Single(Evaluate((TypeScript, "const tenant = 1;")).Violations);
    }

    // ============ R2 AppId 族：只扫生产 C# 的声明与整体标识符字面量 ============

    [Fact]
    public void R2_PropertyDeclaration_WithoutMarkerFails_WithMarkerPasses()
    {
        var unmarked = Evaluate((Production, "public string AppId { get; set; }"));
        Assert.Equal(Production + ":1:15: AppId [PropertyDeclaration]", Assert.Single(unmarked.Violations));
        Assert.Equal(0, Evaluate((Production, "public string AppId { get; set; } // c406-keep（探针）")).Total);
    }

    [Fact]
    public void R2_MemberUse_IsNotReported()
    {
        Assert.Equal(0, Evaluate((Production, "var x = options.AppId;")).Total);
        Assert.Equal(0, Evaluate((Production, "var y = request.appId;")).Total);
        Assert.Equal(0, Evaluate((Production, "var z = payment.AppId.ToString();")).Total);
    }

    [Fact]
    public void R2_Parameter_WithoutMarker_Fails()
    {
        var report = Evaluate((Production, "void Probe(string appId) { }"));
        Assert.Equal(Production + ":1:19: appId [Parameter]", Assert.Single(report.Violations));
        Assert.Equal(0, Evaluate((Production, "void Probe(string appId) { } // c406-keep（探针）")).Total);
    }

    [Fact]
    public void R2_ColumnNameAndFieldLiterals_WithoutMarker_Fail()
    {
        var report = Evaluate((Production, "class Probe\n{\n    [SugarColumn(ColumnName = \"app_id\")] public string AppId { get; set; }\n    public void Probe() { Fields.Add(Field(\"AppId\")); }\n}"));
        Assert.Contains(report.Violations, violation => violation.StartsWith(Production + ":3:", StringComparison.Ordinal) && violation.EndsWith(": app_id [StringLiteral]", StringComparison.Ordinal));
        Assert.Contains(report.Violations, violation => violation.StartsWith(Production + ":3:", StringComparison.Ordinal) && violation.EndsWith(": AppId [PropertyDeclaration]", StringComparison.Ordinal));
        Assert.Contains(report.Violations, violation => violation.StartsWith(Production + ":4:", StringComparison.Ordinal) && violation.EndsWith(": AppId [StringLiteral]", StringComparison.Ordinal));
        Assert.Equal(3, report.Violations.Count);
        Assert.Equal(0, Evaluate((Production, "class Probe\n{\n    [SugarColumn(ColumnName = \"app_id\")] public string AppId { get; set; } // c406-keep（探针）\n    public void Probe() { Fields.Add(Field(\"AppId\")); } // c406-keep（探针）\n}")).Total);
    }

    [Fact]
    public void R2_AnonymousKey_WithoutMarkerFails_ObjectInitializerRightSideFailsR6()
    {
        var report = Evaluate((Production, "var body = new { appId = \"x\" };"));
        Assert.Equal(Production + ":1:18: appId [AnonymousObjectMemberDeclarator]", Assert.Single(report.Violations));
        Assert.Equal(0, Evaluate((Production, "var body = new { appId = \"x\" }; // c406-keep（探针）")).Total);
        Assert.Empty(Historical("var body = new { appId = \"x\" };"));
        Assert.Single(Historical("var body = new { appId = new { } };"));
        Assert.Single(Historical("var body = new { AppId = options.AppId };"));
    }

    [Theory]
    [InlineData("var appId = 1;", "appId", "VariableDeclarator")]
    [InlineData("var (appId, other) = pair;", "appId", "SingleVariableDesignation")]
    [InlineData("foreach (var appId in list) { }", "appId", "ForEachStatement")]
    [InlineData("void appId() { }", "appId", "LocalFunctionStatement")]
    [InlineData("enum Probe { appId }", "appId", "EnumMemberDeclaration")]
    [InlineData("class appId { }", "appId", "ClassDeclaration")]
    [InlineData("class Probe { string appId; }", "appId", "VariableDeclarator")]
    [InlineData("class Probe { public int SubAppId { get; set; } }", "SubAppId", "PropertyDeclaration")]
    [InlineData("class Probe { public Probe(string app_id) { } }", "app_id", "Parameter")]
    public void R2_OtherDeclarationKinds_WithoutMarkerFail_WithMarkerPass(string source, string token, string kind)
    {
        var report = Evaluate((Production, source));
        Assert.Contains(report.Violations, violation => violation.EndsWith(": " + token + " [" + kind + "]", StringComparison.Ordinal));
        Assert.Equal(0, Evaluate((Production, source + " // c406-keep（探针）")).Total);
    }

    [Fact]
    public void R2_PathContainingPaymentOrMarkerDirectory_IsNotAnExemption()
    {
        Assert.Single(Evaluate((ProductionPayment, "public string AppId { get; set; }")).Violations);
        Assert.Single(Evaluate((ProductionMarkedDirectory, "public string AppId { get; set; }")).Violations);
    }

    [Fact]
    public void R2_LineNumberIrrelevant()
    {
        var padding = string.Concat(Enumerable.Repeat("\n", 30));
        var top = Evaluate((Production, "public string AppId { get; set; }"));
        var moved = Evaluate((Production, padding + "public string AppId { get; set; }"));
        Assert.Equal(Production + ":1:15: AppId [PropertyDeclaration]", Assert.Single(top.Violations));
        Assert.Equal(Production + ":31:15: AppId [PropertyDeclaration]", Assert.Single(moved.Violations));
        Assert.Equal(0, Evaluate((Production, padding + "public string AppId { get; set; } // c406-keep（探针）")).Total);
    }

    [Fact]
    public void R2_TestProjectAndNonCSharp_AreNotScannedForAppIdFamily()
    {
        Assert.Equal(0, Evaluate((TestFile, "public string AppId { get; set; }")).Total);
        Assert.Equal(0, Evaluate((TypeScript, "const appId = 'x';")).Total);
        Assert.Equal(0, Evaluate((TypeScript, "export interface Probe { appId: string }")).Total);
    }

    [Fact]
    public void R2_RouteTemplateLiteral_IsR7ObjectNotR2Object()
    {
        Assert.Equal(0, Evaluate((Production, "class Probe\n{\n    [HttpGet(\"~/{appId:long:min(1)}/{packageId:long:min(1)}/NotifyProbe\")] public void Notify() { }\n}")).Total);
    }

    // ============ R3 守护自身源文件不参与 ============

    [Fact]
    public void R3_GuardOwnSource_IsNotScanned()
    {
        var report = Evaluate(("GameFrameX.Admin.Unified.Api/GameFrameX.Core.Tests/Architecture/" + nameof(LegacyScopeResidualGuardTests) + ".cs", "var tenant = 1; public string AppId { get; set; } // c406-keep"));
        Assert.Equal(0, report.Total);
    }

    // ============ R4 生成镜像：镜像里的租户族 token 必须在来源已放行集合里 ============

    [Fact]
    public void R4_MirrorTokenInSourceAllowedSet_Passes()
    {
        var report = Evaluate(
            (ErrorCodeSource, "[ErrorText(\"Online cross-tenant request denied\")] // c406-keep（探针）"),
            (ErrorCodesJson, "{\n  \"en-US\": \"Online cross-tenant request denied\"\n}"),
            (EnglishPage, "'70000001': 'Online cross-tenant request denied',"));
        Assert.Equal(0, report.Total);
    }

    [Fact]
    public void R4_MirrorTokenOutsideSourceAllowedSet_Fails()
    {
        var report = Evaluate(
            (ErrorCodeSource, "[ErrorText(\"Online cross-tenant request denied\")] // c406-keep（探针）"),
            (ErrorCodesJson, "{\n  \"en-US\": \"tenant_ prefix denied\"\n}"),
            (EnglishPage, "'x': 'cross-tenant request denied',"));
        Assert.Equal(2, report.MirrorOverflow.Count);
        Assert.StartsWith(ErrorCodesJson + ":2:", report.MirrorOverflow[0], StringComparison.Ordinal);
    }

    [Fact]
    public void R4_SourceWithoutMarker_MirrorAlwaysFails()
    {
        var report = Evaluate(
            (ErrorCodeSource, "[ErrorText(\"Online cross-tenant request denied\")]"),
            (ErrorCodesJson, "{\n  \"en-US\": \"Online cross-tenant request denied\"\n}"),
            (EnglishPage, "'x': 'cross-tenant request denied',"));
        Assert.Single(report.Violations);
        Assert.Equal(2, report.MirrorOverflow.Count);
    }

    // ============ R5 悬空标记 ============

    [Fact]
    public void R5_DanglingMarker_Fails()
    {
        var production = Evaluate((Production, "// c406-keep（探针）\nvar x = 1;"));
        Assert.Equal(new[] { Production + ":1: 悬空 c406-keep" }, production.Dangling);
        Assert.Single(Evaluate((TestFile, "var x = 1; // c406-keep")).Dangling);
        Assert.Single(Evaluate((TypeScript, "const x = 1; // c406-keep")).Dangling);
        Assert.Single(Evaluate((Production, "var x = options.AppId; // c406-keep（探针）")).Dangling);
    }

    [Fact]
    public void R5_MarkerOnLegacyAnchorLine_IsNotDangling()
    {
        Assert.Equal(0, Evaluate((TestFile, "Assert.Null(body.AppId); // c406-keep（负向断言）")).Total);
        Assert.Equal(0, Evaluate((TypeScript, "expect('appId' in req).toBe(false) // c406-keep")).Total);
    }

    // ============ R6 JsonMigration 历史样本：键与赋值必须是字符串 ============

    [Theory]
    [InlineData("class Probe { public string? AppId { get; set; } }", 0)]
    [InlineData("class Probe { public object AppId { get; set; } }", 1)]
    [InlineData("class Probe { public const string AppId = \"x\"; }", 0)]
    [InlineData("class Probe { public string AppId = \"x\"; }", 0)]
    [InlineData("class Probe { public long AppId = 1; }", 1)]
    [InlineData("string[] a = { \"appId\", \"x\" };", 0)]
    [InlineData("object[] a = { \"appId\", \"x\" };", 1)]
    [InlineData("var a = new[] { \"appId\", \"x\" };", 0)]
    [InlineData("var a = new object[] { \"appId\", \"x\" };", 1)]
    [InlineData("IDictionary<string, string> d = new Dictionary<string, string> { [\"appId\"] = \"x\" };", 0)]
    [InlineData("var d = new Dictionary<string, object> { [\"appId\"] = \"x\" };", 1)]
    [InlineData("var d = new Dictionary<string, string> { [\"appId\"] = new object() };", 1)]
    [InlineData("probe.AppId = \"x\";", 0)]
    [InlineData("probe.AppId = 1;", 1)]
    [InlineData("probe[\"AppId\"] = \"x\";", 0)]
    [InlineData("probe[\"AppId\"] = body;", 1)]
    [InlineData("var x = \"AppId\";", 0)]
    public void R6_HistoricalKeySites_MustStayStringTyped(string source, int expectedViolations)
    {
        Assert.Equal(expectedViolations, Historical(source).Count);
    }
}