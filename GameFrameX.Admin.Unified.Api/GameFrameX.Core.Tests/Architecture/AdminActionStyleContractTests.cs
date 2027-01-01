using System.ComponentModel;
using System.Reflection;
using System.Text.RegularExpressions;
using GameFrameX.Application.Platform.Dictionary;
using GameFrameX.Core.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.Architecture;

// ：Admin API Action 写法规范契约测试。规范正文：gfx-doc/agent-handbook/admin-api-action-style.md（单一事实来源）。
// 六规则 + 试点 URL 冻结断言：
//  业务类不重复声明控制器模板。
//  禁绝对路径模板（唯一长期豁免：SystemAuthController swagger 集成端点）
//  禁 action 路由段 Async 后缀（起方法名 Async 由 AsyncSuffixContractTests 强制，URL 段契约独立守护）
//  禁类级 [AllowAnonymous]（匿名写可达收口； 落地后例外清零，死条目断言强制清理）
//  declared public action 必须带 [DisplayName]（Swagger 展示名；inherit:true 继承基类的算数）
//  服务文件禁止使用纯文本抛出业务错误（错误抛出唯一标准 BusinessError.Oh(XxxErrorCode.X)，见规范）
//  试点 GlobalDictionaryTypeController URL 冻结端到端断言（显式模板重写前后 api/globalDictionaryType/* 路由与谓词逐条一致）
// 双向断言：新增违规失败（防回潮）；例外清单出现死条目也失败（防僵尸例外，参照 DtoNamingConventionTests 模式）。
// 例外清单随按模块清零批次（notes.md 批次 A1→）只减不增；试点服务 GlobalDictionaryTypeController 重写完成后即从 例外移除。
public sealed class AdminActionStyleContractTests
{
    private static readonly string RepositoryRoot = GetRepositoryRoot();

    // ============ 绝对路径模板：TypeName.MethodName 粒度 ============

    private static readonly HashSet<string> AbsoluteTemplateLegacy = new(StringComparer.Ordinal)
    {
        // SystemAuthController swagger 集成专用端点（规范 唯一长期豁免）
        "SystemAuthController.SwaggerCheckUrl",
        "SystemAuthController.SwaggerSubmitUrlAsync"
    };

    // ============ Async 后缀：TypeName.MethodName 粒度 ============

    private static readonly HashSet<string> AsyncRouteSegmentLegacy = new(StringComparer.Ordinal)
    {
        // 保留现有菜单权限接口的公开路径。
        "GlobalMenuController.GetEndpointPermissionMapAsync"
    };

    // ============ 类级 [AllowAnonymous]：落地后本清单必须清零 ============

    private static readonly HashSet<string> ClassLevelAllowAnonymousLegacy = new(StringComparer.Ordinal)
    {
    };

    // ============ [DisplayName] 存在性：TypeName.MethodName 粒度 ============

    private static readonly HashSet<string> DisplayNameLegacy = new(StringComparer.Ordinal)
    {
    };

    private static readonly Regex BareChineseErrorRegex = new(@"BusinessError\.Oh\(\s*\$?""", RegexOptions.Compiled);

    // 服务文件清单来源：与盘点（notes.md / inventory.json）同源——管理端业务服务所在的目录
    private static readonly string[] AdminServiceDirectories =
    {
        "GameFrameX.Application",
        "GameFrameX.Core/Service"
    };

    [Fact]
    public void S1_ControllersDeclareNativeTemplates()
    {
        foreach (var type in EnumerateAdminControllerTypes())
        {
            Assert.Empty(type.GetCustomAttributes<RouteAttribute>(false));
            Assert.Equal(GameFrameX.Core.Service.BaseController.RouteTemplate, Assert.Single(type.GetCustomAttributes<RouteAttribute>(true)).Template);
        }
    }

