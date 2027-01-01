using GameFrameX.Application.SeedData.System;

namespace GameFrameX.Core.Tests.System;

[Collection("MenuSeedCatalog")]
public sealed class PublishedMenuIdentifierTests
{
    [Fact]
    public void PlayerMenuAndButtonsUsePublishedIdentifiers()
    {
        var menus = GlobalMenuSeedData.BuildData();
        var player = menus.Single(menu => menu.Key == "route:gamePlayerEntity");
        Assert.Equal(62112030362911L, player.Id);

        var identifiers = new Dictionary<string, long>
        {
            ["page"] = 6240963928562L,
            ["detail"] = 53076535291113L,
            ["add"] = 388551189727L,
            ["update"] = 51252304577647L,
            ["delete"] = 11157074069221L,
            ["sync"] = 30526558720494L,
            ["updateToSandBox"] = 62472644855781L,
            ["updateToUnSandBox"] = 13066429295757L
        };
        foreach (var (action, identifier) in identifiers)
        {
            var button = menus.Single(menu => menu.Key == "gamePlayerEntity:" + action);
            Assert.Equal(identifier, button.Id);
            Assert.Equal(player.Id, button.Pid);
        }
    }
}
