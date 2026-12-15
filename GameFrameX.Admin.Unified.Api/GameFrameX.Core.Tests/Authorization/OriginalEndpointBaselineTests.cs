using GameFrameX.Core.Authorization.Contracts;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class OriginalEndpointBaselineTests
{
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