    [Fact]
    public void S2_HttpTemplates_MustNotBeAbsolutePath()
    {
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in EnumerateAdminControllerTypes())
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            var template = GetHttpTemplate(method);
            if (template is not null && template.StartsWith("/", StringComparison.Ordinal)) actual.Add(type.Name + "." + method.Name);
        }

        AssertNoNewAndNoStale("S2", actual, AbsoluteTemplateLegacy,
            "显式模板禁止绝对路径（以 / 开头会绕过 api/{controller} 前缀）；swagger 集成端点为规范 §1 唯一长期豁免。");
    }

    [Fact]
    public void S3_ActionRouteSegments_MustNotEndWithAsync()
    {
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in EnumerateAdminControllerTypes())
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (method.IsSpecialName || method.IsDefined(typeof(NonActionAttribute), false)) continue;

            Assert.Single(method.GetCustomAttributes<HttpMethodAttribute>());
            var segmentSource = MenuSeedRouteName.Template(type, method).Split('/').Take(3).Last();
            if (segmentSource != null && segmentSource.EndsWith("Async", StringComparison.Ordinal)) actual.Add(type.Name + "." + method.Name);
        }

        AssertNoNewAndNoStale("S3", actual, AsyncRouteSegmentLegacy,
            "action 路由段来源（Name 特性 / 无模板时方法名）禁止 Async 后缀（C289 起方法名 Async 后缀由 AsyncSuffixContractTests 强制，URL 段契约独立守护）；URL 冻结期存量走例外。");
    }

    [Fact]
    public void S4_ControllerClasses_MustNotHaveClassLevelAllowAnonymous()
    {
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in EnumerateAdminControllerTypes())
            if (type.IsDefined(typeof(AllowAnonymousAttribute), false))
                actual.Add(type.Name);

        AssertNoNewAndNoStale("S4", actual, ClassLevelAllowAnonymousLegacy,
            "控制器禁止类级 [AllowAnonymous]（类级特性使全部 action 含写操作匿名可达）；公开端点一律 action 级标注 + 目录 IsPublic 登记。C258 落地后例外清单必须清零。");
    }

    [Fact]
    public void S5_DeclaredPublicActions_RequireDisplayName()
    {
        var actual = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in EnumerateAdminControllerTypes())
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (method.IsSpecialName || method.IsDefined(typeof(NonActionAttribute), false)) continue;

            if (!method.IsDefined(typeof(DisplayNameAttribute), true)) actual.Add(type.Name + "." + method.Name);
        }

        AssertNoNewAndNoStale("S5", actual, DisplayNameLegacy,
            "公开 action 必须带 [DisplayName(\"中文\")]（规范 §7 元数据必填，Swagger 展示名）。");
    }

    [Fact]
    public void S6_ServiceFiles_RequireEnumBusinessErrors()
    {
        var actual = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in EnumerateAdminServiceSourceFiles())
        {
            var source = File.ReadAllText(file);
            var count = BareChineseErrorRegex.Matches(StripComments(source)).Count;
            if (count > 0) actual[ToRelative(file)] = count;
        }

        Assert.Empty(actual);
    }

    // ============ 试点 URL 冻结：GlobalDictionaryTypeController 显式模板重写前后路由逐条一致 ============

    [Theory]
    [InlineData(nameof(GlobalDictionaryTypeController.PageAsync), "api/globalDictionaryType/page", "POST")]
    [InlineData(nameof(GlobalDictionaryTypeController.GetListAsync), "api/globalDictionaryType/list", "GET")]
    [InlineData(nameof(GlobalDictionaryTypeController.GetDataListAsync), "api/globalDictionaryType/dataList", "GET")]
    [InlineData(nameof(GlobalDictionaryTypeController.AddDictionaryTypeAsync), "api/globalDictionaryType/add", "POST")]
    [InlineData(nameof(GlobalDictionaryTypeController.UpdateDictionaryTypeAsync), "api/globalDictionaryType/update", "POST")]
    [InlineData(nameof(GlobalDictionaryTypeController.DeleteDictionaryTypeAsync), "api/globalDictionaryType/delete", "POST")]
    [InlineData(nameof(GlobalDictionaryTypeController.GetDetailAsync), "api/globalDictionaryType/detail", "GET")]
    [InlineData(nameof(GlobalDictionaryTypeController.SetStatusAsync), "api/globalDictionaryType/setStatus", "POST")]
    [InlineData(nameof(GlobalDictionaryTypeController.GetAllDictionaryListAsync), "api/globalDictionaryType/allDictionaryList", "GET")]
    public void S7_PilotGlobalDictionaryType_RouteAndVerbFrozenAfterExplicitTemplateRewrite(string methodName, string expectedTemplate, string expectedVerb)
    {
        var action = Assert.Single(AdminEndpointGoldenSnapshotTests.Actions.Value,
            item => item.ControllerTypeInfo.AsType() == typeof(GlobalDictionaryTypeController) && item.MethodInfo.Name == methodName);
        Assert.Equal(expectedTemplate, action.AttributeRouteInfo!.Template);
        var constraint = Assert.Single(action.ActionConstraints!.OfType<HttpMethodActionConstraint>());
        Assert.Contains(expectedVerb, constraint.HttpMethods);
    }

    // ============ 工具 ============

    /// <summary>取 action 的 HTTP 特性模板；三种字面形态（字符串 / CrudActionRoutes 常量 / nameof）经特性实例统一为 Template 值。</summary>
    private static string? GetHttpTemplate(MethodInfo method)
    {
        var attribute = method.GetCustomAttribute<HttpMethodAttribute>(true);
        if (attribute is null) return null;

        return string.IsNullOrWhiteSpace(attribute.Template) ? null : attribute.Template.Trim();
    }

    private static IEnumerable<Type> EnumerateAdminControllerTypes()
    {
        return AdminEndpointGoldenSnapshotTests.Actions.Value.Select(action => action.ControllerTypeInfo.AsType()).Distinct();
    }

    private static IEnumerable<string> EnumerateAdminServiceSourceFiles()
    {
        foreach (var directory in AdminServiceDirectories)
        {
            var path = Path.Combine(RepositoryRoot, directory);
            if (!Directory.Exists(path)) continue;

            foreach (var file in Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories))
            {
                if (IsBuildOutput(file)) continue;

                yield return file;
            }
        }
    }

    private static string StripComments(string source)
    {
        source = Regex.Replace(source, @"//[^\n]*", string.Empty);
        source = Regex.Replace(source, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
        return source;
    }

    private static void AssertNoNewAndNoStale(string ruleId, HashSet<string> actual, HashSet<string> expected, string ruleDescription)
    {
        var newViolations = actual.Except(expected).Order(StringComparer.Ordinal).ToList();
        var staleExceptions = expected.Except(actual).Order(StringComparer.Ordinal).ToList();

        Assert.True(
            newViolations.Count == 0,
            ruleDescription + " 新增违规:" + Environment.NewLine + string.Join(Environment.NewLine, newViolations));
        Assert.True(
            staleExceptions.Count == 0,
            ruleId + " 例外清单存在已修复的僵尸条目（存量清理后必须同步删除对应例外项）:" + Environment.NewLine + string.Join(Environment.NewLine, staleExceptions));
    }

    private static bool IsBuildOutput(string file)
    {
        return file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
               || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
    }

    private static string ToRelative(string file)
    {
        return Path.GetRelativePath(RepositoryRoot, file).Replace('\\', '/');
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GameFrameX.Admin.Unified.slnx"))) directory = directory.Parent;

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
    }
}