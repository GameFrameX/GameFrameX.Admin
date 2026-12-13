using GameFrameX.Core.Service.Application;
using System.ComponentModel;
using GameFrameX.Application.ClientDelivery.AdvertisementReward.Dto;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim() 实际安全
namespace GameFrameX.Application.ClientDelivery.AdvertisementReward;

/// <summary>
/// 广告奖励发放账本 Admin 查询服务（事实源的管理面跟进，MENU-P2-03 欠账清理）。
/// <para>只读：PageAsync（继承基类）/ GetAsync 详情（继承基类）/ ExportAsync 导出当前过滤列表（上限 1000 行，文件化由前端处理）。</para>
/// <para>禁止直接新增或修改事实数据；管理端也禁止删除。</para>
/// <para>高风险动作 RetryAsync / MarkProcessedAsync 涉及 幂等状态机（同 IdempotencyKey 复用账本行从 Failed 翻回），
/// 留待单独 change 落地；前端对应按钮已由 gameAdRewardEntity:retry / :markProcessed 权限码门控，未种码即隐藏。</para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameAdvertisementRewardService
    : GenericCrudService<Entity.Business.Game.GameAdvertisementRewardEntity,
        AddGameAdvertisementRewardEntityRequest, UpdateGameAdvertisementRewardEntityRequest,
        GameAdvertisementRewardResponse, PageGameAdvertisementRewardEntityRequest>
{
    public GameAdvertisementRewardService(
        SqlSugarRepository<Entity.Business.Game.GameAdvertisementRewardEntity> repository)
        : base(repository)
    {
    }

    /// <summary>
    /// 账本由广告服务端回调链路产生（Client.Api GameAdvertisementRewardService），禁止管理后台直接创建。
    /// </summary>
    protected override async Task OnAddingAsync(AddGameAdvertisementRewardEntityRequest input)
    {
        await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAdvertisementReward/add");
        throw BusinessError.Oh(GameFrameX.Core.Enum.Errors.AuthErrorCode.Unauthorized).StatusCode(403);
    }

    /// <summary>
    /// 账本为事实数据，禁止管理后台修改。
    /// </summary>
    protected override async Task OnUpdatingAsync(UpdateGameAdvertisementRewardEntityRequest input)
    {
        await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameAdvertisementReward/update");
        throw BusinessError.Oh(GameFrameX.Core.Enum.Errors.AuthErrorCode.Unauthorized).StatusCode(403);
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
    /// 导出当前过滤条件下的账本列表（上限 1000 行；文件化由前端处理）。
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost(CrudActionRoutes.Export)]
    [ApiDescriptionSettings(Name = "Export")]
    [DisplayName("导出广告奖励账本")]
    public async Task<List<GameAdvertisementRewardResponse>> ExportAsync(PageGameAdvertisementRewardEntityRequest input)
    {
        var applicationId = await ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameAdvertisementReward/export");
        var visible = ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId).Select(row => row.Id);
        return await BuildPageQuery(input).MergeTable().In<long>(row => row.Id, visible).Take(1000).ToListAsync();
    }

    /// <summary>事实记录由来源流程维护，管理端禁止直接写入。</summary>
    [NonAction]
    public override Task DeleteAsync(BaseDeleteRequest input) => throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
}
#pragma warning restore CS8602, CS8604, CS8629
