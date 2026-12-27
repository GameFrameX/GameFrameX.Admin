using GameFrameX.Application.Platform.TimeJob.GameTimeJob.Dto;
using GameFrameX.Core.Const;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Application.Platform.TimeJob.GameTimeJob;

/// <summary>
/// 游戏定时任务服务
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 100)]
public class GameTimeJobService
    : GenericCrudSelectService<Entity.Business.Game.GameTimeJobEntity,
        AddGameTimeJobEntityRequest, UpdateGameTimeJobEntityRequest,
        GameTimeJobResponse, PageGameTimeJobEntityRequest>
{
    public GameTimeJobService(SqlSugarRepository<Entity.Business.Game.GameTimeJobEntity> repository)
        : base(repository)
    {
    }

    /// <summary>手动任务显式写入已授权应用与发起账号，关联邮件必须同应用。</summary>
    [HttpPost(CrudActionRoutes.Add)]
    [DisplayName("新增定时任务")]
    public override async Task<GameTimeJobResponse> AddAsync(AddGameTimeJobEntityRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameTimeJob/add");
        await RequireMailAsync(applicationId, input.MailId);
        var entity = input.Adapt<GameTimeJobEntity>();
        entity.ApplicationId = applicationId;
        entity.Source = "Manual";
        long.TryParse(new HttpContextAccessor().HttpContext?.User.FindFirst(ClaimConst.UserId)?.Value, out var userId);
        entity.CreatedId = userId;
        entity.SubmittedBy = userId;
        entity.InstructionVersion = 1;
        entity.RowVersion ??= 0;
        await Repository.InsertWithDiffLogAsync(entity);
        return entity.Adapt<GameTimeJobResponse>();
    }

    /// <summary>修改仅限已授权应用；指令行按乐观锁更新，递增版本以更新后的最新行为准随新指令一起提交。</summary>
    [HttpPost(CrudActionRoutes.Update)]
    [DisplayName("更新定时任务")]
    public override async Task UpdateAsync(UpdateGameTimeJobEntityRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameTimeJob/update");
        await new SqlSugarTransactionRunner(Repository.Context).ExecuteAsync(async () =>
        {
            var existing = await RowVersionGuard.ReadAsync<GameTimeJobEntity>(Repository.Context, input.Id)
                           ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            ApplicationMutationGuard.RequireSameApplication(applicationId, existing?.ApplicationId);
            input.MailId ??= existing!.MailId;
            await RequireMailAsync(applicationId, input.MailId.Value);
            await base.UpdateAsync(input);
            var submitter = new GameFrameX.Core.Service.User.CurrentUserContext(new HttpContextAccessor()).UserId;
            // 以乐观锁更新后的最新行递增指令版本，避免基于读取时的旧快照计算。
            var current = await Repository.Context.Queryable<GameTimeJobEntity>().Filter(null, true).Where(row => row.Id == input.Id).FirstAsync();
            var version = checked(Math.Max(current!.InstructionVersion ?? 1, 1L) + 1);
            await Repository.AsUpdateable().SetColumns(row => new GameTimeJobEntity
                { SubmittedBy = submitter, InstructionVersion = version, Source = "Manual" }).Where(row => row.Id == input.Id).ExecuteCommandAsync();
        });
    }

    /// <summary>删除前核对持久化归属，跨应用不会影响调度行。</summary>
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    [DisplayName("删除定时任务")]
    public override async Task DeleteAsync(BaseDeleteRequest input)
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameTimeJob/delete");
        var existing = await Repository.GetFirstAsync(row => row.Id == input.Id)
                       ?? throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        ApplicationMutationGuard.RequireSameApplication(applicationId, existing.ApplicationId);
        await base.DeleteAsync(input);
    }

    private async Task RequireMailAsync(long applicationId, long mailId)
    {
        if (mailId <= 0) { return; }
        var mail = await Repository.Context.Queryable<GameMailEntity>().FirstAsync(row => row.Id == mailId && row.IsDeleted == false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, mail?.ApplicationId);
        await ApplicationMutationGuard.RequireAsync(Repository.Context, "api/gameMail/send", applicationId);
    }

    protected override ISugarQueryable<GameTimeJobResponse> BuildPageQuery(PageGameTimeJobEntityRequest input)
    {
        return Repository.AsQueryable()
                         .WhereIF(!string.IsNullOrWhiteSpace(input.Name), u => u.Name.Contains(input.Name.Trim()))
                         .Select<GameTimeJobResponse>();
    }
}