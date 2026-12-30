using GameFrameX.Core.Export;
using System.ComponentModel;
using GameFrameX.Application.ClientDelivery.AdvertisementReward.Dto;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim() 实际安全
namespace GameFrameX.Application.ClientDelivery.AdvertisementReward;

/// <summary>
/// 广告奖励发放账本 Admin 查询服务（事实源的管理面跟进，MENU-P2-03 欠账清理）。
/// <para>只读：PageAsync（继承基类）/ GetAsync 详情（继承基类）/ ExportAsync 导出当前过滤列表（上限 1000 行，生成 Excel 文件）。</para>
/// <para>禁止直接新增或修改事实数据；管理端也禁止删除。</para>
/// <para>高风险动作 RetryAsync / MarkProcessedAsync 涉及 幂等状态机（同 IdempotencyKey 复用账本行从 Failed 翻回），
/// 留待单独 change 落地；前端对应按钮已由 gameAdRewardEntity:retry / :markProcessed 权限码门控，未种码即隐藏。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameAdvertisementRewardService
    : GenericReadOnlyService<Entity.Business.Game.GameAdvertisementRewardEntity,
        GameAdvertisementRewardResponse, PageGameAdvertisementRewardEntityRequest>
{
    private static readonly HashSet<string> ExportFields = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(GameAdvertisementRewardResponse.Provider),
        nameof(GameAdvertisementRewardResponse.TransactionId),
        nameof(GameAdvertisementRewardResponse.AdvertisementUnit),
        nameof(GameAdvertisementRewardResponse.Status),
        nameof(GameAdvertisementRewardResponse.RewardItem),
        nameof(GameAdvertisementRewardResponse.RewardAmount),
        nameof(GameAdvertisementRewardResponse.RoleId),
        nameof(GameAdvertisementRewardResponse.UserId),
        nameof(GameAdvertisementRewardResponse.AreaId),
        nameof(GameAdvertisementRewardResponse.IdempotencyKey),
        nameof(GameAdvertisementRewardResponse.FailureReason),
        nameof(GameAdvertisementRewardResponse.CreatedTime),
    };

    public GameAdvertisementRewardService(
        SqlSugarRepository<Entity.Business.Game.GameAdvertisementRewardEntity> repository)
        : base(repository)
    {
    }

    /// <summary>
    /// 账本分页查询过滤。
    /// </summary>
    protected override ISugarQueryable<GameAdvertisementRewardResponse> BuildPageQuery(PageGameAdvertisementRewardEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Provider), u => u.Provider == input.Provider)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.TransactionId), u => u.TransactionId == input.TransactionId)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.RoleId), u => u.RoleId == input.RoleId)
                         .WhereIF(input.UserId.HasValue, u => u.UserId == input.UserId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.AdvertisementUnit), u => u.AdvertisementUnit.Contains(input.AdvertisementUnit.Trim()))
                         .WhereIF(input.Status.HasValue, u => u.Status == input.Status.Value)
                         .WhereIF(input.AreaId.HasValue, u => u.AreaId == input.AreaId.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.SearchKey),
                                  u => u.TransactionId.Contains(input.SearchKey.Trim()) || u.RoleId.Contains(input.SearchKey.Trim()))
                         .WhereIF(input.CreateTimeRange != null && input.CreateTimeRange.Count == 2 && input.CreateTimeRange[0] < input.CreateTimeRange[1],
                                  u => u.CreatedTime >= input.CreateTimeRange[0]
                                       && u.CreatedTime <= input.CreateTimeRange[1])
                         .Select<GameAdvertisementRewardResponse>();
    }

    /// <summary>
    /// 导出当前过滤条件下的账本列表（上限 1000 行；生成 Excel 文件）。
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost(CrudActionRoutes.Export)]
    [ApiDescriptionSettings(Name = "Export")]
    [DisplayName("导出广告奖励账本")]
    [NonUnify]
    public async Task<IActionResult> ExportAsync(DataExportRequest<PageGameAdvertisementRewardEntityRequest> input)
    {
        EnsureInputNotNull(input);
        var columns = input.Columns.Where(column => column != null && ExportFields.Contains(column.Field)).ToList();
        return await ExportCoreAsync(input.Query, columns, input.Range, "广告奖励发放账本", maximumRows: 1000);
    }
}
#pragma warning restore CS8602, CS8604, CS8629
