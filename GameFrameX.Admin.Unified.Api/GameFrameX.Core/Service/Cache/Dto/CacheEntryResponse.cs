namespace GameFrameX.Core.Service.Cache.Dto;

/// <summary>诊断响应以明确 JSON 字段承载缓存值，不授予缓存所属业务的访问权。</summary>
public sealed class CacheEntryResponse
{
    public string Key { get; set; } = string.Empty;
    public JsonElement Value { get; set; }
}
