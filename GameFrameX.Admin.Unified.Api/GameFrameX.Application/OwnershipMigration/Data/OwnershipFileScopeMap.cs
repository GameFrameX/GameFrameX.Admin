using GameFrameX.Foundation.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameFrameX.Application.OwnershipMigration.Data;

/// <summary>
/// 存量 <c>file_entity</c> 历史行的显式归类映射。
/// <para>
/// 默认空映射严格遵循默认阻断原则：任何未标明范围的历史文件均阻断迁移。
/// 仅当运维通过配置显式提供逐文件归类条目时，才允许将对应文件写入 <c>Application</c>、
/// <c>Platform</c> 或 <c>Self</c>；未覆盖条目、非法值、重复键或多余字段一律拒绝。
/// </para>
/// </summary>
public sealed class OwnershipFileScopeMap
{
    /// <summary>空归类映射：不放行任何未知归属的历史文件。</summary>
    public static OwnershipFileScopeMap Empty { get; } = new(Array.Empty<Entry>());

    /// <summary>按文件主键索引的只读显式归类条目。</summary>
    public IReadOnlyDictionary<long, Entry> Entries { get; }

    /// <summary>校验并冻结显式文件归类映射；任意非法范围、来源模块、所有者或重复主键均抛错。</summary>
    public OwnershipFileScopeMap(IEnumerable<Entry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var map = new Dictionary<long, Entry>();
        foreach (var entry in entries)
        {
            Validate(entry);
            if (!map.TryAdd(entry.FileId, entry))
                { throw new ArgumentException($"MigrationFileScopeMap 包含重复的 fileId：{entry.FileId}。"); }
        }
        Entries = map;
    }

    /// <summary>查找指定历史文件主键的显式归类条目。</summary>
    public bool TryGet(long fileId, out Entry? entry) => Entries.TryGetValue(fileId, out entry);

    /// <summary>
    /// 从配置值加载映射：空值返回 <see cref="Empty"/>；以 <c>{</c> 或 <c>[</c> 开头按 JSON 解析，
    /// 否则必须为已存在的绝对文件路径。
    /// </summary>
    public static OwnershipFileScopeMap Load(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) { return Empty; }
        var trimmed = value.Trim();
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            { return Parse(trimmed); }
        if (!Path.IsPathFullyQualified(trimmed))
            { throw new ArgumentException("MigrationFileScopeMap 文件路径必须为绝对路径。"); }
        if (!File.Exists(trimmed))
            { throw new ArgumentException("MigrationFileScopeMap 指定的文件不存在。"); }
        return Parse(File.ReadAllText(trimmed));
    }

    /// <summary>
    /// 严格解析 JSON 归类映射，支持顶层数组或 <c>{"files":[...]}</c> 对象，拒绝未知属性与非法值。
    /// </summary>
    public static OwnershipFileScopeMap Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            { throw new ArgumentException("MigrationFileScopeMap 内容不能为空。"); }
        try
        {
            using (var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
            }))
            {
                List<EntryPayload>? payloads;
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    payloads = JsonHelper.Deserialize<List<EntryPayload>>(json, JsonSerializerOptionsProvider.PlainCaseInsensitive);
                }
                else { if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var wrapper = JsonHelper.Deserialize<DocumentPayload>(json, JsonSerializerOptionsProvider.PlainCaseInsensitive);
                    if (wrapper?.Files is null)
                        { throw new ArgumentException("MigrationFileScopeMap 对象格式必须包含 files 数组。"); }
                    payloads = wrapper.Files;
                }
                else
                {
                    throw new ArgumentException("MigrationFileScopeMap 必须为 JSON 数组或包含 files 数组的对象。");
                } }

                if (payloads is null)
                    { throw new ArgumentException("MigrationFileScopeMap 无法解析为有效归类列表。"); }

                var parsed = new List<Entry>(payloads.Count);
                foreach (var item in payloads)
                {
                    if (item is null || !item.FileId.HasValue)
                        { throw new ArgumentException("MigrationFileScopeMap 每条记录必须包含正整数 fileId。"); }
                    parsed.Add(new Entry(
                        item.FileId.Value,
                        item.FileScope ?? string.Empty,
                        item.SourceModule ?? string.Empty,
                        item.OwnerUserId,
                        item.ApplicationId));
                }
                return new OwnershipFileScopeMap(parsed);
            }
        }
        catch (JsonException)
        {
            throw new ArgumentException("MigrationFileScopeMap JSON 格式无效或包含未声明字段。");
        }
    }

    /// <summary>校验来源模块标识符，与运行时 <c>MixedScopeReadGuard</c> 的字符规则一致。</summary>
    public static bool IsValidSourceModule(string? sourceModule) =>
        !string.IsNullOrWhiteSpace(sourceModule)
        && sourceModule.Equals(sourceModule.Trim(), StringComparison.Ordinal)
        && sourceModule.All(char.IsAsciiLetterOrDigit);

    private static void Validate(Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.FileId <= 0)
            { throw new ArgumentException($"MigrationFileScopeMap 的 fileId 必须为正整数：{entry.FileId}。"); }
        if (!IsValidSourceModule(entry.SourceModule))
            { throw new ArgumentException($"MigrationFileScopeMap 的 sourceModule 必须为非空 ASCII 字母数字（fileId={entry.FileId}）。"); }

        switch (entry.FileScope)
        {
            case "Application":
                if (entry.OwnerUserId.HasValue)
                    { throw new ArgumentException($"Application 范围文件不允许指定 ownerUserId（fileId={entry.FileId}）。"); }
                if (entry.ApplicationId.HasValue && entry.ApplicationId.Value <= 0)
                    { throw new ArgumentException($"Application 范围文件的 applicationId 必须为正整数（fileId={entry.FileId}）。"); }
                break;
            case "Platform":
                if (entry.SourceModule != "file")
                    { throw new ArgumentException($"Platform 范围文件的 sourceModule 必须为 file（fileId={entry.FileId}）。"); }
                if (entry.OwnerUserId.HasValue || entry.ApplicationId.HasValue)
                    { throw new ArgumentException($"Platform 范围文件不允许指定 ownerUserId 或 applicationId（fileId={entry.FileId}）。"); }
                break;
            case "Self":
                if (entry.SourceModule is not ("avatar" or "signature"))
                    { throw new ArgumentException($"Self 范围文件的 sourceModule 必须为 avatar 或 signature（fileId={entry.FileId}）。"); }
                if (!entry.OwnerUserId.HasValue || entry.OwnerUserId.Value <= 0)
                    { throw new ArgumentException($"Self 范围文件必须提供正整数 ownerUserId（fileId={entry.FileId}）。"); }
                if (entry.ApplicationId.HasValue)
                    { throw new ArgumentException($"Self 范围文件不允许指定 applicationId（fileId={entry.FileId}）。"); }
                break;
            default:
                throw new ArgumentException($"MigrationFileScopeMap 仅允许 Application、Platform 或 Self 范围（fileId={entry.FileId}）。");
        }
    }

    /// <summary>单条经运维显式确认的历史文件归类条目。</summary>
    public sealed record Entry(long FileId, string FileScope, string SourceModule, long? OwnerUserId = null, long? ApplicationId = null);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class DocumentPayload
    {
        public List<EntryPayload>? Files { get; set; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class EntryPayload
    {
        public long? FileId { get; set; }
        public string? FileScope { get; set; }
        public string? SourceModule { get; set; }
        public long? OwnerUserId { get; set; }
        public long? ApplicationId { get; set; }
    }
}
