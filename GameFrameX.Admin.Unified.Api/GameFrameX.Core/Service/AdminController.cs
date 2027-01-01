namespace GameFrameX.Core.Service;

/// <summary>管理动作的主服务由控制器基类声明，其他依赖由具体控制器按需注入。</summary>
public abstract class AdminController<TService> : BaseController where TService : class
{
    protected readonly TService _service;

    protected AdminController(TService service)
    {
        _service = service;
    }
}
