using System.Reflection;

namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一个待解析的实际动作：具体服务类型、动作方法、HTTP 方法与路由模板都取自真实 MVC 描述符。
/// </summary>
public sealed record AuthorizationActionInput(Type ConcreteType, MethodInfo Action, string HttpMethod, string RoutePath);
