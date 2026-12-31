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
        var entity = await InnerAddAsync(input,
            beforeMapping: context => OnAddingAsync(input, context),
            prepare: context => PrepareAddEntityAsync(input, context),
            after: context => OnAddedAsync(input, context.CurrentEntity));
        var response = entity.Adapt<TResponse>();
        PrepareAddResponse(response);
        return response;
    }

    protected virtual void PrepareAddResponse(TResponse response)
    {
        PreparePageResponse(response);
    }

    protected virtual Task PrepareAddEntityAsync(TAddRequest input, MutationContext context)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnAddingAsync(TAddRequest input, MutationContext context)
    {
        return Task.CompletedTask;
    }

    protected virtual Task OnAddedAsync(TAddRequest input, TEntity entity)
    {
        return Task.CompletedTask;
    }
}