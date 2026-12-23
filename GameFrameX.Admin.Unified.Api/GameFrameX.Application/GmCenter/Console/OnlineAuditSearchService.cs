using GameFrameX.Core.Service.User;
using GameFrameX.Application.Audit.Logging;
using System.ComponentModel;
using GameFrameX.Application.GmCenter.Console.Dto;
using GameFrameX.Application.ServerCenter.Online;
using GameFrameX.Core.Enum;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.Business.Game;
using GameFrameX.Entity.Business.Game.Online;

// S3/C401 断链修复点
namespace GameFrameX.Application.GmCenter.Console;

/// <summary>
/// Online 控制台统一审计检索服务。路由前缀 /api/onlineAuditSearch（change C344 / vault:C9 S8.2）。
/// <para>
/// 三来源实时归并（Admin 侧零事件镜像、零落地表）：Admin 操作日志（<see cref="LogOperationEntity"/>，
/// MonitorLogging 全 action 自动落库）+ Online 审计事件（IOnlineServerClient 实时透传）+ 各域命令事实源表
/// （处罚落账 <see cref="GamePenaltyEntity"/> / 配置灰度 <see cref="GameOnlineConfigRolloutEntity"/>）。
/// 三来源 → 五维统一字段的映射唯一来源是 <see cref="OnlineAuditSourceMap"/>，本 Service 不散落第二套映射。
/// </para>
/// <para>
/// OnlineAuditEvent 来源需要区服上下文，ServerId 提供时才
/// 查询该来源，否则静默跳过（本地两来源仍支持无作用域全量检索）；该来源查询失败按异常原样透传，不软化降级——
/// 审计检索宁可失败不可静默缺源。
/// </para>
/// </summary>
[ApiDescriptionSettings(GameConst.GroupName, Order = 138)]
public class OnlineAuditSearchService : IAdminApiController
{
    /// <summary>
    /// Online 审计事件查询 action 名（mock 先行，联调以 vault C9 详表为准）。
    /// </summary>
    private const string QueryOnlineAuditEventsAction = "query_online_audit_events";

    private readonly SqlSugarRepository<SystemLogOperationEntity> _operationLogRepository;
    private readonly SqlSugarRepository<GamePenaltyEntity> _penaltyRepository;
    private readonly SqlSugarRepository<GameOnlineConfigRolloutEntity> _rolloutRepository;
    private readonly IOnlineServerClient _onlineServerClient;
    private readonly OnlineScopeContextFactory _scopeContextFactory;

    /// <summary>
    /// Online 控制台统一审计检索服务构造函数。
    /// </summary>
    public OnlineAuditSearchService(
        SqlSugarRepository<SystemLogOperationEntity> operationLogRepository,
        SqlSugarRepository<GamePenaltyEntity> penaltyRepository,
        SqlSugarRepository<GameOnlineConfigRolloutEntity> rolloutRepository,
        IOnlineServerClient onlineServerClient,
        OnlineScopeContextFactory scopeContextFactory)
    {
        _operationLogRepository = operationLogRepository;
        _penaltyRepository = penaltyRepository;
        _rolloutRepository = rolloutRepository;
        _onlineServerClient = onlineServerClient;
        _scopeContextFactory = scopeContextFactory;
    }

    /// <summary>
    /// 本地按时间倒序、主键升序在数据库续读。远端声明跨页时间降序时，读过归并窗口的末秒即可停止；未声明时读取至耗尽。
    /// </summary>
    /// <param name="input">五维过滤（操作者/对象/作用域/命令类型/时间窗）+ keyset 游标 + 页大小。</param>
    /// <returns>统一审计行（OccurredAt 倒序）+ 下一页游标；HasMore=false 即翻尽。</returns>
    [HttpPost("page")]
    [ApiDescriptionSettings(Name = "Page")]
    [DisplayName("统一审计检索分页")]
    [GameFrameX.Core.Authorization.ApplicationReadAction]
    public async Task<PageOnlineAuditSearchResponse> PageAsync(PageOnlineAuditSearchRequest input)
    {
        var applicationId = await GameFrameX.Core.Service.Application.ApplicationReadGuard.RequireAsync(_operationLogRepository.Context, "api/onlineAuditSearch/page");
        var cursor = ResolveCursor(input.Cursor);
        var cursorSeconds = cursor?.Time;

        var candidates = new List<OnlineAuditSearchEntryResponse>();
        candidates.AddRange(await QueryAdminOperationSourceAsync(input, cursorSeconds, applicationId));
        candidates.AddRange(await QueryDomainCommandSourceAsync(input, cursorSeconds, applicationId));
        candidates.AddRange(await QueryOnlineAuditEventSourceAsync(input, cursorSeconds, candidates));

        var ordered = candidates
            // 统一 keyset 兜底：A/C 来源的 SQL 预筛与 B 来源的线缆 EndTime 下推都是优化，
            // 归并处按时间、来源和稳定行键续读，同一秒内可连续翻页。
            .Where(entry => IsAfter(entry, cursor) && MatchesFilters(entry, input))
            .OrderByDescending(entry => entry.OccurredAt).ThenBy(entry => entry.SortKey, StringComparer.Ordinal)
            .ToList();
        var hasMore = ordered.Count > input.PageSize;
        var page = hasMore ? ordered.Take(input.PageSize).ToList() : ordered;
        return new PageOnlineAuditSearchResponse
        {
            Items = page,
            NextCursor = hasMore && page.Count > 0 ? (page[^1].OccurredAt != ordered[page.Count].OccurredAt ? page[^1].OccurredAt.ToString() : $"{page[^1].OccurredAt}:{page[^1].SortKey}") : null,
            HasMore = hasMore,
        };
    }

