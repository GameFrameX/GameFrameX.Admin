using GameFrameX.Application.ServerCenter.GameArea;
using GameFrameX.Application.ServerCenter.GameArea.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Business.Game;
using SqlSugar;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
/// GameAreaEntityService — IsDefault / IsRecommend / IsEnabled（起归一基类列）/ Language(GameLanguage?) 过滤契约。
/// </summary>
public sealed class AdvancedQueryAreaFilterTests : IDisposable
{
    private readonly LegacyAdminTestDatabase _database = new("gameArea/page");
    private readonly SqlSugarScope _db;
    private readonly HttpClient _client = new();
    private readonly GameAreaService _service;

    public AdvancedQueryAreaFilterTests()
    {
        _db = _database.MainDb;
        _database.SeedAreaClassify(100);
        _db.CodeFirst.InitTables(typeof(GameAreaEntity));
        _service = new GameAreaService(new SqlSugarRepository<GameAreaEntity> { Context = _db },
            new SqlSugarRepository<GameAreaClassifyEntity> { Context = _db }, _client);
    }

    [Fact]
    public async Task IsEnabledFilter_MapsToIsEnableColumn()
    {
        await SeedAsync();
        // DTO 字段 IsEnabled → 实体基类列 IsEnabled（归一）。禁用过滤只返回 IsEnabled=false 的区服。
        var disabled = await QueryAsync(isEnabled: false);
        Assert.Single(disabled);
        Assert.True(disabled[0].IsEnabled == false);
    }

    [Fact]
    public async Task LanguageFilter_ReturnsOnlyMatchingLanguage()
    {
        await SeedAsync();
        var chinese = await QueryAsync(language: GameLanguage.Chinese);
        Assert.Single(chinese);
        Assert.Equal(GameLanguage.Chinese, chinese[0].Language);
    }

    [Fact]
    public async Task NoAdvancedFilter_ReturnsAll()
    {
        await SeedAsync();
        await _database.AssertDeniedAsync("gameArea/page", () => _service.PageAsync(new PageGameAreaEntityRequest()));
        var all = await QueryAsync(null, null, null, null);
        Assert.Equal(3, all.Count);
    }

    private async Task<List<GameAreaResponse>> QueryAsync(bool? isDefault = null, bool? isRecommend = null, bool? isEnabled = null, GameLanguage? language = null)
    {
        var page = await _database.CallAsync("gameArea/page", () => _service.PageAsync(new PageGameAreaEntityRequest
        {
            IsDefault = isDefault, IsRecommend = isRecommend, IsEnabled = isEnabled, Language = language
        }));
        Assert.Equal(page.Items.Count(), page.Total);
        return page.Items.ToList();
    }

    private async Task SeedAsync()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        await _db.Insertable(BuildArea(1, "a1", true, GameLanguage.Chinese, now)).ExecuteCommandAsync();
        await _db.Insertable(BuildArea(2, "a2", false, GameLanguage.ChineseSimplified, now)).ExecuteCommandAsync();
        await _db.Insertable(BuildArea(3, "a3", true, GameLanguage.Unspecified, now)).ExecuteCommandAsync();
    }

    private GameAreaEntity BuildArea(long id, string name, bool isEnable, GameLanguage language, long now)
    {
        // 区服挂在已授权应用及真实分类下，查询经过实际服务与读取 guard。
        return new GameAreaEntity
        {
            Id = id, ApplicationId = _database.ApplicationId, ClassifyId = 100, Name = name, Language = language,
            CreatedId = 1, CreatedTime = now, CreatedName = "test",
            UpdateCount = 0, UpdateTime = now, UpdatedId = 1, UpdatedName = "test",
            IsDeleted = false, IsEnabled = isEnable, DeleteTime = 0, DeletedId = 0, DeletedName = string.Empty,
            RowVersion = 0, Description = "test",
            HttpManageUrl = "", TcpSocketUrl = "", WebSocketUrl = "", ServerVersion = "",
            ServerType = "", LocalizationKey = "", AllowedPlayerProfile = "", ServerEvents = "",
            AccessControls = "", ServerContainerId = "", ServerParams = "", AppVersion = "",
            CurrentLoad = 0, CreationTime = new DateTimeOffset(new DateTime(2024, 1, 1)).ToUnixTimeSeconds(), LastMaintenanceTime = new DateTimeOffset(new DateTime(2024, 1, 1)).ToUnixTimeSeconds()
        };
    }

    public void Dispose()
    {
        _client.Dispose();
        _database.Dispose();
    }
}