using System.Reflection;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace GameFrameX.Core.Tests.Authorization.Evidence;

/// <summary>
/// 一个实际暴露的 Admin MVC 动作按 HTTP 方法展开后的键级视图。数据全部来自真实 MVC 动作描述符，不含任何推导。
/// </summary>
internal sealed class AdminActionKey
{
    public const string Host = "web";

    public AdminActionKey(string httpMethod, string routePath, string template, ControllerActionDescriptor descriptor)
    {
        HttpMethod = httpMethod;
        RoutePath = routePath;
        Template = template;
        Descriptor = descriptor;
    }

    public string HttpMethod { get; }

    public string RoutePath { get; }

    public string Template { get; }

    public ControllerActionDescriptor Descriptor { get; }

    public string Key => HttpMethod + " " + RoutePath;

    public Type ConcreteType => Descriptor.ControllerTypeInfo.AsType();

    public MethodInfo Method => Descriptor.MethodInfo;
}
