using GameFrameX.Entity.Base;

namespace GameFrameX.Core.Service.Base;

/// <summary>在查询能力上开放修改和删除，适用于由外部流程创建的记录。</summary>
[ApiDescriptionSettings(Order = 100)]
public abstract class GenericUpdateDeleteService<TEntity, TUpdateRequest, TResponse, TPageRequest>
    : GenericReadOnlyService<TEntity, TResponse, TPageRequest>
    where TEntity : EntityBasic, new()
    where TUpdateRequest : ICrudUpdateRequest
    where TPageRequest : BasePageRequest
{
    protected GenericUpdateDeleteService(SqlSugarRepository<TEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 更新
    /// </summary>
    [HttpPost(CrudActionRoutes.Update)]
    public virtual async Task UpdateAsync(TUpdateRequest input)
    {
        EnsureInputNotNull(input);
        var applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Update);
        await InMutationTransactionAsync(async () =>
        {
            var before = await RequireMutationEntityAsync(input.Id, applicationId);
            if (HasParentApplicationOwnership && applicationId.HasValue)
            {
                var candidate = before.Adapt<TEntity>();
                input.Adapt(candidate);
                await ParentApplicationMutation.ValidateAsync(Repository.Context, candidate, applicationId.Value);
            }
            await OnUpdatingAsync(input);
            input.RowVersion ??= before.RowVersion;
            var updated = await InnerUpdateAsync(input);
            await OnUpdatedAsync(input, before, updated);
            return true;
        });
    }

    protected virtual Task OnUpdatingAsync(TUpdateRequest input)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnUpdatedAsync(TUpdateRequest input, TEntity before, TEntity after)
    {
        return Task.CompletedTask;
    }

    /// <summary>删除</summary>
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public virtual Task DeleteAsync(BaseDeleteRequest input) => InnerDeleteAsync(input);
}