    /// <summary>
    /// 复合游标携带秒值和同秒续读键，兼容历史纯秒游标。
    /// </summary>
    private sealed record SearchCursor(long Time, string? Key);
    private static SearchCursor? ResolveCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) { return null; }
        var parts = cursor.Split(':', 2);
        if (!long.TryParse(parts[0], out var time) || parts.Length == 2 && parts[1].Length == 0)
            { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
        if (parts.Length == 2)
        {
            var key = parts[1];
            if (key.Length < 2 || !"ABCD".Contains(key[0])
                || key[0] != 'B' && (key.Length != 21 || !long.TryParse(key.AsSpan(1), out var id) || id.ToString("D20") != key[1..]))
                { throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed); }
        }
        return new SearchCursor(time, parts.Length == 2 ? parts[1] : null);
    }

    private static bool IsAfter(OnlineAuditSearchEntryResponse entry, SearchCursor? cursor) =>
        cursor == null || entry.OccurredAt < cursor.Time
        || entry.OccurredAt == cursor.Time && cursor.Key != null && string.CompareOrdinal(entry.SortKey, cursor.Key) > 0;

    /// <summary>
    /// A 来源：Admin 操作日志。时间窗 / 操作者账号 / 目标值出现（RequestParam LIKE 预筛）SQL 下推，
    /// 目标标识精确值与作用域维度经 <see cref="OnlineAuditSourceMap"/> 提取后在内存过滤兜底。
    /// </summary>
    private async Task<List<OnlineAuditSearchEntryResponse>> QueryAdminOperationSourceAsync(PageOnlineAuditSearchRequest input, long? cursorSeconds, long applicationId)
    {
        // 平台事件与未知历史事件不进入应用检索；敏感载荷必须同时持有来源模块读取权。
        var candidates = await _operationLogRepository.Context.Queryable<LogOperationEntity>()
            .Where(row => row.ApplicationId == applicationId && row.EventScope == "Application" && row.IsDeleted == false)
            .Select(row => row.SourceModule).Distinct().ToListAsync();
        var modules = await GameFrameX.Core.Service.Application.MixedScopeReadGuard.ReadableSourcesAsync(_operationLogRepository.Context, applicationId, candidates);
        var query = _operationLogRepository.Context.Queryable<LogOperationEntity>()
            .Where(AuditActorVisibility.For<LogOperationEntity>(_operationLogRepository.Context, new CurrentUserContext(new HttpContextAccessor())))
            .Where(row => row.ApplicationId == applicationId && row.EventScope == "Application" && row.IsDeleted == false)
            .Where(row => modules.Contains(row.SourceModule));
        return await QueryOperationLogsAsync(query, input, cursorSeconds);
    }

    private static async Task<List<OnlineAuditSearchEntryResponse>> QueryOperationLogsAsync<T>(ISugarQueryable<T> query, PageOnlineAuditSearchRequest input, long? cursorSeconds)
        where T : LogOperationFields, new()
    {
        var filtered = query
                         .WhereIF(input.StartTime.HasValue, u => (u.LogDateTime ?? u.CreatedTime) >= input.StartTime.Value)
                         .WhereIF(input.EndTime.HasValue, u => (u.LogDateTime ?? u.CreatedTime) <= input.EndTime.Value)
                         .WhereIF(cursorSeconds.HasValue, u => (u.LogDateTime ?? u.CreatedTime) <= cursorSeconds.Value)
                         .WhereIF(!string.IsNullOrWhiteSpace(input.TargetPlayerId), u => (u.RequestParam ?? string.Empty).Contains(input.TargetPlayerId))
                         .OrderByDescending(u => u.LogDateTime ?? u.CreatedTime)
                         .OrderBy(u => u.Id);
        return await ScanAsync(filtered, OnlineAuditSourceMap.FromAdminOperation, input, 'A',
            (q, time, id) => q.Where(row => (row.LogDateTime ?? row.CreatedTime) < time || ((row.LogDateTime ?? row.CreatedTime) == time && row.Id > id)));
    }

    /// <summary>
    /// B 来源：Online 审计事件实时透传。仅 ServerId 提供（Online 调用硬前置）时参与，否则返回空集。
    /// <para>
    /// 以游标秒值为闭区间终点，沿 Online 原生游标读取候选，保证同秒记录完整。事件作用域取已验证的查询区服。
    /// </para>
    /// </summary>
    private async Task<List<OnlineAuditSearchEntryResponse>> QueryOnlineAuditEventSourceAsync(PageOnlineAuditSearchRequest input, long? cursorSeconds, List<OnlineAuditSearchEntryResponse> local)
    {
        if (!input.ServerId.HasValue)
        {
            // 作用域未锚定：本地两来源仍全量检索，本来源静默跳过（非错误）。
            return new List<OnlineAuditSearchEntryResponse>();
        }

        var scope = await _scopeContextFactory.CreateAsync(input.ServerId.Value, "audit-search");
        var mapped = new List<OnlineAuditSearchEntryResponse>();
        var visited = new HashSet<string>();
        var cursor = ResolveCursor(input.Cursor);
        string? remoteCursor = null;
        do
        {
            var data = await _onlineServerClient.PostAsync<OnlineAuditEventQueryResultResponse>(QueryOnlineAuditEventsAction, new OnlineAuditEventQueryRequest
            {
                OperatorId = input.Operator,
                TargetPlayerId = input.TargetPlayerId,
                CommandKind = input.CommandKind,
                StartTime = input.StartTime,
                EndTime = ResolveOnlineWindowEnd(input.EndTime, cursorSeconds),
                Cursor = remoteCursor,
                PageSize = input.PageSize + 1,
            }, scope);

            foreach (var entry in data.Items.Select(OnlineAuditSourceMap.FromOnlineAuditEvent))
            {
                entry.ServerId = input.ServerId;
                if (IsAfter(entry, cursor) && MatchesFilters(entry, input)) { mapped.Add(entry); }
            }
            mapped = mapped.OrderByDescending(entry => entry.OccurredAt).ThenBy(entry => entry.SortKey, StringComparer.Ordinal)
                .DistinctBy(entry => entry.SortKey).Take(input.PageSize + 1).ToList();
            if (!data.HasMore) { break; }
            if (data.DescendingTime && data.Items.Count > 0)
            {
                var window = local.Concat(mapped).OrderByDescending(entry => entry.OccurredAt).Take(input.PageSize + 1).ToList();
                if (window.Count > input.PageSize && data.Items[^1].OccurredAt < window[^1].OccurredAt) { break; }
            }
            remoteCursor = data.NextCursor;
            if (string.IsNullOrEmpty(remoteCursor) || !visited.Add(remoteCursor))
                { throw new InvalidDataException("在线审计来源返回无效游标"); }
        } while (true);
        return mapped;
    }

    /// <summary>
    /// Online 事件查询包括游标所在秒，以稳定行键续读该秒内的其余记录，
    /// 与显式 EndTime 同时存在时取更早者。
    /// </summary>
    private static long? ResolveOnlineWindowEnd(long? endTime, long? cursorSeconds)
    {
        if (!cursorSeconds.HasValue)
        {
            return endTime;
        }

        var cursorTime = cursorSeconds.Value;
        if (!endTime.HasValue)
        {
            return cursorTime;
        }

        return Math.Min(endTime.Value, cursorTime);
    }

    /// <summary>
    /// C 来源：各域命令事实源表（处罚落账 + 配置灰度发布记录），只读查询。作用域 / 时间 / 目标（处罚表可精确）SQL 下推。
    /// </summary>
    private async Task<List<OnlineAuditSearchEntryResponse>> QueryDomainCommandSourceAsync(PageOnlineAuditSearchRequest input, long? cursorSeconds, long applicationId)
    {
        var canReadPenalties = await OperationsReadAuthorization.CanReadAsync(_penaltyRepository.Context, applicationId, "api/gamePenalty/page");
        var canReadRollouts = await OperationsReadAuthorization.CanReadAsync(_rolloutRepository.Context, applicationId, "api/gameOnlineConfigRollout/page");
        var penalties = _penaltyRepository.AsQueryable()
                          .Where(u => canReadPenalties && u.ApplicationId == applicationId && u.IsDeleted == false)
                          .WhereIF(input.ServerId.HasValue, u => u.AreaId == input.ServerId.Value)
                          .WhereIF(!string.IsNullOrWhiteSpace(input.TargetPlayerId), u => u.TargetId == input.TargetPlayerId)
                          .WhereIF(input.StartTime.HasValue, u => u.CreatedTime >= input.StartTime.Value)
                          .WhereIF(input.EndTime.HasValue, u => u.CreatedTime <= input.EndTime.Value)
                          .WhereIF(cursorSeconds.HasValue, u => u.CreatedTime <= cursorSeconds.Value)
                          .OrderByDescending(u => u.CreatedTime)
                          .OrderBy(u => u.Id);

        var rollouts = GameFrameX.Core.Service.Application.ApplicationReadQuery.Apply(_rolloutRepository.AsQueryable(), applicationId)
                         .Where(u => canReadRollouts)
                         .WhereIF(input.ServerId.HasValue, u => u.ServerId == input.ServerId.Value)
                         .WhereIF(input.StartTime.HasValue, u => u.PublishedTime >= input.StartTime.Value)
                         .WhereIF(input.EndTime.HasValue, u => u.PublishedTime <= input.EndTime.Value)
                         .WhereIF(cursorSeconds.HasValue, u => u.PublishedTime <= cursorSeconds.Value)
                         .OrderByDescending(u => u.PublishedTime)
                         .OrderBy(u => u.Id);

        var entries = await ScanAsync(penalties, OnlineAuditSourceMap.FromPenaltyRecord, input, 'C',
            (q, time, id) => q.Where(row => row.CreatedTime < time || (row.CreatedTime == time && row.Id > id)));
        entries.AddRange(await ScanAsync(rollouts, OnlineAuditSourceMap.FromConfigRolloutRecord, input, 'D',
            (q, time, id) => q.Where(row => row.PublishedTime < time || (row.PublishedTime == time && row.Id > id))));
        return entries;
    }

    private static async Task<List<OnlineAuditSearchEntryResponse>> ScanAsync<T>(ISugarQueryable<T> query,
        Func<T, OnlineAuditSearchEntryResponse> map, PageOnlineAuditSearchRequest input, char source,
        Func<ISugarQueryable<T>, long, long, ISugarQueryable<T>> after)
    {
        var cursor = ResolveCursor(input.Cursor);
        var matches = new List<OnlineAuditSearchEntryResponse>();
        var size = Math.Max(64, input.PageSize + 1);
        var batch = query.Clone();
        if (cursor != null)
        {
            // 同秒内较早来源已耗尽，较晚来源从头读取；同一来源仅取严格较大的主键。
            var id = cursor.Key == null || source < cursor.Key[0] ? long.MaxValue
                : source > cursor.Key[0] ? long.MinValue : long.Parse(cursor.Key[1..]);
            batch = after(batch, cursor.Time, id);
        }
        while (matches.Count <= input.PageSize)
        {
            var rows = await batch.Take(size).ToListAsync();
            matches.AddRange(rows.Select(map).Where(entry => IsAfter(entry, cursor) && MatchesFilters(entry, input)));
            if (rows.Count < size) { break; }
            var last = map(rows[^1]);
            batch = after(query.Clone(), last.OccurredAt, long.Parse(last.SortKey[1..]));
        }
        return matches;
    }

    /// <summary>
    /// 五维统一过滤（对象维度兜底：SQL 预筛只能缩小超集，精确命中以映射后的统一字段为准）。
    /// <para>操作者 / 命令类型为 substring（忽略大小写）匹配；目标对象为精确匹配（Id 语义）；作用域为相等匹配。</para>
    /// </summary>
    private static bool MatchesFilters(OnlineAuditSearchEntryResponse entry, PageOnlineAuditSearchRequest input)
    {
        if (!string.IsNullOrWhiteSpace(input.Operator) && !entry.OperatorIdentifier.Contains(input.Operator, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(input.TargetPlayerId) && !string.Equals(entry.TargetPlayerIdentifier, input.TargetPlayerId, StringComparison.Ordinal))
        {
            return false;
        }

        if (input.ServerId.HasValue && entry.ServerId != input.ServerId.Value)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(input.CommandKind) && !entry.CommandType.Contains(input.CommandKind, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}
