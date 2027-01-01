using System.Text.Json;
using System.Text.Json.Nodes;
using GameFrameX.Client.Api.GameAnnouncement;
using GameFrameX.Client.Api.GameAnnouncement.Dto;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.ClientApi;

public sealed class GameAnnouncementWireContractTests
{
    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Announcement_PostgresProjection_PreservesPublishedJsonWithoutApplicationId(bool populated)
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var database, out var reason), reason);
        using (var postgres = database!)
        {
            using (var db = new SqlSugarClient(postgres.BuildDbConfig("main", false)))
            {
                SqlSugarCache.Configure(new FakeCache());
                db.CodeFirst.InitTables(typeof(GameAnnouncementEntity), typeof(ApplicationEntity), typeof(GameAreaEntity));
                ReadServiceTestAuthorization.Insert(db, new ApplicationEntity { Id = 915001, Code = "wire", Name = "wire", IsEnabled = true, IsDeleted = false });
                ReadServiceTestAuthorization.Insert(db, new GameAreaEntity { Id = 915201, ApplicationId = 915001, IsEnabled = true, IsDeleted = false });
                var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var entity = new GameAnnouncementEntity
                {
                    Id = 915101,
                    ApplicationId = 915001,
                    AreaId = 915201,
                    StartTime = now - 60,
                    EndTime = now + 3600,
                    IsActive = true
                };
                if (populated)
                {
                    entity.Language = "zh-CN";
                    entity.Title = "公告标题";
                    entity.TitleLocalizationKey = "announcement.title";
                    entity.Content = "公告内容";
                    entity.ContentLocalizationKey = "announcement.content";
                    entity.Priority = 7;
                    entity.CreatedId = 915301;
                    entity.CreatedTime = now - 120;
                    entity.CreatedName = "创建人";
                    entity.UpdateCount = 3;
                    entity.UpdateTime = now - 30;
                    entity.UpdatedId = 915302;
                    entity.UpdatedName = "更新人";
                    entity.DeleteTime = 0;
                    entity.DeletedId = 0;
                    entity.DeletedName = "";
                    entity.RowVersion = 9;
                    entity.IsEnabled = true;
                }

                db.Insertable(entity).ExecuteCommand();
                var stored = db.Queryable<GameAnnouncementEntity>().Single(row => row.Id == entity.Id);
                var controller = new GameAnnouncementServiceController(new SqlSugarRepository<GameAnnouncementEntity>(db));
                var context = new DefaultHttpContext();
                context.Request.Path = "/api/GameAnnouncementService/ListByAreaId";
                ClientIdentityTestContext.ApplyCredential(db, context, entity.ApplicationId);
                controller.ControllerContext = new ControllerContext { HttpContext = context };
                var result = await controller.ListByAreaId(new GameAnnouncementListRequest { Id = entity.AreaId!.Value, Language = entity.Language });
                var response = Assert.Single(result.Data!);

                var services = new ServiceCollection();
                services.AddLogging();
                services.AddHostControllers();
                using (var provider = services.BuildServiceProvider())
                {
                    var options = provider.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                    var expected = JsonSerializer.SerializeToNode(stored, options)!.AsObject();
                    expected.Remove("ApplicationId");
                    var actual = JsonSerializer.SerializeToNode(response, options)!.AsObject();
                    Assert.False(actual.ContainsKey("ApplicationId"));
                    Assert.Equal("915101", actual["Id"]!.GetValue<string>());
                    Assert.Equal("915201", actual["AreaId"]!.GetValue<string>());
                    Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected: {expected}\nActual: {actual}");
                }
            }
        }
    }
}