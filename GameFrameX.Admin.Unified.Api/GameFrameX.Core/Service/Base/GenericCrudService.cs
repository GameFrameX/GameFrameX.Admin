using GameFrameX.Entity.Base;

namespace GameFrameX.Core.Service.Base;

/// <summary>完整的增删改查服务。</summary>
[ApiDescriptionSettings(Order = 100)]
public abstract class GenericCrudService<TEntity, TAddRequest, TUpdateRequest, TResponse, TPageRequest>
    : GenericUpdateDeleteService<TEntity, TUpdateRequest, TResponse, TPageRequest>
    where TEntity : EntityBasic, new()
    where TAddRequest : BaseAddRequest
    where TUpdateRequest : ICrudUpdateRequest
    where TPageRequest : BasePageRequest
{
    protected GenericCrudService(SqlSugarRepository<TEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 新增
    /// </summary>
    [HttpPost(CrudActionRoutes.Add)]
    public virtual async Task<TResponse> AddAsync(TAddRequest input)
    {
        EnsureInputNotNull(input);
        var applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Add);
        return await InMutationTransactionAsync(async () =>
        {
            if (HasParentApplicationOwnership && applicationId.HasValue)
                { await ParentApplicationMutation.ValidateAsync(Repository.Context, input.Adapt<TEntity>(), applicationId.Value); }
            await OnAddingAsync(input);
            var entity = await InnerAddAsync(input);
            await OnAddedAsync(input, entity);
            return entity.Adapt<TResponse>();
        });
    }

    protected virtual Task OnAddingAsync(TAddRequest input)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnAddedAsync(TAddRequest input, TEntity entity)
    {
        return Task.CompletedTask;
    }
}
