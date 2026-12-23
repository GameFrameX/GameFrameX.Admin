using GameFrameX.Entity.Business.Game.App;
using System.Collections.Concurrent;
using GameFrameX.Entity.Enum;
using SqlSugar;

namespace GameFrameX.Client.Api.Services.PackageVersion;

/// <summary>
/// 包名解析服务：将子包包名解析为母包包名，供客户端 Fallback 匹配器与远程配置投放做第 2 轮母包回退。
/// </summary>
/// <remarks>
/// 运行时继承语义（与 <see cref="GameAppPackageEntity.PlatformInheritanceMode"/> 对齐）：
/// <list type="bullet">
/// <item><description><see cref="InheritanceModeEnum.Inherit"/>：子包允许母包回退，参与子包名→母包名映射。</description></item>
/// <item><description><see cref="InheritanceModeEnum.Override"/>：子包自洽配置，不回退母包（Resolve 返回子包原名）。</description></item>
/// <item><description><see cref="InheritanceModeEnum.Disable"/>：显式禁用，不回退母包（Resolve 返回子包原名）。</description></item>
/// </list>
/// 仅纳入 <c>IsEnabled == true</c> 且未软删除的启用分包；禁用子包或禁用母包都不参与回退。
/// 缓存刷新信号为复合值（参与继承的启用分包数量 + 最大更新时间），任一分包的写入、启停、父子关系重指、继承模式切换或母包改名都会触发刷新。
/// </remarks>
public class GameAppPackageResolver
{
    private sealed record PackageKey(long ApplicationId, string PackageName);

    private PackageCache? _cache;
    private readonly ISqlSugarClient _database;

    public GameAppPackageResolver(ISqlSugarClient database)
    {
        _database = database;
    }

    /// <summary>
    /// 启动时调用：加载全量映射 + 记录当前版本号
    /// </summary>
    public async Task InitializeAsync()
    {
        await Task.CompletedTask;
    }

    /// <summary>
    /// 定时调用（每 30 秒）：检查版本号，变化时刷新缓存
    /// </summary>
    public async Task CheckAndRefreshAsync()
    {
        RefreshCacheIfChanged();

        await Task.CompletedTask;
    }

