using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.ClientDelivery.Device.GameAppDevice;
using GameFrameX.Application.ClientDelivery.Device.GameAppDevice.Dto;
using GameFrameX.Application.ClientDelivery.Device.DeviceGroup;
using GameFrameX.Application.ClientDelivery.Device.DeviceGroup.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Entity.Business.Device;
using SqlSugar;
using GameFrameX.Core.Extension;

namespace GameFrameX.Core.Tests.GameAppDevice;

/// <summary>
/// 主库设备与分组行为测试。
/// </summary>
public sealed class GameAppDeviceScopeIsolationTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"device_scope_{Guid.NewGuid():N}.db");
    private readonly SqlSugarScope _db;

    public GameAppDeviceScopeIsolationTests()
    {
        var config = new ConnectionConfig
        {
            ConfigId = "main",
            DbType = DbType.Sqlite,
            ConnectionString = $"DataSource={_dbPath}",
        };
        SqlSugarUnifiedConfig.ConfigureBaseSettings(config);
        _db = new SqlSugarScope(new List<ConnectionConfig> { config });
        _db.Aop.DataExecuting = (oldValue, entityInfo) => SqlSugarAopHelper.HandleBaseAudit(oldValue, entityInfo);
        SqlSugarUnifiedConfig.ConfigureBaseFilters(_db);
        _authorization = new ReadServiceTestAuthorization(_db, "api/deviceGroup/add", "api/deviceGroup/detail", "api/gameAppDevice/page", "api/gameAppDevice/add");
        _db.CodeFirst.InitTables(
            typeof(GameAppDeviceEntity),
            typeof(GameAppDeviceGroupEntity),
            typeof(GameAppDeviceGroupRelationEntity));
    }

    [Fact]
    public async Task AddGroup_RejectsMissingDevice()
    {
        await SeedAsync();
        var service = new DeviceGroupService(
            Repository<GameAppDeviceGroupEntity>());

        await Assert.ThrowsAsync<BusinessException>(() => _authorization.For("api/deviceGroup/add", service).AddAsync(new AddDeviceGroupRequest
        {

            Name = "group-app100",
            DeviceIds = new List<long> { DeviceA1, 404, }
        }));
    }

    [Fact]
    public async Task AddGroup_AcceptsExistingDevices()
    {
        await SeedAsync();
        var service = new DeviceGroupService(
            Repository<GameAppDeviceGroupEntity>());

        var group = await _authorization.For("api/deviceGroup/add", service).AddAsync(new AddDeviceGroupRequest
        {

            Name = "group-app100",
            DeviceIds = new List<long> { DeviceA1, DeviceB1, },
        });

        var relations = await _db.Queryable<GameAppDeviceGroupRelationEntity>()
                                 .Where(r => r.DeviceGroupId == group.Id)
                                 .ToListAsync();
        Assert.Equal(2, relations.Count);
        var detail = await _authorization.For("api/deviceGroup/detail", service).GetDetailAsync(new GameFrameX.Core.BaseInputOutput.BaseIdRequest { Id = group.Id });
        Assert.Equal(new[] { DeviceA1, DeviceB1 }, detail.DeviceIds!.OrderBy(id => id));
    }

    [Fact]
    public async Task DevicePage_ReturnsMainDatabaseDevices()
    {
        await SeedAsync();
        var service = new GameAppDeviceService(
            Repository<GameAppDeviceEntity>());

        var page = await _authorization.For("api/gameAppDevice/page", service).PageAsync(new GameAppDeviceRequest());

        var ids = page.Items.Select(u => u.Id).OrderBy(i => i).ToArray();
        Assert.Equal(new[] { DeviceA1, DeviceA2, DeviceB1, }, ids);
    }

    [Fact]
    public async Task DeviceAdd_RejectsDuplicateIdentifier()
    {
        await SeedAsync();
        var service = new GameAppDeviceService(
            Repository<GameAppDeviceEntity>());

        await Assert.ThrowsAsync<BusinessException>(() => _authorization.For("api/gameAppDevice/add", service).AddAsync(new AddGameAppDeviceRequest
        {

            Name = "dup",
            DeviceUniqueIdentifier = "uid-a1",
        }));
    }

    [Fact]
    public async Task DeviceAdd_AcceptsUniqueIdentifier()
    {
        await SeedAsync();
        var service = new GameAppDeviceService(
            Repository<GameAppDeviceEntity>());

        var device = await _authorization.For("api/gameAppDevice/add", service).AddAsync(new AddGameAppDeviceRequest
        {
            Name = "unique-device",
            DeviceUniqueIdentifier = "uid-new",
        });

        Assert.True(await _db.Queryable<GameAppDeviceEntity>()
            .AnyAsync(u => u.Id == device.Id && u.DeviceUniqueIdentifier == "uid-new"));
    }

    private const long DeviceA1 = 1001;
    private const long DeviceA2 = 1002;
    private const long DeviceB1 = 2001;

    private SqlSugarRepository<T> Repository<T>() where T : EntityBase, new()
    {
        return new SqlSugarRepository<T> { Context = _db, };
    }

    private async Task SeedAsync()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        await _db.Insertable(new GameAppDeviceEntity
        {
            ApplicationId = ReadServiceTestAuthorization.ApplicationId,
            Id = DeviceA1,

            Name = "device-a1",
            DeviceUniqueIdentifier = "uid-a1",
            CreatedTime = now,
            IsDeleted = false,
        }).ExecuteCommandAsync();

        await _db.Insertable(new GameAppDeviceEntity
        {
            ApplicationId = ReadServiceTestAuthorization.ApplicationId,
            Id = DeviceA2,

            Name = "device-a2",
            DeviceUniqueIdentifier = "uid-a2",
            CreatedTime = now,
            IsDeleted = false,
        }).ExecuteCommandAsync();

        await _db.Insertable(new GameAppDeviceEntity
        {
            ApplicationId = ReadServiceTestAuthorization.ApplicationId,
            Id = DeviceB1,

            Name = "device-b1",
            DeviceUniqueIdentifier = "uid-b1",
            CreatedTime = now,
            IsDeleted = false,
        }).ExecuteCommandAsync();
    }

    private readonly ReadServiceTestAuthorization _authorization;

    public void Dispose()
    {
        _authorization.Dispose();
        _db.Dispose();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}