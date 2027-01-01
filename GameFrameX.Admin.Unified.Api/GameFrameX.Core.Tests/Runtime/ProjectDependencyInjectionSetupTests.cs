using GameFrameX.Application.Platform.GlobalPlatform;
using GameFrameX.Core.Job;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.DependencyInjection;
using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Core.Service.User;
using GameFrameX.Foundation.Localization.Providers;
using GameFrameX.Web.Api.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Runtime;

/// <summary>
/// 验证项目服务的注册边界、生命周期与接口实例共享。
/// </summary>
public class ProjectDependencyInjectionSetupTests
{
    [Fact]
    public void AddProjectDependencyInjection_RegistersKeyServicesWithExpectedLifetimes()
    {
        var services = new ServiceCollection();

        services.AddProjectDependencyInjection();

        AssertDescriptor(services, typeof(GlobalPlatformService), typeof(GlobalPlatformService), ServiceLifetime.Transient);
        AssertDescriptor(services, typeof(UserService), typeof(UserService), ServiceLifetime.Transient);
        AssertDescriptor(services, typeof(DynamicJobCompiler), typeof(DynamicJobCompiler), ServiceLifetime.Singleton);
        AssertDescriptor(services, typeof(IJobClusterServer), typeof(JobClusterServer), ServiceLifetime.Singleton);
    }

    [Fact]
    public void AddProjectDependencyInjection_DoesNotScanFoundationLibraryServices()
    {
        var services = new ServiceCollection();

        services.AddProjectDependencyInjection();

        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType == typeof(AssemblyResourceProvider));
    }

    [Fact]
    public void AddProjectDependencyInjection_IsIdempotentForConcreteDescriptors()
    {
        var services = new ServiceCollection();

        services.AddProjectDependencyInjection();
        services.AddProjectDependencyInjection();

        var count = services.Count(descriptor =>
            descriptor.ServiceType == typeof(DynamicJobCompiler)
            && descriptor.ImplementationType == typeof(DynamicJobCompiler));

        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SchedulerRegistration_SharesOneFactoryInEitherOrder(bool scheduleFirst)
    {
        var services = new ServiceCollection();
        if (scheduleFirst)
        {
            services.AddSchedule();
        }

        services.AddProjectDependencyInjection();
        services.AddSchedule();
        services.AddProjectDependencyInjection();

        using (var provider = services.BuildServiceProvider(validateScopes: true))
        {
            var factory = Assert.Single(provider.GetServices<ISchedulerFactory>());
            Assert.Same(factory, provider.GetRequiredService<ProjectSchedulerFactory>());
        }
    }

    [Fact]
    public void ScopedRegistration_SharesOnlyWithinScopeAndPreservesMultipleImplementations()
    {
        var services = new ServiceCollection();
        services.AddMarkedService(typeof(FirstOperation));
        services.AddMarkedService(typeof(SecondOperation));
        services.AddMarkedService(typeof(FirstOperation));

        using (var provider = services.BuildServiceProvider(validateScopes: true))
        using (var first = provider.CreateScope())
        using (var second = provider.CreateScope())
        {
            var operations = first.ServiceProvider.GetServices<IOperation>().ToArray();
            Assert.Equal(2, operations.Length);
            Assert.Same(first.ServiceProvider.GetRequiredService<FirstOperation>(), operations[0]);
            Assert.Same(first.ServiceProvider.GetRequiredService<SecondOperation>(), operations[1]);
            Assert.NotSame(operations[1], second.ServiceProvider.GetRequiredService<IOperation>());
        }
    }

    [Fact]
    public void Registration_IgnoresSuffixesAndExcludesMarkers()
    {
        var services = new ServiceCollection();
        services.AddProjectDependencyInjection();
        services.AddMarkedService(typeof(UnmarkedService));

        Assert.DoesNotContain(services, item => item.ServiceType == typeof(UnmarkedService)
            || item.ServiceType == typeof(ITransientDependency)
            || item.ServiceType == typeof(IScopedDependency)
            || item.ServiceType == typeof(ISingletonDependency));
        AssertDescriptor(services, typeof(FulfillmentClient), typeof(FulfillmentClient), ServiceLifetime.Scoped);
    }

    [Fact]
    public void Registration_RejectsConflictingLifetimes()
    {
        var services = new ServiceCollection();
        var exception = Assert.Throws<InvalidOperationException>(() => services.AddMarkedService(typeof(ConflictingOperation)));
        Assert.Contains(nameof(ConflictingOperation), exception.Message);
        Assert.Empty(services);
    }

    private interface IOperation
    {
    }

    private sealed class FirstOperation : IOperation, IScopedDependency
    {
    }

    private sealed class SecondOperation : IOperation, IScopedDependency
    {
    }

    private sealed class UnmarkedService
    {
    }

    private sealed class ConflictingOperation : ISingletonDependency, IScopedDependency
    {
    }

    private static void AssertDescriptor(IServiceCollection services, Type serviceType, Type implementationType, ServiceLifetime lifetime)
    {
        var descriptor = services.SingleOrDefault(item =>
            item.ServiceType == serviceType
            && item.ImplementationType == implementationType);

        Assert.NotNull(descriptor);
        Assert.Equal(lifetime, descriptor!.Lifetime);
    }
}