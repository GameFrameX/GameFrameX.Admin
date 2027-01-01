using GameFrameX.Core.Const.MenuSeed;

namespace GameFrameX.Core.Tests.System;

public sealed class PublishedMenuIdentifierTests
{
    [Fact]
    public void PublishedMenuAndGrantIdentifiersRemainStable()
    {
        foreach (var action in new[] { "page", "detail", "add", "update", "delete", "sync", "updateToSandBox", "updateToUnSandBox" })
        {
            Assert.Equal(StableSeedId.Menu("gameRoleEntity:" + action), StableSeedId.Menu("gamePlayerEntity:" + action));
            Assert.Equal(StableSeedId.RoleMenu("sys_admin", "gameRoleEntity:" + action), StableSeedId.RoleMenu("sys_admin", "gamePlayerEntity:" + action));
        }

        Assert.Equal(StableSeedId.Menu("route:gameRoleEntity"), StableSeedId.Menu("route:gamePlayerEntity"));
    }
}