using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Tests.Authorization.Fixtures;
using GameFrameX.Web.Api.Handlers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class OriginalEndpointBaselineTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreflightOnlyNeedsMvcAndReportsMissingContractSource(bool knownContract)
    {
        var type = knownContract ? typeof(RenamedSelectService) : typeof(NoContractService);
        var method = knownContract ? "SelectAsync" : "Do";
        const string route = "api/catalogtest/new";
        var descriptor = ApiEndpointCatalogSyncBehaviorTests.DescriptorFor(type, method, "POST", route);
        var descriptors = new ApiEndpointCatalogSyncBehaviorTests.FixedDescriptorProvider(new[] { descriptor });
        using var services = new ServiceCollection().AddSingleton<IActionDescriptorCollectionProvider>(descriptors).BuildServiceProvider();
        if (knownContract)
        {
            ApiEndpointCatalogSync.ValidateBeforeInitialization(services);
            return;
        }

        var error = Assert.Throws<InvalidOperationException>(() => ApiEndpointCatalogSync.ValidateBeforeInitialization(services));
        Assert.Contains(route, error.Message);
        Assert.Contains(type.FullName + "::" + method, error.Message);
    }

    [Fact]
    public void DamagedOriginalFailsBeforeClassification()
    {
        Assert.Throws<InvalidDataException>(() => OriginalEndpointBaseline.Load(new MemoryStream(new byte[] { 42 })));
        Assert.Throws<InvalidDataException>(() => OriginalEndpointBaseline.Load(null));
    }

    [Fact]
    public void OriginalActionRejectsChangedImplementationAndLostReadContract()
    {
        var baseline = OriginalEndpointBaseline.FromAssembly();
        var type = typeof(GameFrameX.Application.CommerceCenter.GameOrder.GameOrderService);
        var method = type.GetMethod("GetAsync")!;
        var input = new AuthorizationActionInput(type, method, "GET", "api/gameorder/detail");
        var description = AuthorizationContractResolver.Resolve(input);
        var flags = new AuthorizationEndpointFlags(false, false, false, false, true);
        Assert.Null(baseline.Validate(input, flags));
        Assert.Contains(description.Key, baseline.Validate(input, flags with { IsReadAction = false })!);
        var substitute = new AuthorizationActionInput(type, type.GetMethod("AddAsync")!, "GET", input.RoutePath);
        Assert.Contains(description.Key, baseline.Validate(substitute, flags)!);
    }
}
