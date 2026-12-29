using GameFrameX.Application.ClientDelivery.ChannelDefinition;
using GameFrameX.Application.ClientDelivery.ChannelDefinition.Dto;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.Tests.Application;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Business.Game.App;
using Microsoft.AspNetCore.Http;

namespace GameFrameX.Core.Tests.SqlSugar;

/// <summary>
///  / 回归测试：渠道定义管理查询不得显示软删行。
/// 根因：ChannelDefinitionManagementServiceBase.BuildPageQuery 用 .Filter(null, true) 绕过全部全局过滤器
/// （意图：管理列表显示禁用渠道 + 跨 scope 合并），连带禁用了 ISafeDeletedFilter，软删行穿透分页列表。
/// 使用专属 PostgreSQL 库、真实成员动作授权与生产过滤器验证 PageAsync/AvailableAsync；
/// 修复契约（FixPattern 同构）：Filter(null, true) 后必须手动补 u.IsDeleted == false，且禁用行仍须可见（可重新启用）。
/// </summary>
public sealed class ChannelDefinitionSoftDeleteVisibilityTests : IDisposable
{
    private readonly LegacyAdminTestDatabase _db = new("channelDefinition/available", "channelDefinition/page");

    public ChannelDefinitionSoftDeleteVisibilityTests()
    {
        _db.InitBusinessTables(typeof(ChannelDefinitionEntity), typeof(GameAppPackageEntity));
        _db.MainDb.CodeFirst.InitTables(typeof(GlobalChannelDefinitionEntity));
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public async Task PageAsync_SoftDeletedChannelExcluded_DisabledChannelStillVisible()
    {
        SeedChannel(9101, "GFX_919_ACTIVE", isEnabled: true, isDeleted: false);
        SeedChannel(9102, "GFX_919_DISABLED", isEnabled: false, isDeleted: false);
        SeedChannel(9103, "GFX_919_SOFTDELETED", isEnabled: true, isDeleted: true);

        var service = CreateService();
        await _db.AssertDeniedAsync("channelDefinition/page", () => service.PageAsync(new PageChannelDefinitionRequest()));
        var page = await _db.CallAsync("channelDefinition/page", () => service.PageAsync(new PageChannelDefinitionRequest
        {
            Page = 1,
            PageSize = 10,
        }));

        var codes = page.Items.Select(u => u.Code).ToList();
        Assert.Contains("GFX_919_ACTIVE", codes);
        // 禁用行必须仍可见：Filter(null, true) 的原意图（停用渠道可重新启用），修复不得破坏。
        Assert.Contains("GFX_919_DISABLED", codes);
        // 软删行不得出现在管理列表。
        Assert.DoesNotContain("GFX_919_SOFTDELETED", codes);
    }

    [Fact]
    public async Task AvailableAsync_SoftDeletedChannelExcluded()
    {
        SeedChannel(9111, "GFX_919_AVAILABLE", isEnabled: true, isDeleted: false);
        SeedChannel(9112, "GFX_919_SOFTDELETED", isEnabled: true, isDeleted: true);

        var service = CreateService();
        await _db.AssertDeniedAsync("channelDefinition/available", () => service.AvailableAsync(new BaseSelectPageRequest()));
        var channels = await _db.CallAsync("channelDefinition/available", () => service.AvailableAsync(new BaseSelectPageRequest()));

        var codes = channels.Select(u => u.Code).ToList();
        Assert.Contains("GFX_919_AVAILABLE", codes);
        // 已删渠道不得出现在「可用渠道」下拉（同类连带禁用，删除后仍可被分包选用即缺陷链后半段）。
        Assert.DoesNotContain("GFX_919_SOFTDELETED", codes);
    }

    [Fact]
    public async Task GlobalSoftDeleteFilter_StillHidesSoftDeletedRow()
    {
        SeedChannel(9121, "GFX_919_ACTIVE", isEnabled: true, isDeleted: false);
        SeedChannel(9122, "GFX_919_SOFTDELETED", isEnabled: true, isDeleted: true);

        // 锁定过滤器装配真实生效：不绕过过滤器时软删行被 ISafeDeletedFilter 隐藏
        // （防止「过滤器未装上导致前两个测试恒绿」假阳性）。
        var rows = await _db.MainDb.Queryable<ChannelDefinitionEntity>()
                            .Where(u => u.Code.StartsWith("GFX_919"))
                            .ToListAsync();
        var codes = rows.Select(u => u.Code).ToList();
        Assert.Contains("GFX_919_ACTIVE", codes);
        Assert.DoesNotContain("GFX_919_SOFTDELETED", codes);
    }

    private void SeedChannel(long id, string code, bool isEnabled, bool isDeleted)
    {
        _db.MainDb.Insertable(new ChannelDefinitionEntity
        {
            Id = id,
            ApplicationId = _db.ApplicationId,
            Code = code,
            Name = code.ToLowerInvariant(),
            Description = code.ToLowerInvariant(),
            Scope = ChannelScopeEnum.Business,
            PlatformCode = "all",
            IsEnabled = isEnabled,
            IsDeleted = isDeleted,
            CreatedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        }).ExecuteCommand();
    }

    private ChannelDefinitionService CreateService()
    {
        // 复刻 Admin host DI 形态：SqlSugarRepository<T> 按实体边界路由——业务表经 DbProvider 走主库
        // （生产过滤器 + 审计字段填充 AOP 已装配），全局表落主库连接。
        var currentUserContext = new CurrentUserContext(new HttpContextAccessor());

        return new ChannelDefinitionService(
            _db.Repository<ChannelDefinitionEntity>(),
            _db.Repository<GlobalChannelDefinitionEntity>(),
            _db.Repository<GameAppPackageEntity>(),
            currentUserContext);
    }
}
