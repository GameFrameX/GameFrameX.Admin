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
        await InnerUpdateAsync(input,
            beforeMapping: context => OnUpdatingAsync(input, context),
            prepare: context => PrepareUpdateEntityAsync(input, context),
            after: context => OnUpdatedAsync(input, context));
    }

    protected virtual Task PrepareUpdateEntityAsync(TUpdateRequest input, MutationContext context)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnUpdatingAsync(TUpdateRequest input, MutationContext context)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnUpdatedAsync(TUpdateRequest input, MutationContext context)
    {
        return Task.CompletedTask;
    }

    /// <summary>删除</summary>
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public virtual Task DeleteAsync(BaseDeleteRequest input)
    {
        return InnerDeleteAsync(input);
    }
}