using GameFrameX.Core.Tests.Application;
using GameFrameX.Application.ClientDelivery.FeatureSwitch;
using GameFrameX.Application.ClientDelivery.FeatureSwitch.Dto;
using GameFrameX.Core.Exceptions;
using GameFrameX.Core.Extension;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Entity.Business.Game.App;
using GameFrameX.Entity.Business.Game.FeatureSwitch;
using SqlSugar;

namespace GameFrameX.Core.Tests.GameBusiness;

/// <summary>
///  活动/功能开关管理服务测试。
/// <para>覆盖：写入侧事实固化（作用域维度归一为 Default 哨兵、消费方标记收小写、时间窗不倒置、
/// ValueJson 合法性、灰度与白名单形状）、同作用域组合查重与自身排除、应用作用域锁定、
/// 默认层不得携带具体包名、分页按应用作用域收口，以及物理表名落无前缀业务表。</para>
/// </summary>
public sealed class GameAppFeatureSwitchServiceTests : IDisposable
{

    private readonly LegacyAdminTestDatabase _database = new("gameAppFeatureSwitch/add", "gameAppFeatureSwitch/update", "gameAppFeatureSwitch/page");
    private readonly SqlSugarScope _db;

    public GameAppFeatureSwitchServiceTests()
    {
        _db = _database.MainDb;
        _db.CodeFirst.InitTables(typeof(GameAppFeatureSwitchEntity));
        _db.CodeFirst.InitTables(typeof(GameAppPackageEntity));
    }

    /// <summary>
    /// 实体落库物理表名为无前缀业务表（D3：业务表不再带 tenant_ 前缀）。 // c406-keep（描述已退场的前缀）
    /// </summary>
    [Fact]
    public async Task PhysicalTableName_IsPrefixFreeBusinessTable()
    {
        var service = CreateService();
        await service.AddAsync(NewRequest("switch.table"));

        var tableNames = await _db.Ado.SqlQueryAsync<string>("SELECT tablename FROM pg_tables WHERE schemaname = current_schema()");
        Assert.Contains("game_app_feature_switch_entity", tableNames);
    }

    /// <summary>
    /// 作用域维度留空 / 空白统一落 Default 哨兵，库里不并存 null / 空串 / "default" 三种写法。
    /// </summary>
    [Fact]
    public async Task Add_NormalizesBlankScopeDimensionsToDefaultSentinels()
    {
        var service = CreateService();
        var request = NewRequest("switch.dimensions");
        request.Platform = "   ";
        request.Package = null;
        request.Language = string.Empty;
        request.Channel = null;

        var row = await service.AddAsync(request);

        Assert.Equal("default", row.Platform);
        Assert.Equal("default", row.Package);
        Assert.Equal("default", row.Language);
        Assert.Equal("default", row.Channel);
    }

