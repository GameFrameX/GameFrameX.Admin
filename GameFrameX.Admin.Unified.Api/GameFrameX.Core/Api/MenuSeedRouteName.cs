using System.Text.Json;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Api;

/// <summary>种子在 MVC 启动前构建，使用原生模板组合读取控制器声明。契约测试与实际端点逐条对账。</summary>
public static class MenuSeedRouteName
{
    public static string Of<TController>(string methodName) where TController : ControllerBase
    {
        var path = typeof(TController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.Name == methodName)
            .Select(method => Template(typeof(TController), method))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Single();
        const string prefix = "api/";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"菜单权限必须指向管理接口 {path}");
        }

        // 按钮权限码沿用已有的存储格式，不参与 MVC 路由生成。
        var segments = path[prefix.Length..].Split('/');
        segments[0] = JsonNamingPolicy.CamelCase.ConvertName(segments[0]);
        segments[1] = JsonNamingPolicy.CamelCase.ConvertName(segments[1]);
        return string.Join(':', segments);
    }

    public static string Template(Type controller, MethodInfo method)
    {
        var template = AttributeRouteModel.CombineTemplates(controller.GetCustomAttribute<RouteAttribute>()!.Template,
            method.GetCustomAttribute<HttpMethodAttribute>()!.Template)!;
        var action = method.Name.EndsWith("Async", StringComparison.Ordinal) ? method.Name[..^5] : method.Name;

        return AttributeRouteModel.ReplaceTokens(template, new Dictionary<string, string?>
        {
            ["controller"] = controller.Name[..^"Controller".Length],
            ["action"] = action
        });
    }
}
