using GameFrameX.Application.ServerCenter;
using GameFrameX.Application.PlayerCenter.GameRole.Dto;
using GameFrameX.Entity.Enum;
using GameFrameX.Foundation.Http.Extension;
using GameFrameX.Foundation.Http.Normalization;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.PlayerCenter.GameRole;

/// <summary>
/// 游戏角色服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameRoleService : GenericCrudSelectService<Entity.Business.Game.GameRoleEntity, AddGameRoleEntityRequest, UpdateGameRoleEntityRequest, GameRoleResponse, PageGameRoleEntityRequest>
{
    private readonly HttpClient _httpClient;

    public GameRoleService(SqlSugarRepository<Entity.Business.Game.GameRoleEntity> repository, HttpClient httpClient) : base(repository)
    {
        _httpClient = httpClient;
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameRoleResponse> BuildPageQuery(PageGameRoleEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(input.Id > 0, u => u.Id == input.Id)
                         .WhereIF(input.UserId > 0, u => u.UserId == input.UserId)
                         .WhereIF(input.AreaId > 0, u => u.AreaId == input.AreaId)
                         .WhereIF(input.IsSandbox == true, u => u.IsSandbox == true)
                         .WhereIF(input.IsSandbox == false, u => u.IsSandbox == false || u.IsSandbox == null)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .WhereIF(input.RegisterTime != null && input.RegisterTime.Count == 2 && input.RegisterTime[0] < input.RegisterTime[1],
                                  u => u.CreatedTime >= input.RegisterTime[0]
                                       && u.CreatedTime <= input.RegisterTime[1])
                         .WhereIF(input.LogoutTime != null && input.LogoutTime.Count == 2 && input.LogoutTime[0] < input.LogoutTime[1],
                                  u => u.LastLoginTime >= input.LogoutTime[0]
                                       && u.LastLoginTime <= input.LogoutTime[1])
                         .WhereIF(input.RechargeMin != null && input.RechargeMax != null && input.RechargeMin <= input.RechargeMax,
                                  u => u.AllRecharge >= input.RechargeMin
                                       && u.AllRecharge <= input.RechargeMax)
                         .Select<GameRoleResponse>();
    }

    /// <summary>
    /// 分页查询游戏角色（含 RoleId 回填）
    /// </summary>
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("分页查询游戏角色")]
    public override async Task<SqlSugarPagedList<GameRoleResponse>> PageAsync(PageGameRoleEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameRole/page");
        var roleIds = GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId)
            .Select(role => role.Id);
        var query = BuildPageQuery(input).MergeTable().In<long>(row => row.Id, roleIds);
        query = ApplyOrdering(query, input);
        var result = await query.ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in result.Items)
        {
            item.RoleId = item.Id.ToString();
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
    public override async Task UpdateAsync(UpdateGameRoleEntityRequest input)
    {
        if (!long.TryParse(input.RoleId, out var id))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        input.Id = id;
        await base.UpdateAsync(input);
    }

    /// <summary>父链已锁定后仍校验角色编辑所引用的可信应用玩家档案，保留原业务约束。</summary>
    protected override async Task OnUpdatingAsync(UpdateGameRoleEntityRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameRole/update");
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameRoleEntity>(), applicationId);
    }

    /// <summary>新增角色必须引用本应用区服与可信玩家档案。</summary>
    protected override async Task OnAddingAsync(AddGameRoleEntityRequest input)
    {
        await GameFrameX.Application.GmCenter.OperationsApplicationReferences.ValidateAsync(Repository.Context,
            input.Adapt<Entity.Business.Game.GameRoleEntity>(), "api/gameRole/add");
    }


    /// <summary>短事务已验证的角色、管理地址和派发占位。</summary>
    private sealed record PreparedRoleOperation(
        Entity.Business.Game.GameRoleEntity Role,
        string Address,
        Entity.Business.Game.OperationsParentMutationEntity Operation);

    /// <summary>短事务内读取角色和父区服快照并登记父区服，保存已授权请求；提交后才允许调用远端。角色行本身不登记：远端中断时角色行保持原样，完成时按版本与归属复核。</summary>
    private async Task<PreparedRoleOperation> RequireRoleAsync(UpdateGameRoleEntityRequest input, string route, string command, object request)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, route);
        if (!long.TryParse(input.RoleId, out var id))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        if (Repository.Context.Ado.Transaction != null)
            { throw new InvalidOperationException("Remote role operations require an independently committed claim."); }
        return await InMutationTransactionAsync(async () =>
        {
            var role = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameRoleEntity>(Repository.Context, id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, role, applicationId);
            if (request is PlayerSetSandBoxRequest sandbox) { sandbox.PlayerId = role.Id; }
            else { ((PlayerGetInfoRequest)request).PlayerId = role.Id; }
            if (input.RowVersion.HasValue && input.RowVersion != role.RowVersion)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "记录版本已变化" }); }
            var area = await Repository.Context.Queryable<Entity.Business.Game.GameAreaEntity>().InSingleAsync(role.AreaId);
            var address = GameServerEndpointUrlBuilder.Build(area, GameServerEndpointKindEnum.Fulfillment, command);
            var operation = await GameFrameX.Application.GmCenter.OperationsParentMutation.ClaimAsync(Repository.Context,
                applicationId, id, route, new { Role = role, Request = request });
            return new PreparedRoleOperation(role, address, operation);
        });
    }

    /// <summary>远端明确成功后重新读取原目标与父链；版本改变时保留待核对操作，禁止覆盖并发编辑。</summary>
    private async Task CompleteRoleAsync(Entity.Business.Game.GameRoleEntity original,
        Entity.Business.Game.OperationsParentMutationEntity operation, Action<Entity.Business.Game.GameRoleEntity> apply)
    {
        await InMutationTransactionAsync(async () =>
        {
            var role = await ParentApplicationMutation.RequireRowAsync<Entity.Business.Game.GameRoleEntity>(Repository.Context, original.Id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, role, operation.ApplicationId);
            if (role.AreaId != original.AreaId || role.RowVersion != original.RowVersion)
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed, new { message = "远端结果待核对，原记录已变化" }); }
            apply(role);
            GameFrameX.Application.GmCenter.OperationsApplicationReferences.RequireSingleRow(await Repository.Context.Updateable(role)
                .Where(row => row.Id == original.Id && row.AreaId == original.AreaId && row.IsDeleted == false)
                .IgnoreColumns(row => new { row.CreatedTime, row.CreatedId, row.CreatedName })
                .IgnoreColumns(true).EnableDiffLogEvent().ExecuteCommandWithOptLockAsync(true));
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
    public async Task UpdateToSandBoxAsync(UpdateGameRoleEntityRequest input)
    {
        var request = new PlayerSetSandBoxRequest { IsSandbox = true };
        var prepared = await RequireRoleAsync(input, "api/gameRole/updateToSandBox", "req_player_set_sand_box", request);
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, request);
        var respPlayerSetSandBoxResponse = content.ToHttpJsonResult<PlayerSetSandBoxResponse>();
        // 设置成功
        if (respPlayerSetSandBoxResponse.IsSuccess)
        {
            await CompleteRoleAsync(prepared.Role, prepared.Operation, role => role.IsSandbox = true);
            return;
        }

        throw new Exception("游戏角色更新为沙盒用户失败:" + respPlayerSetSandBoxResponse.Code);
    }

    /// <summary>
    ///
    /// </summary>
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
    public async Task UpdateToUnSandBoxAsync(UpdateGameRoleEntityRequest input)
    {
        var request = new PlayerSetSandBoxRequest { IsSandbox = false };
        var prepared = await RequireRoleAsync(input, "api/gameRole/updateToUnSandBox", "req_player_set_sand_box", request);
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, request);
        var respPlayerSetSandBoxResponse = content.ToHttpJsonResult<PlayerSetSandBoxResponse>();
        // 设置成功
        if (respPlayerSetSandBoxResponse.IsSuccess)
        {
            await CompleteRoleAsync(prepared.Role, prepared.Operation, role => role.IsSandbox = false);
            return;
        }

        throw new Exception("游戏角色更新为非沙盒用户失败:" + respPlayerSetSandBoxResponse.Code);
    }

    /// <summary>
    /// 同步游戏角色
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Sync")]
    public async Task SyncAsync(UpdateGameRoleEntityRequest input)
    {
        var request = new PlayerGetInfoRequest();
        var prepared = await RequireRoleAsync(input, "api/gameRole/sync", "req_player_get_info", request);
        var content = await _httpClient.PostJsonToStringAsync(prepared.Address, request);
        var respPlayerSetSandBoxResponse = content.ToHttpJsonResult<PlayerGetInfoResponse>();
        // 设置成功
        if (respPlayerSetSandBoxResponse.IsSuccess)
        {
            await CompleteRoleAsync(prepared.Role, prepared.Operation, role =>
            {
                role.Level = (int)respPlayerSetSandBoxResponse.Data.PlayerInfo.Level;
                role.Avatar = respPlayerSetSandBoxResponse.Data.PlayerInfo.Avatar;
                role.State = respPlayerSetSandBoxResponse.Data.PlayerInfo.State;
                role.Gender = respPlayerSetSandBoxResponse.Data.PlayerInfo.Gender;
                role.AvatarFrame = respPlayerSetSandBoxResponse.Data.PlayerInfo.AvatarFrame;
                role.CurrentLevelConfigId = respPlayerSetSandBoxResponse.Data.PlayerInfo.CurrentLevelConfigId;
                role.CurrentExp = respPlayerSetSandBoxResponse.Data.PlayerInfo.CurrentExp;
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
    public override async Task<GameRoleResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameRole/detail", "GET");
        var entity = await GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(Repository.AsQueryable(), applicationId).FirstAsync(u => u.Id == input.Id);
        return entity == null ? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404) : entity.Adapt<GameRoleResponse>();
    }
}