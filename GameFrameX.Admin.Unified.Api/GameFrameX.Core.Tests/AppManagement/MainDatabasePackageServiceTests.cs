using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.ClientDelivery.GameAppPackage;
using GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Entity.Business.Game.App;

namespace GameFrameX.Core.Tests.AppManagement;

public sealed class MainDatabasePackageServiceTests
{
    [Fact]
    public async Task Create_DefaultAndInheritance_UseMainDatabaseRules()
    {
        using (var database = new ClientApiTestDb())
        {
            using (var authorization = database.AuthorizeAdmin("api/gameAppPackage/add", "api/gameAppPackage/list", "api/gameAppPackage/select"))
            {
                var service = CreateService(database);
                var first = await authorization.For("api/gameAppPackage/add", service).AddAsync(Input("first", true));
                var second = await authorization.For("api/gameAppPackage/add", service).AddAsync(Input("second", true));
                Assert.False((await database.MainDb.Queryable<GameAppPackageEntity>().InSingleAsync(first.Id)).IsDefault);
                Assert.True((await database.MainDb.Queryable<GameAppPackageEntity>().InSingleAsync(second.Id)).IsDefault);
                var childInput = Input("child");
                childInput.ParentPackageId = first.Id;
                var child = await authorization.For("api/gameAppPackage/add", service).AddAsync(childInput);
                Assert.Equal(PackageKindEnum.Derived, child.PackageKind);
                var invalid = Input("grandchild");
                invalid.ParentPackageId = child.Id;
                await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/gameAppPackage/add", service).AddAsync(invalid));
                await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/gameAppPackage/add", service).AddAsync(Input("first")));
                Assert.Equal(3, (await authorization.For("api/gameAppPackage/list", service).ListAsync()).Count);
                Assert.Single(await authorization.For("api/gameAppPackage/select", service).SelectAsync(new BaseSelectPageRequest { SearchKey = "child" }));
            }
        }
    }

    [Fact]
    public async Task Create_RejectsMissingPlatformAndChannel()
    {
        using (var database = new ClientApiTestDb())
        {
            using (var authorization = database.AuthorizeAdmin("api/gameAppPackage/add", "api/gameAppPackage/list", "api/gameAppPackage/select"))
            {
                var service = CreateService(database);
                var missingPlatform = Input("missing-platform");
                missingPlatform.PlatformCode = "missing";
                await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/gameAppPackage/add", service).AddAsync(missingPlatform));
                var missingChannel = Input("missing-channel");
                missingChannel.ChannelId = 999;
                await Assert.ThrowsAsync<BusinessException>(() => authorization.For("api/gameAppPackage/add", service).AddAsync(missingChannel));
            }
        }
    }

    private static AddGameAppPackageRequest Input(string name, bool isDefault = false)
    {
        return new AddGameAppPackageRequest
        {
            Name = name, PackageName = name, PlatformCode = "android", ChannelId = 10,
            PackageVersion = "1.0.0", Remark = "test", IsDefault = isDefault
        };
    }

    private static GameAppPackageService CreateService(ClientApiTestDb database)
    {
        database.InitBusinessTables(typeof(GameAppPackageEntity), typeof(GlobalPlatformEntity),
            typeof(GlobalChannelDefinitionEntity), typeof(ChannelDefinitionEntity));
        database.MainDb.Insertable(new GlobalPlatformEntity
        {
            Id = 1, Name = "android", Description = "Android", IsEnabled = true, IsDeleted = false
        }).ExecuteCommand();
        database.MainDb.Insertable(new GlobalChannelDefinitionEntity
        {
            Id = 10, Name = "official", Description = "Official", Scope = ChannelScopeEnum.System,
            IsEnabled = true, IsDeleted = false
        }).ExecuteCommand();
        return new GameAppPackageService(
            new SqlSugarRepository<GameAppPackageEntity> { Context = database.MainDb },
            new SqlSugarRepository<GlobalPlatformEntity> { Context = database.MainDb },
            new SqlSugarRepository<GlobalChannelDefinitionEntity> { Context = database.MainDb },
            new SqlSugarRepository<ChannelDefinitionEntity> { Context = database.MainDb });
    }
}