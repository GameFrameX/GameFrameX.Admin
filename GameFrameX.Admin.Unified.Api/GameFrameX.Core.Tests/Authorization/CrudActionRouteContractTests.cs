using GameFrameX.Application.ClientDelivery.Device.GameAppDevice;
using GameFrameX.Application.ClientDelivery.AdvertisementCallbackConfig;
using GameFrameX.Application.ClientDelivery.ClientApiPolicy;
using GameFrameX.Application.Platform.Email;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig;
using GameFrameX.Application.ClientDelivery.ObjectStorageConfig;
using GameFrameX.Core.Service.Base;
using Microsoft.AspNetCore.Mvc.Routing;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class CrudActionRouteContractTests
{
    [Theory]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.PageAsync), nameof(CrudActionRoutes.Page), "POST")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.AddAsync), nameof(CrudActionRoutes.Add), "POST")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.UpdateAsync), nameof(CrudActionRoutes.Update), "POST")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.DetailAsync), nameof(CrudActionRoutes.Detail), "GET")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.DeleteAsync), nameof(CrudActionRoutes.Delete), "POST")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.SelectAsync), nameof(CrudActionRoutes.Select), "POST")]
    [InlineData(typeof(GameAppDeviceController), nameof(GameAppDeviceController.SelectStringAsync), nameof(CrudActionRoutes.SelectString), "POST")]
    public void CrudBaseActions_DeclareStableRouteTemplates(Type serviceType, string methodName, string routeTemplate, string httpMethod)
    {
        var method = serviceType.GetMethod(methodName);
        Assert.NotNull(method);

        var attribute = method.GetCustomAttributes(typeof(HttpMethodAttribute), true)
            .Cast<HttpMethodAttribute>()
            .Single();

        Assert.Equal(routeTemplate, Core.Api.MenuSeedRouteName.Template(serviceType, method).Split('/')[2]);
        Assert.Contains(httpMethod, attribute.HttpMethods);
    }

    [Theory]
    [InlineData(typeof(AdvertisementCallbackConfigService), true)]
    [InlineData(typeof(ClientApiPolicyService), true)]
    [InlineData(typeof(SystemEmailProviderService), true)]
    [InlineData(typeof(GamePaymentConfigService), false)]
    [InlineData(typeof(ObjectStorageConfigService), false)]
    public void SensitiveConfigurations_UseSharedResponseAndMutationPipelines(Type serviceType, bool sharedWrites)
    {
        void AssertInherited(string methodName, Type expected)
        {
            var method = serviceType.GetMethod(methodName);
            Assert.NotNull(method);
            Assert.Equal(expected, method.DeclaringType!.GetGenericTypeDefinition());
        }

        AssertInherited(nameof(ClientApiPolicyService.PageAsync), typeof(GenericReadOnlyService<,,>));
        AssertInherited(nameof(ClientApiPolicyService.GetAsync), typeof(GenericReadOnlyService<,,>));
        if (sharedWrites)
        {
            AssertInherited(nameof(ClientApiPolicyService.AddAsync), typeof(GenericCrudService<,,,,>));
            AssertInherited(nameof(ClientApiPolicyService.UpdateAsync), typeof(GenericUpdateDeleteService<,,,>));
        }
    }
}