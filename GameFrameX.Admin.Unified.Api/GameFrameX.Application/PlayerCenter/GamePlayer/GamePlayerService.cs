using GameFrameX.Application.ServerCenter;
using GameFrameX.Application.PlayerCenter.GamePlayer.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.PlayerCenter.GamePlayer;

/// <summary>
/// 游戏角色服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GamePlayerService : GenericCrudSelectService<Entity.Business.Game.GamePlayerEntity, GamePlayerCreateRequest, GamePlayerUpdateRequest, GamePlayerPageResponse, GamePlayerPageRequest>
{
    private readonly HttpClient _httpClient;

    public GamePlayerService(SqlSugarRepository<Entity.Business.Game.GamePlayerEntity> repository, HttpClient httpClient) : base(repository)
    {
        _httpClient = httpClient;
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GamePlayerPageResponse> BuildPageQuery(GamePlayerPageRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(input.PlayerId > 0, u => u.Id == input.PlayerId)
                         .WhereIF(input.UserId > 0, u => u.UserId == input.UserId)
                         .WhereIF(input.AreaId > 0, u => u.AreaId == input.AreaId)
                         .WhereIF(input.IsSandbox == true, u => u.IsSandbox == true)
                         .WhereIF(input.IsSandbox == false, u => u.IsSandbox == false || u.IsSandbox == null)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .WhereIF(input.RegisterTime != null && input.RegisterTime.Count == 2 && input.RegisterTime[0] < input.RegisterTime[1],
                                  u => u.CreatedTime >= input.RegisterTime[0]
                                       && u.CreatedTime <= input.RegisterTime[1])
                         .WhereIF(input.LastLoginTime != null && input.LastLoginTime.Count == 2 && input.LastLoginTime[0] < input.LastLoginTime[1],
                                  u => u.LastLoginTime >= input.LastLoginTime[0]
                                       && u.LastLoginTime <= input.LastLoginTime[1])
                         .WhereIF(input.RechargeMin != null && input.RechargeMax != null && input.RechargeMin <= input.RechargeMax,
                                  u => u.AllRecharge >= input.RechargeMin
                                       && u.AllRecharge <= input.RechargeMax)
                         .Select<GamePlayerPageResponse>();
    }

    /// <summary>
    /// 分页查询游戏角色（含 PlayerId 回填）
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询游戏角色")]
    public override async Task<SqlSugarPagedList<GamePlayerPageResponse>> PageAsync(GamePlayerPageRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gamePlayer/page");
        var playerIds = GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Select(player => player.Id);
        var query = BuildPageQuery(input).MergeTable().In<long>(row => row.Id, playerIds);
        query = ApplyOrdering(query, input);
        var result = await query.ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in result.Items)
        {
            item.PlayerId = item.Id.ToString();
        }

        return result;
    }

    /// <summary>
    /// 更新游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost(CrudActionRoutes.Update)]
    [ApiDescriptionSettings(Name = "Update")]
    [DisplayName("更新游戏角色")]
    public override async Task UpdateAsync(GamePlayerUpdateRequest input)
    {
        if (!long.TryParse(input.PlayerId, out var id))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        input.Id = id;
        await base.UpdateAsync(input);
    }

    /// <summary>父链已锁定后仍校验角色编辑所引用的可信应用玩家档案，保留原业务约束。</summary>
    protected override Task PrepareUpdateEntityAsync(GamePlayerUpdateRequest input, MutationContext context)
    {
        return GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            context.CurrentEntity, context.RequiredApplicationId);
    }

    /// <summary>新增角色必须引用本应用区服与可信玩家档案。</summary>
    protected override Task PrepareAddEntityAsync(GamePlayerCreateRequest input, MutationContext context)
    {
        return GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            context.CurrentEntity, context.RequiredApplicationId);
    }


    /// <summary>短事务已验证的角色、管理地址和派发占位。</summary>
    private sealed record PreparedPlayerOperation(
        Entity.Business.Game.GamePlayerEntity Player,
        string Address,
        Entity.Business.Game.OperationsParentMutationEntity Operation);

    /// <summary>短事务内读取角色和父区服快照并登记父区服，保存已授权请求；提交后才允许调用远端。角色行本身不登记：远端中断时角色行保持原样，完成时按版本与归属复核。</summary>
    private async Task<PreparedPlayerOperation> RequirePlayerAsync(GamePlayerUpdateRequest input, string route, string command, object request)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, route);
        if (!long.TryParse(input.PlayerId, out var id))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        if (Repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("Remote player operations require an independently committed claim."); }
        return await InMutationTransactionAsync(async () =>
        {
            var player = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GamePlayerEntity>(Repository.Context, id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, player, applicationId);
            if (request is PlayerSetSandBoxRequest sandbox) { sandbox.PlayerId = player.Id; }
            else { ((PlayerGetInfoRequest)request).PlayerId = player.Id; }
            if (input.RowVersion.HasValue && input.RowVersion != player.RowVersion)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
            var area = await Repository.Context.Queryable<Entity.Business.Game.GameAreaEntity>().InSingleAsync(player.AreaId);
            var address = GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, command);
            var operation = await GameFrameX.Application.GmCenter.OperationsParentMutation.ClaimAsync(Repository.Context,
                applicationId, id, route, new { Player = player, Request = request });
            return new PreparedPlayerOperation(player, address, operation);
        });
    }

    /// <summary>远端明确成功后重新读取原目标与父链；版本改变时保留待核对操作，禁止覆盖并发编辑。</summary>
    private async Task CompletePlayerAsync(Entity.Business.Game.GamePlayerEntity original,
        Entity.Business.Game.OperationsParentMutationEntity operation, Action<Entity.Business.Game.GamePlayerEntity> apply)
    {
        await InMutationTransactionAsync(async () =>
        {
            var player = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GamePlayerEntity>(Repository.Context, original.Id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, player, operation.ApplicationId);
            if (player.AreaId != original.AreaId || player.RowVersion != original.RowVersion)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
            apply(player);
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(player)
                .Where(row => row.Id == original.Id && row.AreaId == original.AreaId && row.IsDeleted == false)
                .ExecuteAuditedUpdateAsync());
            await GameFrameX.Application.GmCenter.OperationsParentMutation.CompleteAsync(Repository.Context, operation);
            return true;
        });
    }


    /// <summary>
    /// 更新游戏角色为沙盒用户
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "UpdateToSandBox")]
    public Task UpdateToSandBoxAsync(GamePlayerUpdateRequest input)
    {
        return UpdateSandboxAsync(input, true, "api/gamePlayer/updateToSandBox");
    }

    /// <summary>两个操作独立授权，同一流程提交游戏服并复核行版本。</summary>
    private async Task UpdateSandboxAsync(GamePlayerUpdateRequest input, bool enabled, string route)
    {
        var request = new PlayerSetSandBoxRequest { IsSandbox = enabled };
        var prepared = await RequirePlayerAsync(input, route, "req_player_set_sand_box", request);
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, request);
        var response = content.ToHttpJsonResult<PlayerSetSandBoxResponse>();
        if (!response.IsSuccess)
        {
            throw new InvalidOperationException($"游戏角色沙盒设置失败，错误码 {response.Code}");
        }

        await CompletePlayerAsync(prepared.Player, prepared.Operation, player => player.IsSandbox = enabled);
    }

    public sealed class PlayerSetSandBoxRequest
    {
        /// <summary>
        /// 角色ID
        /// </summary>
        public long PlayerId { get; set; }

        /// <summary>
        /// 是否沙盒
        /// </summary>
        public bool IsSandbox { get; set; }
    }

    /// <summary>
    ///
    /// </summary>
    public sealed class PlayerSetSandBoxResponse
    {
    }

    /// <summary>
    /// 更新游戏角色为非沙盒用户
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "UpdateToUnSandBox")]
    public Task UpdateToUnSandBoxAsync(GamePlayerUpdateRequest input)
    {
        return UpdateSandboxAsync(input, false, "api/gamePlayer/updateToUnSandBox");
    }

    /// <summary>
    /// 同步游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Sync")]
    public async Task SyncAsync(GamePlayerUpdateRequest input)
    {
        var request = new PlayerGetInfoRequest();
        var prepared = await RequirePlayerAsync(input, "api/gamePlayer/sync", "req_player_get_info", request);
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, request);
        var respPlayerSetSandBoxResponse = content.ToHttpJsonResult<PlayerGetInfoResponse>();
        // 设置成功
        if (respPlayerSetSandBoxResponse.IsSuccess)
        {
            await CompletePlayerAsync(prepared.Player, prepared.Operation, player =>
            {
                player.Level = (int)respPlayerSetSandBoxResponse.Data.PlayerInfo.Level;
                player.Avatar = respPlayerSetSandBoxResponse.Data.PlayerInfo.Avatar;
                player.State = respPlayerSetSandBoxResponse.Data.PlayerInfo.State;
                player.Gender = respPlayerSetSandBoxResponse.Data.PlayerInfo.Gender;
                player.AvatarFrame = respPlayerSetSandBoxResponse.Data.PlayerInfo.AvatarFrame;
                player.CurrentLevelConfigId = respPlayerSetSandBoxResponse.Data.PlayerInfo.CurrentLevelConfigId;
                player.CurrentExp = respPlayerSetSandBoxResponse.Data.PlayerInfo.CurrentExp;
            });
            return;
        }

        throw new Exception("游戏角色同步失败:" + respPlayerSetSandBoxResponse.Code);
    }

    /// <summary>
    /// 获取游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpGet(CrudActionRoutes.Detail)]
    [ApiDescriptionSettings(Name = "Detail")]
    [DisplayName("查看游戏角色详情")]
    public override async Task<GamePlayerPageResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gamePlayer/detail", "GET");
        var entity = await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId).FirstAsync(u => u.Id == input.Id);
        if (entity == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var response = entity.Adapt<GamePlayerPageResponse>();
        response.PlayerId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return response;
    }
}