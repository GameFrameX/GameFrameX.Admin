using GameFrameX.Core.Tests.Application;
using System.Globalization;
using GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess;
using GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Tests.AppManagement;

public sealed class MainDatabaseOpenAccessServiceTests : IDisposable
{
    private readonly CultureInfo _originalCulture = CultureInfo.CurrentUICulture;

    public MainDatabaseOpenAccessServiceTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
    }

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _originalCulture;
    }

    [Fact]
    public async Task CredentialLifecycle_RequiresRealUserAndKeepsRevocationFinal()
    {
        using (var database = new ClientApiTestDb())
        {
            database.InitBusinessTables(typeof(GameAppOpenAccessEntity), typeof(UserEntity));
            var user = new UserEntity { Id = 100 };
            foreach (var property in typeof(UserEntity).GetProperties().Where(x => x.PropertyType == typeof(string) && x.CanWrite))
            {
                property.SetValue(user, "test");
            }

            database.MainDb.Insertable(user).ExecuteCommand();
            var repository = new SqlSugarRepository<GameAppOpenAccessEntity> { Context = database.MainDb };
            using (var authorization = database.AuthorizeAdmin("api/gameAppOpenAccess/add", "api/gameAppOpenAccess/page", "api/gameAppOpenAccess/revoke", "api/gameAppOpenAccess/enable"))
            {
                var service = new GameAppOpenAccessService(repository,
                    new SqlSugarRepository<UserEntity> { Context = database.MainDb });
                await Assert.ThrowsAnyAsync<Exception>(() => authorization.For("api/gameAppOpenAccess/add", service).AddAsync(new AddGameAppOpenAccessRequest
                {
                    BindUserId = 404, Scenario = "build", Purpose = "test", SubjectName = "builder", ScopesJson = "[\"package-report\"]"
                }));
                var created = await authorization.For("api/gameAppOpenAccess/add", service).AddAsync(new AddGameAppOpenAccessRequest
                {
                    BindUserId = user.Id, Scenario = "build", Purpose = "test", SubjectName = "builder", ScopesJson = "[\"package-report\"]"
                });
                Assert.False(string.IsNullOrWhiteSpace(created.AccessSecret));
                Assert.Single((await authorization.For("api/gameAppOpenAccess/page", service).PageAsync(new PageGameAppOpenAccessRequest { Scenario = "build" })).Items);
                var stored = await repository.GetFirstAsync(x => x.Id == created.Id);
                await authorization.For("api/gameAppOpenAccess/revoke", service).RevokeAsync(new GameAppOpenAccessActionRequest { Id = created.Id, RowVersion = stored.RowVersion, Reason = "retired" });
                stored = await repository.AsQueryable().ClearFilter().FirstAsync(x => x.Id == created.Id);
                Assert.False(stored.IsEnabled);
                Assert.NotNull(stored.RevokedTime);
                var error = await Assert.ThrowsAnyAsync<Exception>(() => authorization.For("api/gameAppOpenAccess/enable", service).EnableAsync(new GameAppOpenAccessActionRequest { Id = stored.Id, RowVersion = stored.RowVersion }));
                Assert.Contains("凭证已撤销，不可启用", error.Message);
            }
        }
    }
}