using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Tests.Authorization.Evidence;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class ExecutedGuardContractTests
{
    [Theory]
    [InlineData("api/advertisementcallbackconfig/update")]
    [InlineData("api/gameappopenaccess/refresh")]
    [InlineData("api/gameuser/add")]
    [InlineData("api/gameuser/addbymail")]
    public void AwaitedWriteGuardDescribesOnlyItsOwnTargetAndVerb(string route)
    {
        var action = AdminActionDescriptorCatalog.All.Single(a => a.HttpMethod == "POST" && a.RoutePath == route);
        EndpointAuthorizationDescription Resolve(string verb, string path) => AuthorizationContractResolver.Resolve(
            new AuthorizationActionInput(action.ConcreteType, action.Method, verb, path));

        var description = Resolve("POST", route);
        Assert.Equal(AuthorizationScope.Application, description.Scope);
        Assert.False(description.IsReadAction);
        Assert.Contains(description.Sources, s => s.Source.Contains("ApplicationMutationGuard::RequireAsync"));
        Assert.Equal(AuthorizationScope.Unclassified, Resolve("GET", route).Scope);
        Assert.Equal(AuthorizationScope.Unclassified, Resolve("POST", route + "/other").Scope);
    }

    [Theory]
    [InlineData("api/channeldefinition/delete")]
    [InlineData("api/gamepenaltyappeal/add")]
    public void ConditionalAndIndirectCallsRequireTheirOwnEvidence(string route)
    {
        var action = AdminActionDescriptorCatalog.All.Single(a => a.HttpMethod == "POST" && a.RoutePath == route);
        var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(
            action.ConcreteType, action.Method, action.HttpMethod, action.RoutePath));
        Assert.DoesNotContain(description.Sources, s => s.Source.Contains("ApplicationMutationGuard::RequireAsync"));
    }
}
