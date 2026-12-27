using GameFrameX.Core.Export;
using GameFrameX.Entity.Base;
using System.Linq.Expressions;

namespace GameFrameX.Core.Service.Base;

/// <summary>
/// 通用 CRUD 服务基类，提供默认的 PageAsync/AddAsync/UpdateAsync/Get 实现。
/// 子类可 override 任意方法来自定义行为。
/// </summary>
[ApiDescriptionSettings(Order = 100)]
public abstract class GenericCrudService<TEntity, TAddRequest, TUpdateRequest, TResponse, TPageRequest>
    : BaseService<TEntity>
    where TEntity : EntityBasic, new()
    where TAddRequest : BaseAddRequest
    where TUpdateRequest : ICrudUpdateRequest
    where TPageRequest : BasePageRequest
{
    protected GenericCrudService(SqlSugarRepository<TEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 复杂入参 null 兜底：body 为字面 null 等场景绑定不产生 ModelState 错误，
    /// 参数可能为 null——统一抛参数校验业务异常（400 语义），替代各 action 首次解引用时的 500 NRE。
    /// </summary>
    private static void EnsureInputNotNull(object input)
    {
        if (input is null)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
    }

    /// <summary>
    /// 分页查询
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpPost(CrudActionRoutes.Page)]
    [ApiDescriptionSettings(Name = "Page")]
    public virtual async Task<SqlSugarPagedList<TResponse>> PageAsync(TPageRequest input)
    {
        EnsureInputNotNull(input);
        var query = await BuildScopedPageQueryAsync(input, CrudActionRoutes.Page);
        query = ApplyOrdering(query, input);
        return await query.ToPagedListAsync(input.Page, input.PageSize);
    }

    /// <summary>
    /// 默认排序字段名，子类可 override
    /// </summary>
    protected virtual string DefaultSortField
    {
        get { return "CreatedTime"; }
    }

    /// <summary>
    /// 应用排序，子类可 override 自定义排序逻辑
    /// </summary>
    protected virtual ISugarQueryable<TResponse> ApplyOrdering(ISugarQueryable<TResponse> query, TPageRequest input)
    {
        if (!string.IsNullOrEmpty(input.OrderBy))
        {
            var allowedProps = typeof(TResponse).GetProperties().Select(p => p.Name)
                                                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!allowedProps.Contains(input.OrderBy))
            {
                return string.IsNullOrEmpty(DefaultSortField)
                           ? query
                           : query.OrderByIF(true, $"{DefaultSortField} Desc");
            }

            query = query.OrderByIF(true, $"{input.OrderBy} {(input.IsDescending ? "Desc" : "Asc")}");
        }
        else { if (!string.IsNullOrEmpty(DefaultSortField))
        {
            query = query.OrderByIF(true, $"{DefaultSortField} Desc");
        } }

        return query;
    }

    /// <summary>
    /// 构建分页查询条件，子类可 override 添加自定义过滤。
    /// 默认实现不添加任何过滤条件。
    /// </summary>
    protected virtual ISugarQueryable<TResponse> BuildPageQuery(TPageRequest input)
    {
        return Repository.AsQueryable()
                         .Where(u => u.IsDeleted == false)
                         .Select<TResponse>();
    }

    /// <summary>通过实体主键子查询在分页和计数前限定范围；响应 DTO 无须携带应用标识。</summary>
    private async Task<ISugarQueryable<TResponse>> BuildScopedPageQueryAsync(TPageRequest input, string action)
    {
        if (!GameFrameX.Core.Service.Application.ApplicationReadQuery.Supports(typeof(TEntity))) { return BuildPageQuery(input); }
        var visible = await ReadQueryAsync(action);
        // 子类可自由投影或联表；外层交集使用响应契约的主键，不依赖其是否暴露应用字段。
        // 显式使用主键表达式和类型参数，避免字符串重载把子查询对象当作普通值参数。
        // 派生表不一定含软删列；只关闭外层自动过滤，实体子查询继续强制归属及软删条件。
        return BuildPageQuery(input).MergeTable().ClearFilter().In<long>(ResponseIdentity.Column, visible.Select(row => row.Id));
    }

    private static class ResponseIdentity
    {
        internal static readonly Expression<Func<TResponse, object>> Column = Build();

        private static Expression<Func<TResponse, object>> Build()
        {
            var response = Expression.Parameter(typeof(TResponse), "response");
            return Expression.Lambda<Func<TResponse, object>>(Expression.Convert(Expression.Property(response, nameof(GameFrameX.Entity.Base.EntityBasic.Id)), typeof(object)), response);
        }
    }

    /// <summary>
    /// 通用导出核心实现：在独立导出动作授权后，将可见实体主键范围与 <see cref="BuildPageQuery"/> 取 SQL 交集，
    /// 再通过 <see cref="ApplyOrdering"/> 排序，按列白名单投影生成 Excel。
    /// </summary>
    /// <remarks>
    /// 各业务 Service 通过显式 <c>Export</c> 端点 opt-in 调用本方法；禁止裸 SQL，
    /// 基类在分页及全量导出前强制应用范围；子类的筛选、投影及清除过滤器不能移除该范围。
    /// </remarks>
    /// <param name="query">实体既有查询输入，复用各 Service 的筛选条件；分页参数仅在 <paramref name="range"/>=CurrentPage 时生效。</param>
    /// <param name="columns">前端可见列白名单；非白名单或标记 <see cref="ExportSensitiveAttribute"/> 的字段一律不输出。</param>
    /// <param name="range">导出范围：全量（受 <see cref="DataExportHelper.MaxExportRows"/> 上限保护）或仅当前页。</param>
    /// <param name="fileSuffix">导出文件名后缀（业务名）。</param>
    /// <returns>.xlsx <see cref="IActionResult"/>，可直接从控制器方法返回。</returns>
    protected virtual async Task<IActionResult> ExportCoreAsync(
        TPageRequest query,
        List<ExportColumnRequest> columns,
        ExportRangeEnum range,
        string fileSuffix)
    {
        ArgumentNullException.ThrowIfNull(query);

        var exportQuery = ApplyOrdering(await BuildScopedPageQueryAsync(query, CrudActionRoutes.Export), query);

        List<TResponse> rows;
        if (range == ExportRangeEnum.CurrentPage)
        {
            var page = query.Page <= 0 ? 1 : query.Page;
            var pageSize = query.PageSize <= 0 ? 20 : query.PageSize;
            rows = await exportQuery.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        }
        else
        {
            rows = await exportQuery.Take(DataExportHelper.MaxExportRows).ToListAsync();
        }

        var payload = await DataExportHelper.BuildExcelPayloadAsync(rows, columns ?? new List<ExportColumnRequest>(), fileSuffix);
        await ExportFilePersistence.TryPersistAsync(Repository.Context, AdminApiRouteNaming.ControllerRouteSegment(GetType()), payload);
        return DataExportHelper.BuildFileStreamResult(payload);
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

    /// <summary>
    /// 详情
    /// </summary>
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    [HttpGet(CrudActionRoutes.Detail)]
    public virtual async Task<TResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await InnerGetAsync(input);
        return entity == null ? default : entity.Adapt<TResponse>();
    }

    /// <summary>
    /// 对查询应用日期范围过滤。
    /// 当 range 不为 null 且包含元素时，按字段选择器生成 "字段 &gt; 起始" 和 "字段 &lt; 结束+1天" 的强类型条件。
    /// </summary>
    /// <typeparam name="T">查询结果的类型</typeparam>
    /// <param name="query">待过滤的查询</param>
    /// <param name="range">日期范围列表（[0]=起始, [1]=结束）</param>
    /// <param name="field">时间戳字段选择器（如 row => row.StartTime）</param>
    protected static ISugarQueryable<T> ApplyDateRangeFilter<T>(ISugarQueryable<T> query, List<long?> range, Expression<Func<T, long?>> field)
    {
        if (range == null || range.Count == 0)
        {
            return query;
        }

        var start = range[0];
        query = query.WhereIF(start.HasValue, Compare(field, Expression.GreaterThan, start));
        if (range.Count > 1)
        {
            var endRange = range[1];
            if (endRange.HasValue)
            {
                var end = (long?)(endRange.Value + 86400);
                query = query.Where(Compare(field, Expression.LessThan, end));
            }
        }

        return query;
    }

    /// <summary>以字段选择器构造比较条件：直接复用选择器的参数，比较值作为常量由 ORM 参数化。</summary>
    private static Expression<Func<T, bool>> Compare<T>(Expression<Func<T, long?>> field, Func<Expression, Expression, BinaryExpression> comparison, long? value)
    {
        return Expression.Lambda<Func<T, bool>>(comparison(field.Body, Expression.Constant(value, typeof(long?))), field.Parameters);
    }
}
