namespace GameFrameX.Core.Service;

/// <summary>
/// 三个 API 宿主共用 MVC 控制器模板，动作特性声明 HTTP 方法与可选路径参数。
/// </summary>
[Route(BaseController.RouteTemplate)]
[ApiController]
public abstract class BaseController : ControllerBase
{
    public const string RouteTemplate = "api/[controller]/[action]";
}