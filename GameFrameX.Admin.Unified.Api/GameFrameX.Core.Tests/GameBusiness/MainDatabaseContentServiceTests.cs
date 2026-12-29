using GameFrameX.Application.NoticeCenter.GameAnnouncement;
using GameFrameX.Application.NoticeCenter.GameBannerAnnouncement;
using GameFrameX.Application.NoticeCenter.GameBannerAnnouncement.Dto;
using GameFrameX.Application.NoticeCenter.GameAnnouncement.Dto;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory;
using GameFrameX.Application.NoticeCenter.GameMailTemplateCategory.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Announcement;

namespace GameFrameX.Core.Tests.GameBusiness;

public sealed class MainDatabaseContentServiceTests
{
    [Fact]
    public async Task Announcement_CreateNormalizeAndFilter_WithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameAnnouncement/add", "gameAnnouncement/page", "gameAnnouncement/update"))
        {
            database.InitBusinessTables(typeof(GameAnnouncementEntity));
            var service = new GameAnnouncementService(new SqlSugarRepository<GameAnnouncementEntity>
            {
                Context = database.MainDb,
            }, null!);
            var created = await database.CallAsync("gameAnnouncement/add", () => service.AddAsync(new AddGameAnnouncementEntityRequest
            {
                Title = "notice", Content = "content", Language = "  ",
                TitleLocalizationKey = " title.key ", ContentLocalizationKey = " content.key ",
            }));
            var entity = await database.Repository<GameAnnouncementEntity>().GetByIdAsync(created.Id);
            Assert.Equal("default", entity.Language);
            Assert.Equal("title.key", entity.TitleLocalizationKey);
            Assert.Equal("content.key", entity.ContentLocalizationKey);
            await database.AssertDeniedAsync("gameAnnouncement/page", () => service.PageAsync(new PageGameAnnouncementEntityRequest { Title = "notice" }));
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameAnnouncement/page", () => service.PageAsync(new PageGameAnnouncementEntityRequest
            {
                Language = "default", Title = "notice",
            }))).Items).Id);
            Assert.Empty((await database.CallAsync("gameAnnouncement/page", () => service.PageAsync(new PageGameAnnouncementEntityRequest { Language = "en" }))).Items);
            // 日期范围过滤落在实体列上，与投影 DTO 的列名映射无关
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameAnnouncement/page", () => service.PageAsync(new PageGameAnnouncementEntityRequest
            {
                StartTimeRange = new List<long?> { entity.StartTime - 1, entity.StartTime + 1 },
            }))).Items).Id);
            Assert.Empty((await database.CallAsync("gameAnnouncement/page", () => service.PageAsync(new PageGameAnnouncementEntityRequest
            {
                StartTimeRange = new List<long?> { entity.StartTime + 1, entity.StartTime + 2 },
            }))).Items);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameAnnouncement/update", () => service.UpdateAsync(new UpdateGameAnnouncementEntityRequest
            {
                Id = created.Id + 1, Title = "missing", Content = "content",
            })));
        }
    }

    [Fact]
    public async Task BannerAnnouncement_FiltersByDateRangeOnEntityColumns()
    {
        using (var database = new LegacyAdminTestDatabase("gameBannerAnnouncement/page"))
        {
            database.InitBusinessTables(typeof(GameBannerAnnouncementEntity));
            database.Insert(new GameBannerAnnouncementEntity { ApplicationId = database.ApplicationId, Content = "early", ContentLocalizationKey = string.Empty, StartTime = 100, EndTime = 1000 });
            database.Insert(new GameBannerAnnouncementEntity { ApplicationId = database.ApplicationId, Content = "late", ContentLocalizationKey = string.Empty, StartTime = 200, EndTime = 2000 });
            var service = new GameBannerAnnouncementService(new SqlSugarRepository<GameBannerAnnouncementEntity> { Context = database.MainDb });

            var byStart = await database.CallAsync("gameBannerAnnouncement/page", () => service.PageAsync(new PageGameBannerAnnouncementEntityRequest { StartTimeRange = new List<long?> { 150, 250 } }));
            Assert.Equal("late", Assert.Single(byStart.Items).Content);
            var byEnd = await database.CallAsync("gameBannerAnnouncement/page", () => service.PageAsync(new PageGameBannerAnnouncementEntityRequest { EndTimeRange = new List<long?> { 1500, 2500 } }));
            Assert.Equal("late", Assert.Single(byEnd.Items).Content);
            var all = await database.CallAsync("gameBannerAnnouncement/page", () => service.PageAsync(new PageGameBannerAnnouncementEntityRequest()));
            Assert.Equal(2, all.Total);
            // 默认按创建时间降序：后插入的 late 在前
            Assert.Equal(new[] { "late", "early" }, all.Items.Select(item => item.Content).ToArray());
        }
    }

    [Fact]
    public async Task MailTemplateCategory_CreateFilterAndMissingUpdateGuard_WithAuthorizedApplication()
    {
        using (var database = new LegacyAdminTestDatabase("gameMailTemplateCategory/add", "gameMailTemplateCategory/page", "gameMailTemplateCategory/update"))
        {
            database.InitBusinessTables(typeof(GameMailTemplateCategoryEntity));
            var service = new GameMailTemplateCategoryService(new SqlSugarRepository<GameMailTemplateCategoryEntity>
            {
                Context = database.MainDb,
            });
            await database.AssertDeniedAsync("gameMailTemplateCategory/add", () => service.AddAsync(new AddGameMailTemplateCategoryEntityRequest
            {
                Name = "operations", Description = "mail", Icon = "mail", IsEnabled = true,
            }));
            var created = await database.CallAsync("gameMailTemplateCategory/add", () => service.AddAsync(new AddGameMailTemplateCategoryEntityRequest
            {
                Name = "operations", Description = "mail", Icon = "mail", IsEnabled = true,
            }));
            Assert.Equal(created.Id, Assert.Single((await database.CallAsync("gameMailTemplateCategory/page", () => service.PageAsync(new PageGameMailTemplateCategoryEntityRequest
            {
                Name = "operations", IsEnabled = true,
            }))).Items).Id);
            Assert.Empty((await database.CallAsync("gameMailTemplateCategory/page", () => service.PageAsync(new PageGameMailTemplateCategoryEntityRequest { Name = "missing" }))).Items);
            await Assert.ThrowsAsync<BusinessException>(() => database.CallAsync("gameMailTemplateCategory/update", () => service.UpdateAsync(new UpdateGameMailTemplateCategoryEntityRequest
            {
                Id = created.Id + 1, Name = "missing", Description = "mail", Icon = "mail",
            })));
        }
    }
}
