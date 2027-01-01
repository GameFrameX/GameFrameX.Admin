using GameAreaController = GameFrameX.Client.Api.GameArea.GameAreaController;
using GameFrameX.Application.ServerCenter.GameArea;
using GameFrameX.Application.ServerCenter.GameArea.Dto;
using GameFrameX.Application.ServerCenter.GameAreaMerge.Dto;
using GameFrameX.Client.Api.GameArea;
using GameFrameX.Client.Api.GameArea.Dto;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Tests.ServerCenter.GameAreaMerge;

public sealed class GameAreaMergeRehearsalTests
{
    [Fact]
    public async Task Rehearsal_OnlineEnvelopeRoundtrip_RetiresSourcesFromClientButKeepsManagementRows()
    {
        using (var context = new GameAreaMergeTestContext())
        {
            using (var httpClient = new HttpClient())
            {
                var plan = await context.ApproveAsync();
                await context.For("execute").ExecuteAsync(new ExecuteGameAreaMergePlanRequest { Id = plan.Id, BackupConfirmed = true, BackupIdentifier = "rehearsal-backup" });
                var client = new GameAreaController(context.Repository<GameAreaEntity>(), FakeOptionsProvider.WithAreaPolicy(false));
                client.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() };
                client.Request.Path = "/api/GameArea/GetAreaList";
                ClientIdentityTestContext.ApplyCredential(context.Database, client.HttpContext, context.ApplicationId);
                var result = await client.GetAreaList(new GameAreaGetAreaListRequest());
                var areas = ClientApiResultReader.Data(ClientApiResultReader.Read(result))[0].GetProperty("GameAreaList");
                var identifiers = areas.EnumerateArray().Select(area => area.GetProperty("Id").GetInt64()).ToArray();
                Assert.Contains(101, identifiers);
                Assert.DoesNotContain(102, identifiers);
                Assert.DoesNotContain(103, identifiers);
                var management = new GameAreaService(context.Repository<GameAreaEntity>(), context.Repository<GameAreaClassifyEntity>(), httpClient);
                context.For("page", "gameArea");
                var page = await management.PageAsync(new PageGameAreaEntityRequest());
                foreach (var identifier in new long[] { 102, 103 })
                {
                    var source = Assert.Single(page.Items, area => area.Id == identifier);
                    Assert.Equal(GameServerStatus.Merged, source.ServerStatus);
                    Assert.Equal(101, source.MergedIntoServerId);
                    Assert.False(source.IsEnabled);
                }
            }
        }
    }
}