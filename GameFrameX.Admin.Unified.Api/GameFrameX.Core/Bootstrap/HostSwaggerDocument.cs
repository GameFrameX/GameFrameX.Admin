namespace GameFrameX.Core.Bootstrap;

/// <summary>宿主的 Swagger 文档标识、显示标题与默认访问路径。</summary>
public sealed record HostSwaggerDocument(string Name)
{
    public string Title { get; } = Assembly.GetEntryAssembly()?.GetName().Name ?? Name;
    public string RouteTemplate => $"swagger/{Name}/swagger.json";
}
