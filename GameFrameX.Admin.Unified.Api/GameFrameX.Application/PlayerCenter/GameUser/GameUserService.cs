using GameFrameX.Core.Const;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Entity.Enum;

#pragma warning disable CS8602, CS8604, CS8629 // SqlSugar WhereIF(condition, lambda)：lambda 仅在 condition=true 时执行；NRT 无法跨方法传播条件守卫，lambda 内 .Trim()/.Value 实际安全
namespace GameFrameX.Application.PlayerCenter.GameUser;

/// <summary>
/// 游戏账号服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 111)]
public class GameUserService : GenericCrudSelectService<Entity.Business.Game.GameUserEntity, AddGameUserEntityByMailRequest, UpdateGameUserEntityRequest, GameUserResponse, PageGameUserEntityRequest>
{
    public GameUserService(SqlSugarRepository<Entity.Business.Game.GameUserEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 构建分页查询条件
    /// </summary>
    protected override ISugarQueryable<GameUserResponse> BuildPageQuery(PageGameUserEntityRequest input)
    {
        var applicationId = GameFrameX.Core.Service.Application.ApplicationAuthorizationService.ReadRequestedApplicationId(new HttpContextAccessor().HttpContext!.Request)!.Value;
        return ActiveProfileUsers()
                         .WhereIF(input.Id > 0, user => user.Id == input.Id)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.UserName), user => user.UserName.Contains(input.UserName.Trim()))
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), user => user.Name.Contains(input.Name.Trim()))
                         .WhereIF(input.Status.HasValue, user => SqlFunc.Subqueryable<Entity.Business.Game.GameAppPlayerProfileEntity>()
                             .Where(profile => profile.UserId == user.Id && profile.ApplicationId == applicationId
                                 && profile.IsDeleted == false && profile.Status == (int)input.Status.Value).Any())
                         .Select(user => new GameUserResponse
                         {
                             Id = user.Id, UserName = user.UserName, Name = user.Name, Description = user.Description,
                             CreatedName = user.CreatedName, UpdatedName = user.UpdatedName, CreatedTime = user.CreatedTime, RowVersion = user.RowVersion,
                             Status = (GameUserStatus)SqlFunc.Subqueryable<Entity.Business.Game.GameAppPlayerProfileEntity>()
                                 .Where(profile => profile.UserId == user.Id && profile.ApplicationId == applicationId && profile.IsDeleted == false).Select(profile => profile.Status),
                         });
    }

    /// <summary>普通档案读取仅包含当前应用未停用的已有档案，不从角色重建关联。</summary>
    private ISugarQueryable<Entity.Business.Game.GameUserEntity> ActiveProfileUsers()
    {
        var context = new HttpContextAccessor().HttpContext;
        var applicationId = context == null ? null
            : GameFrameX.Core.Service.Application.ApplicationAuthorizationService.ReadRequestedApplicationId(context.Request);
        if (applicationId is not > 0)
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        var target = applicationId.Value;
        return Repository.AsQueryable().Where(user => user.IsDeleted == false)
            .Where(user => SqlFunc.Subqueryable<Entity.Business.Game.GameAppPlayerProfileEntity>()
                .Where(profile => profile.ApplicationId == target && profile.UserId == user.Id && profile.IsDeleted == false).Any());
    }

    /// <summary>按当前应用的有效档案读取共享身份展示字段，停用档案按不存在处理。</summary>
    public override async Task<GameUserResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameUser/detail", "GET");
        var item = await BuildPageQuery(new PageGameUserEntityRequest { Id = input.Id }).FirstAsync();
        return item ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }

    /// <summary>玩家选择器只提供当前应用未停用的已有档案。</summary>
    public override async Task<List<BaseSelectPageResponse>> SelectAsync(BaseSelectPageRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameUser/select");
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var pageSize = Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize);
        return await ActiveProfileUsers().WhereIF(searchKey.Length > 0, user => (user.Name ?? string.Empty).Contains(searchKey))
            .Take(pageSize).Select(user => new BaseSelectPageResponse { Id = user.Id, Value = user.Name ?? string.Empty, Label = user.Description ?? string.Empty }).ToListAsync();
    }

    /// <summary>字符串玩家选择器沿用当前应用有效档案集合。</summary>
    public override async Task<List<BaseSelectPageStringResponse>> SelectStringAsync(BaseSelectPageRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(Repository.Context, "api/gameUser/selectString");
        var searchKey = input.SearchKey?.Trim() ?? string.Empty;
        var pageSize = Math.Min(input.PageSize > 0 ? input.PageSize : BaseSelectPageRequest.DefaultPageSize, BaseSelectPageRequest.MaxPageSize);
        return await ActiveProfileUsers().WhereIF(searchKey.Length > 0, user => (user.Name ?? string.Empty).Contains(searchKey))
            .Take(pageSize).Select(user => new BaseSelectPageStringResponse { Id = user.Id.ToString(), Value = user.Name ?? string.Empty, Label = user.Description }).ToListAsync();
    }

    /// <summary>应用运营不得创建或枚举共享玩家身份；身份注册由可信登录入口处理。</summary>
    [DisplayName("新增账号")]
    public override async Task<GameUserResponse> AddAsync(AddGameUserEntityByMailRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameUser/add");
        throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    /// <summary>
    /// 通过邮箱增加账号
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost]
    [ApiDescriptionSettings(Name = "addByMail")]
    public async Task<GameUserResponse> AddByMailAsync(AddGameUserEntityByMailRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameUser/addByMail");
        throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    /// <summary>封禁仅修改目标应用玩家档案，不改写共享账号状态。</summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Ban")]
    public async Task BanAsync(DeleteGameUserEntityRequest input)
    {
        await SetProfileStatusAsync(input.Id, (int)GameUserStatus.Banned, "api/gameUser/ban");
    }

    /// <summary>解除目标应用档案的运营封禁，不解除其他应用或全局身份限制。</summary>
    [HttpPost]
    [ApiDescriptionSettings(Name = "Unseal")]
    public async Task UnsealAsync(DeleteGameUserEntityRequest input)
    {
        await SetProfileStatusAsync(input.Id, 0, "api/gameUser/unseal");
    }

    /// <summary>共享凭证、绑定与全局状态不允许经应用运营整行更新。</summary>
    public override async Task UpdateAsync(UpdateGameUserEntityRequest input)
    {
        await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameUser/update");
        throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    /// <summary>原子停用当前应用档案，保留唯一关联与封禁证据；仅首次停用记录时间和主体。</summary>
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameUser/delete");
        var actor = new HttpContextAccessor().HttpContext!.User;
        long.TryParse(actor.FindFirst(ClaimConst.UserId)?.Value, out var actorId);
        var actorName = actor.FindFirst(ClaimConst.RealName)?.Value ?? actor.FindFirst(ClaimConst.Account)?.Value ?? string.Empty;
        var now = TimerHelper.UnixTimeSeconds();
        var count = await Repository.Context.Updateable<Entity.Business.Game.GameAppPlayerProfileEntity>()
            .SetColumns(profile => profile.IsDeleted == true)
            .SetColumns(profile => profile.DeleteTime == now)
            .SetColumns(profile => profile.DeletedId == actorId)
            .SetColumns(profile => profile.DeletedName == actorName)
            .Where(profile => profile.ApplicationId == applicationId && profile.UserId == input.Id && profile.IsDeleted == false).ExecuteCommandAsync();
        if (count != 1)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

    /// <summary>仅更新当前应用未停用的档案状态；重复停用、缺档案与其他应用统一为 404。</summary>
    private async Task SetProfileStatusAsync(long userId, int status, string route)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationMutationGuard.RequireAsync(Repository.Context, route);
        var count = await Repository.Context.Updateable<Entity.Business.Game.GameAppPlayerProfileEntity>()
            .SetColumns(profile => profile.Status == status)
            .Where(profile => profile.ApplicationId == applicationId && profile.UserId == userId && profile.IsDeleted == false).ExecuteCommandAsync();
        if (count == 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }
    }

}
#pragma warning restore CS8602, CS8604, CS8629