    /// <summary>
    /// 根据服务端登记的唯一启用分包确定应用；缺失、重名或无效归属均不推测默认应用。
    /// </summary>
    /// <remarks>Resolve ownership from a unique enabled server-side package registration.</remarks>
    public long? ResolveApplicationId(string? packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName)) { return null; }
        var owners = _database.Queryable<GameAppPackageEntity>()
            .Where(p => p.PackageName == packageName && p.IsEnabled == true && p.IsDeleted == false)
            .Select(p => p.ApplicationId).Distinct().Take(2).ToList();
        if (owners.Count != 1 || owners[0] <= 0) { return null; }
        var applicationId = owners[0];
        return _database.Queryable<GameFrameX.Entity.Business.ApplicationEntity>()
            .Any(a => a.Id == applicationId && a.IsEnabled == true && a.IsDeleted == false) ? applicationId : null;
    }

    /// <summary>核验签名凭证及可选包名；已明确提供的包名不能改写凭证所属应用。</summary>
    /// <remarks>Validate signed ownership and the optional registered package name.</remarks>
    public async Task<long> RequireApplicationAsync(HttpContext context, string? packageName = null, long? areaId = null)
    {
        var applicationId = await new GameFrameX.Core.Middleware.ApplicationRuntimeResolver(_database).RequireAsync(context, areaId: areaId);
        if (!string.IsNullOrWhiteSpace(packageName) && !await _database.Queryable<GameAppPackageEntity>()
            .AnyAsync(p => p.ApplicationId == applicationId && p.PackageName == packageName && p.IsEnabled == true && p.IsDeleted == false))
            { throw new BadHttpRequestException("分包归属不一致", StatusCodes.Status404NotFound); }
        return applicationId;
    }

    /// <summary>
    /// 按唯一分包归属解析母包，跨应用父子关系不参与回退。
    /// </summary>
    public string Resolve(string sourcePackageName)
    {
        var applicationId = ResolveApplicationId(sourcePackageName);
        return applicationId.HasValue ? Resolve(sourcePackageName, applicationId.Value) : sourcePackageName;
    }

    /// <summary>复用调用方已核验的应用归属查找母包，避免一次请求重复解析归属。</summary>
    internal string Resolve(string sourcePackageName, long applicationId)
    {
        var cache = RefreshCacheIfChanged().Packages;
        return cache.TryGetValue(new PackageKey(applicationId, sourcePackageName), out var masterName)
            ? masterName : sourcePackageName;
    }

    /// <summary>
    /// 从数据库加载映射
    /// </summary>
    private PackageCache RefreshCacheIfChanged()
    {
        var db = _database;
        var signal = GetSignal(db);
        if (_cache is { } existing && existing.Signal == signal)
        {
            return existing;
        }

        var refreshed = RefreshCache(db, signal);
        _cache = refreshed;
        return refreshed;
    }

    private static PackageCache RefreshCache(ISqlSugarClient db, PackageCacheSignal signal)
    {
        // 仅"继承"模式的启用子包才允许母包回退；Override/DisableAsync 与禁用子包不进入映射。
        var children = db.Queryable<GameAppPackageEntity>()
                         .Where(p => p.IsEnabled == true && p.IsDeleted == false)
                         .Where(p => p.ParentPackageId != null)
                         .Where(p => p.PlatformInheritanceMode == InheritanceModeEnum.Inherit)
                         .ToList();

        var masterIds = children.Select(p => p.ParentPackageId!.Value).Distinct().ToList();
        var masters = masterIds.Count > 0
                          ? db.Queryable<GameAppPackageEntity>()
                              .Where(p => p.IsEnabled == true && p.IsDeleted == false)
                              .In(masterIds)
                              .ToList()
                          : new List<GameAppPackageEntity>();

        var cache = new ConcurrentDictionary<PackageKey, string>();
        foreach (var pkg in children)
        {
            var masterName = masters.FirstOrDefault(m => m.Id == pkg.ParentPackageId && m.ApplicationId == pkg.ApplicationId)?.PackageName;
            if (masterName != null)
            {
                cache[new PackageKey(pkg.ApplicationId, pkg.PackageName)] = masterName;
            }
        }

        return new PackageCache(signal, cache);
    }

    /// <summary>
    /// 读取数据库缓存刷新信号：参与继承的启用分包数量 + 最大更新时间。
    /// 参与集 = 启用且未删除、且（有母包 或 自身是母包）的分包，覆盖子包与母包两侧的写入、启停、关系重指与母包改名。
    /// </summary>
    private static PackageCacheSignal GetSignal(ISqlSugarClient db)
    {
        var participantQuery = db.Queryable<GameAppPackageEntity>()
                                 .Where(p => p.IsEnabled == true && p.IsDeleted == false)
                                 .Where(p => p.ParentPackageId != null || p.PackageKind == PackageKindEnum.Master);

        var count = participantQuery.Count();
        var maxUpdateTime = participantQuery.Max<long?>(p => p.UpdateTime) ?? 0L;
        return new PackageCacheSignal(count, maxUpdateTime);
    }

    private readonly struct PackageCacheSignal : IEquatable<PackageCacheSignal>
    {
        public readonly int Count;
        public readonly long MaxUpdateTime;

        public PackageCacheSignal(int count, long maxUpdateTime)
        {
            Count = count;
            MaxUpdateTime = maxUpdateTime;
        }

        public bool Equals(PackageCacheSignal other)
        {
            return Count == other.Count && MaxUpdateTime == other.MaxUpdateTime;
        }

        public override bool Equals(object? obj)
        {
            return obj is PackageCacheSignal other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Count, MaxUpdateTime);
        }

        public static bool operator ==(PackageCacheSignal left, PackageCacheSignal right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(PackageCacheSignal left, PackageCacheSignal right)
        {
            return !left.Equals(right);
        }
    }

    private sealed class PackageCache
    {
        public PackageCache(PackageCacheSignal signal, ConcurrentDictionary<PackageKey, string> packages)
        {
            Signal = signal;
            Packages = packages;
        }

        public PackageCacheSignal Signal { get; }

        public ConcurrentDictionary<PackageKey, string> Packages { get; }
    }
}