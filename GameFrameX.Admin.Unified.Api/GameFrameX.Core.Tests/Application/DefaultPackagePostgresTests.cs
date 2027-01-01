using GameFrameX.Application.ClientDelivery.ChannelDefinition.Dto;
using GameFrameX.Application.ClientDelivery.GameAppPackage;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Global;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

public sealed class DefaultPackagePostgresTests
{
    [SkippableFact]
    public async Task BusinessChannel_OptionalDescriptionPersistsAsEmptyOnPostgres()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            var config = database.BuildDbConfig("main", false);
            SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
            config.AopEvents = new AopEvents { DataExecuting = SqlSugarAopHelper.HandleBaseAudit };
            using (var db = new SqlSugarScope(config))
            {
                const string route = "api/channelDefinition/add";
                using (var authorization = new ReadServiceTestAuthorization(db, route))
                {
                    authorization.Enter(route);
                    db.CodeFirst.InitTables<ChannelDefinitionEntity, GlobalChannelDefinitionEntity, GameAppPackageEntity>();
                    var service = new GameFrameX.Application.ClientDelivery.ChannelDefinition.ChannelDefinitionService(new SqlSugarRepository<ChannelDefinitionEntity>(db), new SqlSugarRepository<GlobalChannelDefinitionEntity>(db), new SqlSugarRepository<GameAppPackageEntity>(db),
                        new Service.User.CurrentUserContext(new Microsoft.AspNetCore.Http.HttpContextAccessor()));
                    var created = await service.AddAsync(new AddChannelDefinitionRequest { Name = "synthetic", Code = "synthetic", Description = null });
                    var channel = await db.Queryable<ChannelDefinitionEntity>().InSingleAsync(created.Id);
                    Assert.Equal(ReadServiceTestAuthorization.ApplicationId, channel.ApplicationId);
                    Assert.Equal(string.Empty, channel.Description);
                }
            }
        }
    }

    [SkippableFact]
    public async Task ConcurrentSwitchAndFailure_PreserveOneDefaultPerApplication()
    {
        Skip.IfNot(PostgresTestDatabase.TryCreate(out var pg, out var reason), reason);
        using (var database = pg!)
        {
            Cache.SqlSugarCache.Configure(new Cache.MemoryCacheService());
            using (var db = new SqlSugarClient(database.BuildDbConfig("main", false)))
            {
                using (var other = new SqlSugarClient(database.BuildDbConfig("main", false)))
                {
                    const long a = ReadServiceTestAuthorization.ApplicationId;
                    const long b = a + 100;
                    const string route = "api/gameAppPackage/setDefault";
                    using (var auth = new ReadServiceTestAuthorization(db, a, route))
                    {
                        ReadServiceTestAuthorization.Insert(db, new ApplicationEntity { Id = b, Name = "B", Code = "B" });
                        db.CodeFirst.InitTables<GameAppPackageEntity>();
                        for (var id = 1; id <= 4; id++)
                        {
                            ReadServiceTestAuthorization.Insert(db, new GameAppPackageEntity { Id = id, ApplicationId = id == 4 ? b : a, IsDefault = id is 1 or 4 });
                        }

                        MainDatabaseInitializer.InstallIntegrityConstraints(db);

                        async Task Switch(ISqlSugarClient connection, long id)
                        {
                            auth.Enter(route);
                            var service = new GameAppPackageService(new SqlSugarRepository<GameAppPackageEntity>(connection), new SqlSugarRepository<GlobalPlatformEntity>(connection), new SqlSugarRepository<GlobalChannelDefinitionEntity>(connection), new SqlSugarRepository<ChannelDefinitionEntity>(connection));
                            await service.SetDefaultAsync(new BaseIdRequest { Id = id });
                        }

                        async Task<long> Current(long app)
                        {
                            return Assert.Single(await db.Queryable<GameAppPackageEntity>()
                                .Where(row => row.ApplicationId == app && row.IsDefault && row.IsDeleted == false).Select(row => row.Id).ToListAsync());
                        }

                        for (var round = 0; round < 5; round++)
                        {
                            var left = round % 3 + 1;
                            var right = (round + 1) % 3 + 1;
                            using (var start = new Barrier(2))
                            {
                                Task Run(ISqlSugarClient connection, int id)
                                {
                                    return Task.Run(async () =>
                                    {
                                        Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(10)));
                                        await Switch(connection, id);
                                    });
                                }

                                await Task.WhenAll(Run(db, left), Run(other, right));
                                Assert.Contains(await Current(a), new long[] { left, right });
                                Assert.Equal(4, await Current(b));
                            }
                        }

                        var old = await Current(a);
                        var target = old % 3 + 1;
                        db.Ado.ExecuteCommand("CREATE FUNCTION reject_switch() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'controlled'; END $$");
                        db.Ado.ExecuteCommand($"CREATE TRIGGER reject_switch BEFORE UPDATE ON game_app_package_entity FOR EACH ROW WHEN (NEW.id = {target} AND NEW.is_default) EXECUTE FUNCTION reject_switch()");
                        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Switch(db, target));
                        Assert.Equal(old, await Current(a));
                        Assert.Equal(4, await Current(b));
                        db.Ado.ExecuteCommand("DROP TRIGGER reject_switch ON game_app_package_entity");
                        await Switch(db, target);
                        Assert.Equal(target, await Current(a));
                        Assert.Equal(4, await Current(b));
                        var collision = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Updateable<GameAppPackageEntity>()
                            .SetColumns(row => row.IsDefault == true).Where(row => row.Id == old).ExecuteCommandAsync());
                        Assert.Equal("23505", collision.SqlState);
                    }
                }
            }
        }
    }
}