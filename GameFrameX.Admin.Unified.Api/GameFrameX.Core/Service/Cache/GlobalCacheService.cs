using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Cache.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Extension.Cache;
using GameFrameX.Core.Service.Application;

namespace GameFrameX.Core.Service.Cache;

/// <summary>平台缓存诊断仅管理明确的平台命名空间，不读取应用或会话、授权等未知历史键。</summary>
[PlatformScoped]
[ApiDescriptionSettings(Order = 401)]
public sealed class GlobalCacheService : IAdminApiController
{
    private const string NamespacePrefix = "cache:platform:";
    private readonly ICache _cache;
    private readonly string _prefix;
    private readonly ISqlSugarClient _database;

    public GlobalCacheService(ICache cache, IOptions<CacheOptions> options, ISqlSugarClient database)
    {
        _cache = cache;
        _prefix = options.Value.Prefix;
        _database = database;
    }

    /// <summary>键名检索不包括应用、会话或未分类缓存。</summary>
    [DisplayName("查询平台缓存键")]
    [HttpGet("keyList")]
    [ApiDescriptionSettings(Name = "KeyList")]
    public async Task<List<string>> KeyListAsync()
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalCache/keyList", "GET");
        return Keys(NamespacePrefix);
    }

    /// <summary>指定前缀必须保留完整平台命名空间。</summary>
    [DisplayName("按前缀查询平台缓存")]
    [HttpGet("keysByPrefixKey/{prefixKey}")]
    [ApiDescriptionSettings(Name = "KeysByPrefixKey")]
    public async Task<List<string>> KeysByPrefixKeyAsync([FromRoute] string prefixKey)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalCache/keysByPrefixKey/{prefixKey}", "GET");
        RequireKey(prefixKey);
        return Keys(prefixKey);
    }

    /// <summary>平台权限不能下载应用缓存的值。</summary>
    [DisplayName("读取平台缓存值")]
    [HttpGet("value/{key}")]
    [ApiDescriptionSettings(Name = "Value")]
    public async Task<CacheEntryResponse> ValueAsync([FromRoute] string key)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalCache/value/{key}", "GET");
        RequireKey(key);
        var value = _cache.Get<object>(_prefix + key);
        return new CacheEntryResponse { Key = key, Value = value is null ? JsonElement.Parse("null") : JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(value, JsonSerializerOptions.Default)) };
    }

    /// <summary>删除仅限平台命名空间，不允许空前缀扩大范围。</summary>
    [DisplayName("删除平台缓存")]
    [HttpPost("delete")]
    [ApiDescriptionSettings(Name = "Delete")]
    public async Task<int> DeleteAsync(string key)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalCache/delete");
        RequireKey(key);
        return _cache.Remove(_prefix + key);
    }

    /// <summary>按前缀清理时先限定平台范围。</summary>
    [DisplayName("按前缀删除平台缓存")]
    [HttpPost("deleteByPreKey")]
    [ApiDescriptionSettings(Name = "DeleteByPreKey")]
    public async Task<int> DeleteByPrefixAsync(string prefixKey)
    {
        await MixedScopeReadGuard.RequirePlatformAsync(_database, "api/globalCache/deleteByPreKey");
        RequireKey(prefixKey);
        return _cache.Remove(Keys(prefixKey).Select(key => _prefix + key).ToArray());
    }

    private List<string> Keys(string prefix)
    {
        return _cache.Keys
            .Where(key => key.StartsWith(_prefix + prefix, StringComparison.Ordinal))
            .Select(key => key[_prefix.Length..]).OrderBy(key => key, StringComparer.Ordinal).ToList();
    }

    private static void RequireKey(string key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith(NamespacePrefix, StringComparison.Ordinal)) throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
    }
}