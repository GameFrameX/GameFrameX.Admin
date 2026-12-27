using GameFrameX.Foundation.Json;
using GameFrameX.Core.Logging;
using System.Linq.Expressions;
using System.Reflection;
using GameFrameX.Application.Audit.Logging.Dto;
using GameFrameX.Core.Service.User;
using GameFrameX.Foundation.Orm.Entity;
using GameFrameX.Core.Service.Application;
using GameFrameX.Entity.Log;

namespace GameFrameX.Application.Audit.Logging;

/// <summary>
/// 日志查询按事件对象归属分立；范围与来源读权必须在分页、计数及导出前生效。
/// 平台入口仅查询明确 Global 的平台表，应用入口仅查询目标应用的 Application 事件。
/// <typeparamref name="TDto"/> 为统一投影目标。
/// </summary>
/// <typeparam name="TSystemLog">平台日志实体</typeparam>
/// <typeparam name="TLog">应用日志实体</typeparam>
/// <typeparam name="TDto">日志投影 DTO，字段与实体共享基类一致</typeparam>
public abstract class BaseLogService<TSystemLog, TLog, TDto> : IAdminApiController
    where TSystemLog : EntityBase, IApplicationScopedLog, new()
    where TLog : EntityBase, IApplicationScopedLog, new()
    where TDto : class, new()
{
    /// <summary>
    /// 平台日志仓储（主库 system_log_*）
    /// </summary>
    protected readonly SqlSugarRepository<TSystemLog> SystemLogRepository;

    /// <summary>
    /// 应用日志仓储（主库 log_*，不接纳未知历史行）
    /// </summary>
    protected readonly SqlSugarRepository<TLog> LogRepository;

    /// <summary>
    /// 当前登录用户。
    /// </summary>
    protected readonly CurrentUserContext CurrentUserContext;

    /// <summary>
    /// 构造函数
    /// </summary>
    /// <param name="systemLogRepository">平台日志仓储</param>
    /// <param name="logRepository">应用日志仓储</param>
    /// <param name="currentUserContext">当前登录用户</param>
    protected BaseLogService(SqlSugarRepository<TSystemLog> systemLogRepository, SqlSugarRepository<TLog> logRepository, CurrentUserContext currentUserContext)
    {
        SystemLogRepository = systemLogRepository;
        LogRepository = logRepository;
        CurrentUserContext = currentUserContext;
    }

    /// <summary>
    /// 日志显示名称，用于导出文件名等场景
    /// </summary>
    protected abstract string LogDisplayName { get; }

    /// <summary>入口范围由服务类型固定，调用者不能用查询参数切换。</summary>
    protected virtual bool PlatformAudit => false;

    private string ActionRoute(string action) => $"api/{GetType().Name.Replace("Service", string.Empty)}/{action}";

    /// <summary>平台审计入口只读取的事件范围；应用审计入口只读取 <see cref="ApplicationScope"/>。</summary>
    private const string GlobalScope = "Global";
    private const string ApplicationScope = "Application";

    /// <summary>在 SQL 内限定可信事件及来源模块，未知记录不会进入列表或计数。</summary>
    private async Task<ISugarQueryable<TProjection>> ScopedQueryAsync<TProjection>(PageLogRequest input, string action) where TProjection : class, new()
    {
        var range = ConvertToTimestampRange(input);
        if (PlatformAudit)
        {
            await MixedScopeReadGuard.RequirePlatformAsync(SystemLogRepository.Context, ActionRoute(action));
            return QueryFiltered(SystemLogRepository, input, range)
                .Where(log => log.EventScope == GlobalScope && log.ApplicationId == null).Select<TProjection>();
        }
        var applicationId = await ApplicationReadGuard.RequireAsync(LogRepository.Context, ActionRoute(action));
        var sources = await LogRepository.AsQueryable()
            .Where(log => log.EventScope == ApplicationScope && log.ApplicationId == applicationId)
            .Select<string>(log => log.SourceModule!).Distinct().ToListAsync();
        var allowed = await MixedScopeReadGuard.ReadableSourcesAsync(LogRepository.Context, applicationId, sources);
        return QueryFiltered(LogRepository, input, range)
            .Where(log => log.EventScope == ApplicationScope && log.ApplicationId == applicationId)
            .Where(BuildSourceFilter<TLog>(allowed)).Select<TProjection>();
    }

    private static Expression<Func<TEntity, bool>> BuildSourceFilter<TEntity>(string[] sources)
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { typeof(string) },
            Expression.Constant(sources), Expression.Property(row, nameof(GameFrameX.Entity.Log.LogAuditFields.SourceModule)));
        return Expression.Lambda<Func<TEntity, bool>>(contains, row);
    }

    /// <summary>
    /// 可被 <c>SearchKey</c> 模糊匹配的实体列名集合（不区分大小写，OR Contains 关系）。
    /// 子类按各自业务域的文本列声明；默认空集合（基类不直接实例化）。
    /// 仅参与过滤的列名（典型用户搜索列），不纳入 BigString 大字段以避免全表扫描恶化。
    /// </summary>
    protected virtual IReadOnlyCollection<string> SearchableTextColumns { get; } = Array.Empty<string>();

    /// <summary>
    /// 获取日志分页列表
    /// </summary>
    /// <param name="input">分页查询参数</param>
    /// <returns>分页日志列表</returns>
    [SuppressMonitor]
    [DisplayName("获取日志分页列表")]
    [ApiDescriptionSettings(Name = "Page")]
    public virtual async Task<SqlSugarPagedList<TDto>> PageAsync(PageLogRequest input)
    {
        var query = await ScopedQueryAsync<TDto>(input, "page");
        var page = await query.MergeTable().ClearFilter()
                                        .OrderBy(BuildProjectionOrder(input))
                                        .ToPagedListAsync(input.Page, input.PageSize);
        foreach (var item in page.Items)
        {
            RedactSnapshot(item);
        }

        return page;
    }

    private string BuildProjectionOrder(PageLogRequest input)
    {
        // UNION 结果列使用投影属性别名，不能再映射成原表的下划线列名。
        var property = typeof(TDto).GetProperties().FirstOrDefault(candidate =>
            candidate.Name.Equals(input.OrderBy, StringComparison.OrdinalIgnoreCase));
        var propertyName = property?.Name ?? "Id";
        // PostgreSQL provider 默认将 SELECT 投影别名转为小写。
        if (SystemLogRepository.Context.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            propertyName = propertyName.ToLowerInvariant();
        }

        var descending = property == null || input.IsDescending;
        var quotedName = SystemLogRepository.Context.CurrentConnectionConfig.DbType == DbType.MySql
            ? $"`{propertyName}`" : $"\"{propertyName}\"";
        return $"{quotedName} {(descending ? "DESC" : "ASC")}";
    }

    /// <summary>
    /// 清空当前入口内有来源读取权的日志；未知和其他范围记录保留。
    /// </summary>
    /// <returns>清空结果</returns>
    [ApiDescriptionSettings(Name = "Clear")]
    [HttpPost]
    [DisplayName("清空日志")]
    public virtual async Task<bool> ClearAsync()
    {
        if (PlatformAudit)
        {
            await MixedScopeReadGuard.RequirePlatformAsync(SystemLogRepository.Context, ActionRoute("clear"));
            return await SystemLogRepository.AsDeleteable()
                .Where(AuditActorVisibility.For<TSystemLog>(SystemLogRepository.Context, CurrentUserContext))
                .Where(log => log.EventScope == GlobalScope && log.ApplicationId == null).ExecuteCommandAsync() > 0;
        }
        var applicationId = await ApplicationReadGuard.RequireAsync(LogRepository.Context, ActionRoute("clear"));
        var sources = await LogRepository.AsQueryable()
            .Where(log => log.EventScope == ApplicationScope && log.ApplicationId == applicationId)
            .Select<string>(log => log.SourceModule!).Distinct().ToListAsync();
        var allowed = await MixedScopeReadGuard.ReadableSourcesAsync(LogRepository.Context, applicationId, sources);
        if (sources.Any(source => !allowed.Contains(source)))
            { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        return await LogRepository.AsDeleteable()
            .Where(AuditActorVisibility.For<TLog>(LogRepository.Context, CurrentUserContext))
            .Where(log => log.EventScope == ApplicationScope && log.ApplicationId == applicationId)
            .Where(BuildSourceFilter<TLog>(allowed)).ExecuteCommandAsync() > 0;
    }

    /// <summary>
    /// 构建导出用日志查询（按时间范围降序），返回 ExportLogResponse 投影列表。
    /// </summary>
    /// <param name="input">导出参数</param>
    /// <returns>导出 DTO 列表</returns>
    protected async Task<List<ExportLogResponse>> QueryExportListAsync(LogRequest input)
    {
        var pageInput = new PageLogRequest { StartTime = input.StartTime, EndTime = input.EndTime };
        var query = await ScopedQueryAsync<ExportLogResponse>(pageInput, "export");
        var rows = await query.OrderBy(row => row.LogDateTime, OrderByType.Desc).ToListAsync();
        foreach (var row in rows)
        {
            RedactSnapshot(row);
        }

        return rows;
    }

    /// <summary>
    /// 按时间范围与分页参数查询日志，返回 <typeparamref name="TDto"/> 投影分页。
    /// </summary>
    private ISugarQueryable<TLog> QueryFiltered<TLog>(SqlSugarRepository<TLog> repo, PageLogRequest input, LogTimestampRange timestampRange)
        where TLog : EntityBase, new()
    {
        var searchKey = input.SearchKey?.Trim();
        return repo.AsQueryable()
                         .Where(AuditActorVisibility.For<TLog>(repo.Context, CurrentUserContext))
                         .Where(log => log.IsDeleted == false)
                         .WhereIF(input.StartTime.HasValue, u => u.CreatedTime >= timestampRange.StartTimestamp)
                         .WhereIF(input.EndTime.HasValue, u => u.CreatedTime <= timestampRange.EndTimestamp)
                         .WhereIF(!string.IsNullOrWhiteSpace(searchKey) && SearchableTextColumns.Count > 0,
                                  BuildSearchKeyFilter<TLog>(searchKey!));
    }


    private static void RedactSnapshot(object item)
    {
        var snapshot = global::System.Text.Json.Nodes.JsonNode.Parse(SensitiveLogRedactor.Redact(JsonHelper.Serialize(item, global::System.Text.Json.JsonSerializerOptions.Default))!)!;
        foreach (var property in item.GetType().GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)))
        {
            property.SetValue(item, item is GameFrameX.Entity.Log.LogDiffFields && property.Name is "Sql" or "Parameters"
                ? SensitiveLogRedactor.Mask : snapshot[property.Name]?.GetValue<string>());
        }
    }

    /// <summary>
    /// 按 <see cref="SearchableTextColumns"/> 拼接 OR Contains 表达式，用于 SearchKey 模糊匹配。
    /// 表达式树按 <c>u =&gt; u.Col1.Contains(key) OR u.Col2.Contains(key) OR ...</c> 形式构建，
    /// 所有节点均为简单属性访问 + <see cref="string.Contains(string)"/> + 单一 <paramref name="searchKey"/> 参数，
    /// SqlSugar 可正确翻译为 SQL（参考 4952fbe6 修复用户/角色列表 SqlSugar NotSupportedException 的教训：
    /// lambda 内禁止 <c>?? new List</c> 等不可翻译的兜底写法）。
    /// </summary>
    /// <param name="searchKey">已 trim 的非空关键字</param>
    private Expression<Func<TLog, bool>> BuildSearchKeyFilter<TLog>(string searchKey) where TLog : EntityBase, new()
    {
        var parameter = Expression.Parameter(typeof(TLog), "u");
        Expression? body = null;
        var containsMethod = typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;
        var searchKeyConstant = Expression.Constant(searchKey, typeof(string));
        foreach (var columnName in SearchableTextColumns)
        {
            var property = typeof(TLog).GetProperty(columnName, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
            if (property == null || property.PropertyType != typeof(string))
            {
                continue;
            }

            var propertyAccess = Expression.Property(parameter, property);
            // u.Col.Contains(searchKey) —— SqlSugar 对 string.Contains(string) 可翻译；空值由 SQL NULL 语义处理。
            var containsCall = Expression.Call(propertyAccess, containsMethod, searchKeyConstant);
            body = body == null ? containsCall : Expression.OrElse(body, containsCall);
        }

        if (body == null)
        {
            // 防御性：调用方已用 SearchableTextColumns.Count > 0 保护，正常不会命中；命中时退化为恒真避免空表达式导致 LINQ 抛错。
            var fallbackParam = Expression.Parameter(typeof(TLog), "u");
            var trueConstant = Expression.Constant(true, typeof(bool));
            return Expression.Lambda<Func<TLog, bool>>(trueConstant, fallbackParam);
        }

        return Expression.Lambda<Func<TLog, bool>>(body, parameter);
    }

    /// <summary>
    /// 将时间范围转换为时间戳范围
    /// </summary>
    /// <param name="input">包含时间范围的输入参数</param>
    /// <returns>开始时间戳和结束时间戳范围</returns>
    protected LogTimestampRange ConvertToTimestampRange(PageLogRequest input)
    {
        var startTimestamp = input.StartTime ?? 0;
        var endTimestamp = input.EndTime ?? long.MaxValue;
        return new LogTimestampRange(startTimestamp, endTimestamp);
    }

    /// <summary>
    /// 将时间范围转换为时间戳范围（用于导出功能）
    /// </summary>
    /// <param name="input">包含时间范围的输入参数</param>
    /// <returns>开始时间戳和结束时间戳范围</returns>
    protected LogTimestampRange ConvertToTimestampRange(LogRequest input)
    {
        var startTimestamp = input.StartTime ?? 0;
        var endTimestamp = input.EndTime ?? long.MaxValue;
        return new LogTimestampRange(startTimestamp, endTimestamp);
    }
}