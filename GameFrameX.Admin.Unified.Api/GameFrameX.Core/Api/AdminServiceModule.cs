namespace GameFrameX.Core.Api;

/// <summary>业务层独立校验操作所属模块，防止以其他模块的授权调用共享 CRUD。</summary>
public static class AdminServiceModule
{
    public static string Name(Type serviceType)
    {
        var name = serviceType.Name;
        if (name.EndsWith("Service", StringComparison.Ordinal))
        {
            name = name[..^"Service".Length];
        }

        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
