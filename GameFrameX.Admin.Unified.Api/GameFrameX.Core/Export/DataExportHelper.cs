using System.Collections.Frozen;
using MiniExcelLibs;

namespace GameFrameX.Core.Export;

/// <summary>
/// 通用 Excel 导出工具。按列白名单投影数据行生成 .xlsx 文件结果。
/// </summary>
/// <remarks>
/// 安全规则：
/// 1) 仅输出 <see cref="BuildExcelResultAsync{T}"/> columns 白名单中、且 T 真实存在对应属性的字段；
/// 2) 只导出允许的标量属性，忽略和敏感标记优先于显式授权；
/// 3) 不解析任意 SQL / 表名，仅对已查询入参的内存对象做属性投影。
/// </remarks>
public static class DataExportHelper
{
    /// <summary>
    /// 单次同步全量导出的最大行数上限，避免大数据量阻塞请求；
    /// 超量需求应通过衍生 change 引入异步导出队列 + 下载中心。
    /// </summary>
    public const int MaxExportRows = 10000;

    /// <summary>
    /// 按列白名单投影数据行并生成 Excel 二进制载荷与文件名。
    /// </summary>
    /// <typeparam name="T">行数据类型（通常为实体 Response DTO）。</typeparam>
    /// <param name="rows">已查询并通过权限过滤的数据行。</param>
    /// <param name="columns">前端可见列白名单。</param>
    /// <param name="fileSuffix">文件名后缀（业务名，如「玩家订单」）。</param>
    /// <returns>生成的二进制内容与文件名。</returns>
    public static async Task<ExportedExcelPayload> BuildExcelPayloadAsync<T>(
        IEnumerable<T> rows,
        IReadOnlyList<ExportColumnRequest> columns,
        string fileSuffix)
    {
        var resolvedColumns = ResolveColumns<T>(columns);
        var dictionaryRows = ProjectRows(rows, resolvedColumns);

        using (var stream = new MemoryStream())
        {
            await stream.SaveAsAsync(dictionaryRows, excelType: ExcelType.XLSX);
            var fileName = DateTime.Now.ToString("yyyyMMddHHmm") + fileSuffix + ".xlsx";
            return new ExportedExcelPayload(stream.ToArray(), fileName);
        }
    }

    /// <summary>
    /// 按列白名单投影数据行并生成 Excel 文件结果。
    /// </summary>
    /// <typeparam name="T">行数据类型（通常为实体 Output DTO）。</typeparam>
    /// <param name="rows">已查询并通过权限过滤的数据行。</param>
    /// <param name="columns">前端可见列白名单。</param>
    /// <param name="fileSuffix">文件名后缀（业务名，如「业务渠道定义」）。</param>
    /// <returns>可直接返回的 .xlsx FileStreamResult。</returns>
    public static async Task<IActionResult> BuildExcelResultAsync<T>(
        IEnumerable<T> rows,
        IReadOnlyList<ExportColumnRequest> columns,
        string fileSuffix)
    {
        var payload = await BuildExcelPayloadAsync(rows, columns, fileSuffix);
        return BuildFileStreamResult(payload);
    }

    /// <summary>
    /// 将已生成的 Excel 载荷包装为标准下载流结果。
    /// </summary>
    public static FileStreamResult BuildFileStreamResult(ExportedExcelPayload payload)
    {
        return new FileStreamResult(new MemoryStream(payload.Bytes, false), "application/octet-stream")
        {
            FileDownloadName = payload.FileName
        };
    }

    // 泛型静态初始化保证每种响应类型只扫描一次。列顺序和本地化表头始终取自本次请求。
    private static class ExportMetadata<T>
    {
        internal static readonly FrozenDictionary<string, PropertyInfo> Properties = Build();

        private static FrozenDictionary<string, PropertyInfo> Build()
        {
            var type = typeof(T);
            var policy = type.GetCustomAttribute<ExplicitExportAttribute>();
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
                .GroupBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1)
                .Select(group => group.Single())
                .Where(property => IsAllowed(property, policy))
                .ToFrozenDictionary(property => property.Name, StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsAllowed(PropertyInfo property, ExplicitExportAttribute? policy)
        {
            if (Attribute.IsDefined(property, typeof(ExportSensitiveAttribute), true)
                || Attribute.IsDefined(property, typeof(ExportIgnoreAttribute), true)
                || Attribute.IsDefined(property, typeof(JsonIgnoreAttribute), true))
            {
                return false;
            }

            if (policy != null && !Attribute.IsDefined(property, typeof(ExportableAttribute), true)
                               && !(property.DeclaringType != typeof(T) && policy.InheritedProperties.Contains(property.Name)))
            {
                return false;
            }

            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            return type.IsEnum || type == typeof(Guid) || type == typeof(DateTimeOffset)
                   || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(TimeSpan)
                   || Type.GetTypeCode(type) is >= TypeCode.Boolean and <= TypeCode.String;
        }
    }

    internal static bool HasExportableColumn<T>(IReadOnlyList<ExportColumnRequest>? columns)
    {
        return columns != null && columns.Any(column => column?.Field != null
                                                        && ExportMetadata<T>.Properties.ContainsKey(column.Field));
    }

    private static List<ResolvedExportColumn> ResolveColumns<T>(IReadOnlyList<ExportColumnRequest> columns)
    {
        var byName = ExportMetadata<T>.Properties;
        var resolved = new List<ResolvedExportColumn>();
        if (columns == null)
        {
            return resolved;
        }

        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            if (string.IsNullOrWhiteSpace(column?.Field))
            {
                continue;
            }

            if (!byName.TryGetValue(column.Field, out var property))
                // 非白名单或属性不存在：不输出。
            {
                continue;
            }

            var header = string.IsNullOrWhiteSpace(column.Header) ? property.Name : column.Header;
            if (!seenHeaders.Add(header))
                // 列标题重复时跳过，避免 MiniExcel 字典列冲突。
            {
                continue;
            }

            resolved.Add(new ResolvedExportColumn(property, header));
        }

        return resolved;
    }

    /// <summary>
    /// 将行集合投影为字典集合，按列白名单取值。
    /// </summary>
    private static List<Dictionary<string, object?>> ProjectRows<T>(IEnumerable<T> rows, List<ResolvedExportColumn> columns)
    {
        var list = new List<Dictionary<string, object?>>();
        if (columns.Count == 0)
        {
            return list;
        }

        var source = rows ?? Enumerable.Empty<T>();
        foreach (var row in source)
        {
            var dictionary = new Dictionary<string, object?>(columns.Count, StringComparer.Ordinal);
            foreach (var column in columns)
            {
                dictionary[column.Header] = NormalizeValue(column.Property.GetValue(row));
            }

            list.Add(dictionary);
        }

        return list;
    }

    /// <summary>
    /// 规范化单元格值：枚举导出名称，超出 Excel 15 位有效数字的整数按文本保存。
    /// </summary>
    private static object? NormalizeValue(object? value)
    {
        if (value == null)
        {
            return null;
        }

        if (value is long number && (number >= 1_000_000_000_000_000L || number <= -1_000_000_000_000_000L))
        {
            return number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var type = value.GetType();
        if (type.IsEnum)
        {
            return value.ToString();
        }

        return value;
    }

    private sealed class ResolvedExportColumn
    {
        public ResolvedExportColumn(PropertyInfo property, string header)
        {
            Property = property;
            Header = header;
        }

        public PropertyInfo Property { get; }

        public string Header { get; }
    }
}