using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using GameFrameX.Foundation.Orm.Entity;
using SqlSugar;

namespace GameFrameX.Core.SqlSugar;

/// <summary>
/// 管理端分页排序的唯一实现：按输出类型的属性白名单，用 SqlSugar 表达式树生成排序。
/// </summary>
/// <remarks>
/// 排序字段只接受输出类型的属性名（忽略大小写）：先用反射索引命中真实属性，再用 <see cref="Expression.Property"/> 构造访问器交给
/// <c>OrderBy(expression, OrderByType)</c>，全程不拼接 SQL 文本，请求值不可能进入 SQL。
/// 字段为空或未命中时回退默认字段降序，与 <c>BasePageRequest.OrderBy</c> 的契约一致。
/// 查询须先投影为输出类型再排序；投影 DTO 不参与下划线列名映射，因此 <c>MergeTable()</c> 之后按属性名解析恰好命中投影别名。
/// </remarks>
public static class PageOrdering
{
    /// <summary>通用默认排序字段：创建时间。</summary>
    public const string DefaultSortField = nameof(EntityBase.CreatedTime);

    /// <summary>次序键：主排序字段同值时按主键降序。创建时间是时间戳，同一时刻写入的记录没有它则跨页顺序不稳定。</summary>
    public const string TieBreakerField = nameof(EntityBase.Id);

    private static readonly ConcurrentDictionary<Type, Dictionary<string, PropertyInfo>> OutputProperties = new();

    /// <summary>已确定的排序：主字段与方向，以及可选的次序键（恒降序）。</summary>
    public sealed record PageOrder(PropertyInfo Field, bool Descending, PropertyInfo? TieBreaker);

    /// <summary>对已投影为 <typeparamref name="T"/> 的查询应用分页排序。</summary>
    /// <param name="query">投影后的查询；排序字段按 <typeparamref name="T"/> 的属性名解析。</param>
    /// <param name="orderBy">排序字段名，<typeparamref name="T"/> 的属性名，忽略大小写；为空回退默认字段。</param>
    /// <param name="descending">是否降序；仅在 <paramref name="orderBy"/> 命中属性时生效。</param>
    /// <param name="defaultField">默认排序字段，必须是 <typeparamref name="T"/> 的属性名。</param>
    /// <exception cref="ArgumentException"><paramref name="defaultField"/> 不是 <typeparamref name="T"/> 的属性名。</exception>
    public static ISugarQueryable<T> ApplyPageOrder<T>(this ISugarQueryable<T> query, string? orderBy, bool descending,
        string defaultField = DefaultSortField)
    {
        var order = ResolvePageOrder(typeof(T), orderBy, descending, defaultField);
        query = query.OrderBy(MemberAccessor<T>(order.Field), order.Descending ? OrderByType.Desc : OrderByType.Asc);
        return order.TieBreaker is null ? query : query.OrderBy(MemberAccessor<T>(order.TieBreaker), OrderByType.Desc);
    }

    /// <summary>解析排序决策：请求字段命中属性则按请求方向，否则回退默认字段降序；输出类型有 <see cref="TieBreakerField"/> 且不是主字段时作为次序键。</summary>
    /// <param name="output">分页输出类型。</param>
    /// <param name="orderBy">请求的排序字段名；为空或不是属性名时回退默认字段。</param>
    /// <param name="descending">是否降序；回退默认字段时恒为降序。</param>
    /// <param name="defaultField">默认排序字段，必须是 <paramref name="output"/> 的属性名，否则视为编程错误。</param>
    /// <exception cref="ArgumentException"><paramref name="defaultField"/> 不是 <paramref name="output"/> 的属性名。</exception>
    public static PageOrder ResolvePageOrder(Type output, string? orderBy, bool descending, string defaultField = DefaultSortField)
    {
        var properties = OutputProperties.GetOrAdd(output, CreateIndex);
        var requested = Resolve(properties, orderBy);
        var field = requested ?? Resolve(properties, defaultField)
            ?? throw new ArgumentException($"排序字段 {defaultField} 不是 {output.Name} 的属性名", nameof(defaultField));
        var tieBreaker = Resolve(properties, TieBreakerField);
        return new PageOrder(field, requested is null || descending, tieBreaker == field ? null : tieBreaker);
    }

    private static Dictionary<string, PropertyInfo> CreateIndex(Type type)
    {
        var index = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            index.TryAdd(property.Name, property);
        }

        return index;
    }

    private static PropertyInfo? Resolve(Dictionary<string, PropertyInfo> properties, string? name)
    {
        return !string.IsNullOrEmpty(name) && properties.TryGetValue(name, out var property) ? property : null;
    }

    private static Expression<Func<T, object>> MemberAccessor<T>(PropertyInfo property)
    {
        var row = Expression.Parameter(typeof(T), "row");
        return Expression.Lambda<Func<T, object>>(Expression.Convert(Expression.Property(row, property), typeof(object)), row);
    }
}