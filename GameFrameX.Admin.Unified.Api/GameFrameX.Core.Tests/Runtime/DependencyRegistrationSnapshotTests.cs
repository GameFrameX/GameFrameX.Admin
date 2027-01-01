using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Web.Api.DependencyInjection;
public class DependencyRegistrationSnapshotTests
{
    [Fact]
    public void Snapshot()
    {
        var services = new ServiceCollection();
        services.AddProjectDependencyInjection();
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "registrations.txt"), services.Select(item => $"{item.Lifetime} {item.ServiceType.FullName} {item.ImplementationType?.FullName ?? (item.ImplementationFactory?.Target?.GetType().GetProperty("Implementation")?.GetValue(item.ImplementationFactory.Target) as Type)?.FullName ?? item.ImplementationFactory?.Method.ReturnType.FullName}"));
    }
}
