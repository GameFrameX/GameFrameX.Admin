using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;
using GameFrameX.Application.Platform.Job;
using GameFrameX.Core.DependencyInjection;
using GameFrameX.Core.Utility;
using GameFrameX.ObjectStorage.Local;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Web.Api.DependencyInjection;

public static class ProjectDependencyInjectionSetup
{
    public static IServiceCollection AddProjectDependencyInjection(this IServiceCollection services)
    {
        services.AddMarkedServices(
            typeof(AdminScheduleSetup).Assembly,
            typeof(ProjectTypeCatalog).Assembly,
            typeof(CommonUtility).Assembly,
            typeof(LocalObjectStorageAdapter).Assembly);
        services.AddAdminJobCluster();
        services.AddOrderFulfillment();
        return services;
    }
}