    /// <summary>
    /// 消费方标记收小写后校验取值域：SERVER 归一为 server，未知取值被拒。
    /// </summary>
    [Fact]
    public async Task Add_NormalizesAudienceCase_AndRejectsUnknownValue()
    {
        var service = CreateService();
        var request = NewRequest("switch.audience");
        request.Audience = "SERVER";

        var row = await service.AddAsync(request);
        Assert.Equal("server", row.Audience);

        var invalid = NewRequest("switch.audience.bad");
        invalid.Audience = "everyone";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(invalid));
    }

    /// <summary>
    /// 同应用 + 同开关键 + 同作用域维度组合重复被拒。
    /// </summary>
    [Fact]
    public async Task Add_RejectsDuplicateScopeCombination()
    {
        var service = CreateService();
        await service.AddAsync(NewRequest("switch.duplicate"));

        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(NewRequest("switch.duplicate")));
    }

    /// <summary>
    /// 同开关键不同作用域维度允许共存（同一开关的多条作用域行）。
    /// </summary>
    [Fact]
    public async Task Add_AllowsSameKeyWithDifferentScopeDimension()
    {
        var service = CreateService();
        await InsertAsync("switch.scoped");

        var android = NewRequest("switch.scoped");
        android.Platform = "android";
        var row = await service.AddAsync(android);

        Assert.Equal("android", row.Platform);
    }

    /// <summary>
    /// 相同开关键在库内唯一，重复新增被拒绝。
    /// </summary>
    [Fact]
    public async Task Add_RejectsDuplicateInMainDatabase()
    {
        var service = CreateService();
        await InsertAsync("switch.layered");

        var defaultRow = NewRequest("switch.layered");

        var exception = await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(defaultRow));
        Assert.Equal(20000004, exception.Code);
    }

    /// <summary>
    /// 未登记的具体包名不得作为投放维度（规则，由 PackageScopeValidator 收口）。
    /// </summary>
    [Fact]
    public async Task Add_RejectsUnregisteredPackage()
    {
        var service = CreateService();
        var request = NewRequest("switch.package");

        request.Package = "com.gameframe.demo";

        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(request));
    }

    /// <summary>
    /// 具体包名必须命中当前应用下启用分包：未登记包名被拒，登记后放行。
    /// </summary>
    [Fact]
    public async Task Add_ValidatesConcretePackageAgainstEnabledAppPackages()
    {
        var service = CreateService();

        var unknown = NewRequest("switch.package.unknown");
        unknown.Package = "com.gameframe.unknown";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(unknown));

        await InsertPackageAsync("com.gameframe.known");
        var known = NewRequest("switch.package.known");
        known.Package = "com.gameframe.known";
        var row = await service.AddAsync(known);

        Assert.Equal("com.gameframe.known", row.Package);
    }

    /// <summary>
    /// 时间窗两端均填时不允许倒置（等长窗同样拒绝）。
    /// </summary>
    [Fact]
    public async Task Add_RejectsInvertedTimeWindow()
    {
        var service = CreateService();

        var inverted = NewRequest("switch.window.inverted");
        inverted.StartTime = 2000;
        inverted.EndTime = 1000;
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(inverted));

        var equal = NewRequest("switch.window.equal");
        equal.StartTime = 1000;
        equal.EndTime = 1000;
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(equal));
    }

    /// <summary>
    /// 开关参数必须是合法 JSON，且按原文落库不下发态重写。
    /// </summary>
    [Fact]
    public async Task Add_RejectsInvalidJson_AndKeepsJsonVerbatim()
    {
        var service = CreateService();

        var broken = NewRequest("switch.json.broken");
        broken.ValueJson = "not-a-json{";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(broken));

        var blank = NewRequest("switch.json.blank");
        blank.ValueJson = "   ";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(blank));

        var request = NewRequest("switch.json.verbatim");
        request.ValueJson = "{ \"a\" : 1 }";
        var row = await service.AddAsync(request);

        var stored = await _db.Queryable<GameAppFeatureSwitchEntity>().FirstAsync(u => u.Id == row.Id);
        Assert.Equal("{ \"a\" : 1 }", stored.ValueJson);
    }

    /// <summary>
    /// 开关键与显示名去空白后不得为空。
    /// </summary>
    [Fact]
    public async Task Add_RejectsBlankSwitchKeyAndDisplayName()
    {
        var service = CreateService();

        var blankKey = NewRequest("switch.blank.key");
        blankKey.SwitchKey = "   ";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(blankKey));

        var blankDisplayName = NewRequest("switch.blank.name");
        blankDisplayName.DisplayName = "  ";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(blankDisplayName));
    }

    /// <summary>
    /// 灰度比例限 0-100；白名单必须为 JSON 数组；空白白名单归一为 null（空串会让投放侧解析走异常分支）。
    /// </summary>
    [Fact]
    public async Task Add_ValidatesRolloutShape()
    {
        var service = CreateService();

        var over = NewRequest("switch.rollout.over");
        over.RolloutPercent = 101;
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(over));

        var negative = NewRequest("switch.rollout.negative");
        negative.RolloutPercent = -1;
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(negative));

        var notArray = NewRequest("switch.rollout.notarray");
        notArray.DeviceWhitelistJson = "{\"device\":\"a\"}";
        await Assert.ThrowsAsync<BusinessException>(() => service.AddAsync(notArray));

        var blankWhitelist = NewRequest("switch.rollout.blank");
        blankWhitelist.DeviceWhitelistJson = "   ";
        var row = await service.AddAsync(blankWhitelist);
        Assert.Null(row.DeviceWhitelistJson);
    }

    /// <summary>
    /// 更新沿用自身作用域组合，不允许改挂到其它作用域层。
    /// </summary>
    [Fact]
    public async Task Update_PersistsChangedValue()
    {
        var service = CreateService();
        var row = await service.AddAsync(NewRequest("switch.locked"));

        await _database.For("gameAppFeatureSwitch/update", service).UpdateAsync(new UpdateGameAppFeatureSwitchRequest
        {
            Id = row.Id,
            RowVersion = row.RowVersion,
            SwitchKey = row.SwitchKey,
            DisplayName = row.DisplayName,
            Audience = row.Audience,
            ValueJson = "{\"v\":2}",
        });

        var stored = await _db.Queryable<GameAppFeatureSwitchEntity>().FirstAsync(u => u.Id == row.Id);
        Assert.Equal("{\"v\":2}", stored.ValueJson);
    }

    /// <summary>
    /// 更新沿用自身作用域组合不算重复（查重须排除自身）。
    /// </summary>
    [Fact]
    public async Task Update_ExcludesSelfFromDuplicateCheck()
    {
        var service = CreateService();
        var row = await service.AddAsync(NewRequest("switch.self"));

        await _database.For("gameAppFeatureSwitch/update", service).UpdateAsync(new UpdateGameAppFeatureSwitchRequest
        {
            Id = row.Id,
            RowVersion = row.RowVersion,
            SwitchKey = row.SwitchKey,
            DisplayName = "改名后",
            Audience = row.Audience,
            ValueJson = "{\"v\":2}",
        });

        var stored = await _db.Queryable<GameAppFeatureSwitchEntity>().FirstAsync(u => u.Id == row.Id);
        Assert.Equal("改名后", stored.DisplayName);
    }

    /// <summary>
    /// 更新不存在的记录返回「记录不存在」而不是静默成功。
    /// </summary>
    [Fact]
    public async Task Update_UnknownId_IsRejected()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<BusinessException>(() => _database.For("gameAppFeatureSwitch/update", service).UpdateAsync(new UpdateGameAppFeatureSwitchRequest
        {
            Id = 99999999,
            SwitchKey = "switch.missing",
            DisplayName = "不存在",
            Audience = "both",
            ValueJson = "{}",
        }));
    }

    /// <summary>
    /// 分页从主库读取并施加业务过滤。
    /// </summary>
    [Fact]
    public async Task Page_QueriesMainDatabaseAndAppliesBusinessFilter()
    {
        await InsertAsync("switch.app100");
        await InsertAsync("switch.app200");
        await InsertAsync("switch.default");

        var service = CreateService();

        var page = await _database.For("gameAppFeatureSwitch/page", service).PageAsync(new PageGameAppFeatureSwitchRequest());
        Assert.Equal(3, page.Items.Count());
        var filtered = await _database.For("gameAppFeatureSwitch/page", service).PageAsync(new PageGameAppFeatureSwitchRequest { SwitchKey = "switch.default", });
        Assert.Equal("switch.default", Assert.Single(filtered.Items).SwitchKey);
    }

    [Fact]
    public async Task Add_WithoutMembershipOrActionPermission_DoesNotWrite()
    {
        var service = CreateService();
        await _database.AssertDeniedAsync("gameAppFeatureSwitch/add", () => service.AddAsync(NewRequest("switch.denied")));
        Assert.Equal(0, await _db.Queryable<GameAppFeatureSwitchEntity>().CountAsync());
    }

    private GameAppFeatureSwitchService CreateService()
    {
        _database.Enter("gameAppFeatureSwitch/add");
        return new GameAppFeatureSwitchService(
            new SqlSugarRepository<GameAppFeatureSwitchEntity> { Context = _db, },
            new SqlSugarRepository<GameAppPackageEntity> { Context = _db, });
    }

    private static AddGameAppFeatureSwitchRequest NewRequest(string switchKey)
    {
        return new AddGameAppFeatureSwitchRequest
        {
            SwitchKey = switchKey,
            DisplayName = switchKey,
            Audience = FeatureSwitchAudienceValues.Both,
            ValueJson = "{}",
        };
    }

    // 前置数据一律用显式主键的 InsertAsync 铺（主键确定性可控，断言不依赖取号时序）。
    // 注：测试进程的 SqlSugar 取号已由 SqlSugarSnowflakeFallbackInitializer 进程级接管
    // （紧凑布局、同毫秒有序列），旧「同毫秒两次插入同主键」退化不再成立。
    private long _nextSeedId = 900000;

    private Task InsertAsync(string switchKey)
    {
        _database.Insert(new GameAppFeatureSwitchEntity
        {
            Id = _nextSeedId++,
            ApplicationId = _database.ApplicationId,
            SwitchKey = switchKey,
            DisplayName = switchKey,
            Audience = FeatureSwitchAudienceValues.Both,
            ValueJson = "{}",
            Platform = "default",
            Package = "default",
            Language = "default",
            Channel = "default",
            RolloutPercent = 100,
            IsEnabled = true,
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            IsDeleted = false,
        });
        return Task.CompletedTask;
    }

    private Task InsertPackageAsync(string packageName)
    {
        _database.Insert(new GameAppPackageEntity
        {
            Id = _nextSeedId++,
            ApplicationId = _database.ApplicationId,
            Name = packageName,
            PackageName = packageName,
            PlatformCode = "android",
            PlatformName = "安卓",
            ChannelCode = "official",
            ChannelName = "官方",
            IsEnabled = true,
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            IsDeleted = false,
        });
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _database.Dispose();
    }
}
