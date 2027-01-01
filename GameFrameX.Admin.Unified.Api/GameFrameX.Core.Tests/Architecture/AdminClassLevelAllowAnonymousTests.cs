using Microsoft.AspNetCore.Authorization;

namespace GameFrameX.Core.Tests.Architecture;

public sealed class AdminClassLevelAllowAnonymousTests
{
    [Fact]
    public void AdminApiControllers_ShouldNotHaveClassLevelAllowAnonymous()
    {
        foreach (var controller in AdminEndpointGoldenSnapshotTests.Actions.Value.Select(action => action.ControllerTypeInfo).Distinct())
        {
            Assert.False(controller.IsDefined(typeof(AllowAnonymousAttribute), true), $"{controller.FullName} 只能在动作上声明匿名访问");
        }
    }
}
