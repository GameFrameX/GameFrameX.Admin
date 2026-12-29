using System.Collections.Concurrent;
using System.Reflection;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 管理端分页排序的唯一实现：按输出类型的属性名白名单生成 ORDER BY。
/// </summary>
/// <remarks>
/// 排序字段只接受输出类型的属性名（忽略大小写），SQL 中只写规范属性名、绝不回显调用方原文：
/// SqlSugar 的字符串 OrderBy 只做黑名单检查，直接拼接请求值会形成注入面。
/// 字段为空或未命中时回退默认字段降序，与 <c>BasePageRequest.OrderBy</c> 的契约一致。
/// 查询须先投影为输出类型再排序，这样列名恒为属性名，不依赖实体列名映射。
/// </remarks>
public static class PageOrdering
{
    /// <summary>通用默认排序字段：创建时间。</summary>
    public const string DefaultSortField = "CreatedTime";

    /// <summary>次序键：主排序字段同值时按主键降序。创建时间是时间戳，同一时刻写入的记录没有它则跨页顺序不稳定。</summary>
    public const string TieBreakerField = "Id";

    private static readonly ConcurrentDictionary<Type, HashSet<string>> OutputProperties = new();

    /// <summary>对已投影为 <typeparamref name="T"/> 的查询应用分页排序。</summary>
    /// <param name="query">投影后的查询；排序字段按 <typeparamref name="T"/> 的属性名解析。</param>
    /// <param name="orderBy">排序字段名，<typeparamref name="T"/> 的属性名，忽略大小写；为空回退默认字段。</param>
    /// <param name="descending">是否降序；仅在 <paramref name="orderBy"/> 命中属性时生效。</param>
    /// <param name="defaultField">默认排序字段，必须是 <typeparamref name="T"/> 的属性名。</param>
    /// <exception cref="ArgumentException"><paramref name="defaultField"/> 不是 <typeparamref name="T"/> 的属性名。</exception>
    public static ISugarQueryable<T> ApplyPageOrder<T>(this ISugarQueryable<T> query, string? orderBy, bool descending,
        string defaultField = DefaultSortField)
    {
        return query.OrderBy(BuildPageOrder(typeof(T), orderBy, descending, defaultField));
    }

    /// <summary>生成 ORDER BY 表达式，字段名只来自 <paramref name="output"/> 的属性名。</summary>
    /// <param name="output">分页输出类型，列名与属性名一致。</param>
    /// <param name="orderBy">请求的排序字段名；为空或不是属性名时回退默认字段。</param>
    /// <param name="descending">是否降序；回退默认字段时恒为降序。</param>
    /// <param name="defaultField">默认排序字段，必须是 <paramref name="output"/> 的属性名，否则视为编程错误。</param>
    /// <exception cref="ArgumentException"><paramref name="defaultField"/> 不是 <paramref name="output"/> 的属性名。</exception>
    public static string BuildPageOrder(Type output, string? orderBy, bool descending, string defaultField = DefaultSortField)
    {
        var properties = OutputProperties.GetOrAdd(output, static type =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => property.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase));
        var requested = Resolve(properties, orderBy);
        var field = requested ?? Resolve(properties, defaultField)
                    ?? throw new ArgumentException($"排序字段 {defaultField} 不是 {output.Name} 的属性名", nameof(defaultField));
        var direction = requested != null && !descending ? "ASC" : "DESC";
        return properties.Contains(TieBreakerField) && !string.Equals(field, TieBreakerField, StringComparison.OrdinalIgnoreCase)
            ? $"{field} {direction}, {TieBreakerField} DESC"
            : $"{field} {direction}";
    }

    private static string? Resolve(HashSet<string> properties, string? name)
    {
        return !string.IsNullOrEmpty(name) && properties.TryGetValue(name, out var canonical) ? canonical : null;
    }
}
