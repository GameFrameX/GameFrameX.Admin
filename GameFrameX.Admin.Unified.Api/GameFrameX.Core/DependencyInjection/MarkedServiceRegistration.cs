namespace GameFrameX.Core.DependencyInjection;

public static class MarkedServiceRegistration
{
    private static readonly Dictionary<Type, ServiceLifetime> Lifetimes = new()
    {
        [typeof(ISingletonDependency)] = ServiceLifetime.Singleton,
        [typeof(IScopedDependency)] = ServiceLifetime.Scoped,
        [typeof(ITransientDependency)] = ServiceLifetime.Transient
    };

    public static void AddMarkedServices(this IServiceCollection services, params System.Reflection.Assembly[] assemblies)
    {
        foreach (var type in ProjectTypeCatalog.EffectiveTypes)
        {
            if (type is { IsClass: true, IsAbstract: false, IsPublic: true, ContainsGenericParameters: false }
                && assemblies.Contains(type.Assembly))
            {
                services.AddMarkedService(type);
            }
        }
    }

    internal static void AddMarkedService(this IServiceCollection services, Type implementation)
    {
        var interfaces = implementation.GetInterfaces();
        var markers = interfaces.Where(Lifetimes.ContainsKey).ToArray();
        if (markers.Length == 0)
        {
            return;
        }

        if (markers.Length > 1)
        {
            throw new InvalidOperationException($"{implementation.FullName} 声明了多个依赖注入生命周期标记。");
        }

        var lifetime = Lifetimes[markers[0]];
        AddDescriptor(services, implementation, implementation, lifetime);
        foreach (var contract in interfaces)
        {
            if (!Lifetimes.ContainsKey(contract) && contract.Namespace?.StartsWith("GameFrameX.", StringComparison.Ordinal) == true)
            {
                AddDescriptor(services, contract, implementation, lifetime);
            }
        }
    }

    private static void AddDescriptor(IServiceCollection services, Type contract, Type implementation, ServiceLifetime lifetime)
    {
        if (services.Any(item => !item.IsKeyedService && item.ServiceType == contract &&
            (item.ImplementationType == implementation || item.ImplementationFactory?.Target is ServiceAlias alias && alias.Implementation == implementation)))
        {
            return;
        }

        // 有状态的服务通过具体类型解析，避免每个接口各自创建一个单例或作用域实例。
        if (contract != implementation && lifetime != ServiceLifetime.Transient)
        {
            services.Add(ServiceDescriptor.Describe(contract, new ServiceAlias(implementation).Resolve, lifetime));
            return;
        }

        services.Add(ServiceDescriptor.Describe(contract, implementation, lifetime));
    }

    private sealed record ServiceAlias(Type Implementation)
    {
        public object Resolve(IServiceProvider provider)
        {
            return provider.GetRequiredService(Implementation);
        }
    }
}
