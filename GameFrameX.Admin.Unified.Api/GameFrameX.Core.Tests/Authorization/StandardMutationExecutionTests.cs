using GameFrameX.Core.Authorization.Contracts;
using GameFrameX.Core.Tests.Authorization.Evidence;

namespace GameFrameX.Core.Tests.Authorization;

public sealed class StandardMutationExecutionTests
{
    [Fact]
    public void StandardWritesDescribeTheExecutedPolicyForEachConcreteEntity()
    {
        var writes = AdminActionDescriptorCatalog.All.Select(action =>
        {
            var description = AuthorizationContractResolver.Resolve(new AuthorizationActionInput(
                action.ConcreteType, action.Method, action.HttpMethod, action.RoutePath));
            return (action, policy: description.Sources.SingleOrDefault(
                source => source.Marker == AuthorizationMarker.StandardApplicationMutation));
        }).Where(item => item.policy != null).ToList();

        Assert.Equal(109, writes.Count);
        Assert.Equal(new[] { "AddAsync", "DeleteAsync", "UpdateAsync" },
            writes.Select(item => item.action.Method.Name).Distinct().OrderBy(name => name));
        Assert.All(writes, item =>
        {
            Assert.Contains("::ExecuteMutationAsync", item.policy!.Source);
            Assert.Equal(AuthorizationDeclarationLevel.Method, item.policy.Level);
        });
    }
}
