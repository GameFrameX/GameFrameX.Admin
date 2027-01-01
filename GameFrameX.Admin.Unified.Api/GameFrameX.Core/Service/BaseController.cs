namespace GameFrameX.Core.Service;

/// <summary>
/// Client 与 Hub 继承此模板，Admin 动态控制器使用同一个 MVC 模板。
/// </summary>
[Route(BaseController.RouteTemplate)]
[ApiController]
public abstract class BaseController : Controller
{
    public const string RouteTemplate = "api/[controller]/[action]";
}