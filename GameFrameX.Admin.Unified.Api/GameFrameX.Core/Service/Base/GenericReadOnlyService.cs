using GameFrameX.Core.Export;
using GameFrameX.Entity.Base;
using System.Linq.Expressions;

namespace GameFrameX.Core.Service.Base;

/// <summary>提供应用范围内的分页、详情和按需导出能力。</summary>
public abstract class GenericReadOnlyService<TEntity, TResponse, TPageRequest>
    : BaseService<TEntity>
    where TEntity : EntityBasic, new()
    where TPageRequest : BasePageRequest
{
    protected GenericReadOnlyService(SqlSugarRepository<TEntity> repository) : base(repository)
    {
    }

    /// <summary>
    /// 复杂入参 null 兜底：body 为字面 null 等场景绑定不产生 ModelState 错误，
    /// 参数可能为 null——统一抛参数校验业务异常（400 语义），替代各 action 首次解引用时的 500 NRE。
    /// </summary>
    protected static void EnsureInputNotNull(object input)
    {
        if (input is null)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }
    }

    /// <summary>
    /// 分页查询
    /// </summary>
    [Authorization.ApplicationReadAction]
    public virtual async Task<SqlSugarPagedList<TResponse>> PageAsync(TPageRequest input)
    {
        EnsureInputNotNull(input);
        var query = await BuildScopedPageQueryAsync(input, CrudActionRoutes.Page);
        query = ApplyOrdering(query, input);
        var result = await query.ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in result.Items)
        {
            PreparePageResponse(item);
        }

        return result;
    }

    /// <summary>
    /// 默认排序字段名，子类可 override
    /// </summary>
    protected virtual string DefaultSortField => nameof(EntityBasic.CreatedTime);

    /// <summary>
    /// 应用排序，子类可 override 自定义排序逻辑
    /// </summary>
    protected virtual ISugarQueryable<TResponse> ApplyOrdering(ISugarQueryable<TResponse> query, TPageRequest input)
    {
        return query.ApplyPageOrder(input.OrderBy, input.IsDescending, DefaultSortField);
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
        if (!Application.ApplicationReadQuery.Supports(typeof(TEntity)))
        {
            return BuildPageQuery(input);
        }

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
            return Expression.Lambda<Func<TResponse, object>>(Expression.Convert(Expression.Property(response, nameof(EntityBasic.Id)), typeof(object)), response);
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
    /// <param name="maximumRows">业务行数上限，同时约束当前页和全量导出。</param>
    /// <returns>.xlsx <see cref="IActionResult"/>，可直接从控制器方法返回。</returns>
    protected virtual async Task<IActionResult> ExportCoreAsync(
        TPageRequest query,
        List<ExportColumnRequest> columns,
        ExportRangeEnum range,
        string fileSuffix,
        int maximumRows = DataExportHelper.MaxExportRows)
    {
        ArgumentNullException.ThrowIfNull(query);

        maximumRows = Math.Clamp(maximumRows, 1, DataExportHelper.MaxExportRows);
        var exportQuery = ApplyOrdering(await BuildScopedPageQueryAsync(query, CrudActionRoutes.Export), query);

        // 先完成应用和动作授权，过滤后没有可导出列时不查数据、不落盘。
        if (!DataExportHelper.HasExportableColumn<TResponse>(columns))
        {
            return new NoContentResult();
        }

        List<TResponse> rows;
        if (range == ExportRangeEnum.CurrentPage)
        {
            var page = query.Page <= 0 ? 1 : query.Page;
            var pageSize = query.PageSize <= 0 ? 20 : query.PageSize;
            rows = await exportQuery.Skip(SqlSugarPagedExtensions.GetPageOffset(page, pageSize)).Take(Math.Min(pageSize, maximumRows)).ToListAsync();
        }
        else
        {
            rows = await exportQuery.Take(maximumRows).ToListAsync();
        }

        if (rows.Count == 0)
        {
            return new NoContentResult();
        }

        foreach (var item in rows)
        {
            PrepareExportResponse(item);
        }

        var payload = await DataExportHelper.BuildExcelPayloadAsync(rows, columns, fileSuffix);
        var descriptor = AdminServiceBinding.RequireAction(new HttpContextAccessor().HttpContext, GetType(), CrudActionRoutes.Export);
        var sourceModule = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(descriptor.ControllerName);
        await ExportFilePersistence.TryPersistAsync(Repository.Context, sourceModule, payload);
        return DataExportHelper.BuildFileStreamResult(payload);
    }

    /// <summary>
    /// 详情
    /// </summary>
    [Authorization.ApplicationReadAction]
    public virtual async Task<TResponse> GetAsync(BaseIdRequest input)
    {
        var entity = await InnerGetAsync(input);
        if (entity == null)
        {
            return MissingDetail();
        }

        var response = entity.Adapt<TResponse>();
        await PrepareDetailResponseAsync(entity, response);
        return response;
    }

    protected virtual TResponse MissingDetail()
    {
        return default!;
    }

    protected virtual void PreparePageResponse(TResponse response)
    {
    }

    protected virtual void PrepareExportResponse(TResponse response)
    {
        PreparePageResponse(response);
    }

    protected virtual Task PrepareDetailResponseAsync(TEntity entity, TResponse response)
    {
        PreparePageResponse(response);
        return Task.CompletedTask;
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