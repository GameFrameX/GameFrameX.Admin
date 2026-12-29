using GameFrameX.Foundation.Json;
using GameFrameX.Core.Service.Cache.Dto;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Extension.Cache;

namespace GameFrameX.Core.Service.Cache;

/// <summary>
/// 系统缓存服务
/// </summary>
[ApiDescriptionSettings(Order = 400)]
public class SystemCacheService : IAdminApiController
{
    private readonly ICache _cache;
    private readonly CacheOptions _cacheOptions;

    public SystemCacheService(ICache cache, IOptions<CacheOptions> cacheOptions)
    {
        _cache = cache;
        _cacheOptions = cacheOptions.Value;
    }

    /// <summary>
    /// 获取缓存键名集合
    /// </summary>
    /// <returns></returns>
    [DisplayName("获取缓存键名集合")]
    [ApiDescriptionSettings(Name = "KeyList")]
    [HttpGet]
    public async Task<List<string>> GetKeyListAsync()
    {
        var prefix = await RequireCacheScopeAsync("keyList", "GET");
        return await VisibleKeysAsync(prefix);
    }

    /// <summary>
    /// 增加缓存
    /// </summary>
    /// <param name="key"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    [NonAction]
    public bool Set(string key, object value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        return _cache.Set($"{_cacheOptions.Prefix}{key}", value);
    }

    /// <summary>
    /// 增加缓存并设置过期时间
    /// </summary>
    /// <param name="key"></param>
    /// <param name="value"></param>
    /// <param name="expire"></param>
    /// <returns></returns>
    [NonAction]
    public bool Set(string key, object value, TimeSpan expire)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        return _cache.Set($"{_cacheOptions.Prefix}{key}", value, expire);
    }

    /// <summary>
    /// 获取缓存
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="key"></param>
    /// <returns></returns>
    [NonAction]
    public T Get<T>(string key)
    {
        return _cache.Get<T>($"{_cacheOptions.Prefix}{key}");
    }

    /// <summary>
    /// 删除缓存
    /// </summary>
    /// <param name="key"></param>
    /// <returns></returns>
    [NonAction]
    public int Remove(string key)
    {
        return _cache.Remove($"{_cacheOptions.Prefix}{key}");
    }

    /// <summary>
    /// 检查缓存是否存在
    /// </summary>
    /// <param name="key">键</param>
    /// <returns></returns>
    [NonAction]
    public bool ExistKey(string key)
    {
        return _cache.ContainsKey($"{_cacheOptions.Prefix}{key}");
    }

    /// <summary>
    /// 根据键名前缀删除缓存
    /// </summary>
    /// <param name="prefixKey">键名前缀</param>
    /// <returns></returns>
    [NonAction]
    public int RemoveByPrefixKey(string prefixKey)
    {
        var delKeys = _cache.Keys.Where(u => u.StartsWith($"{_cacheOptions.Prefix}{prefixKey}")).ToArray();

        return _cache.Remove(delKeys);
    }

    /// <summary>
    /// 根据键名前缀获取键名集合
    /// </summary>
    /// <param name="prefixKey">键名前缀</param>
    /// <returns></returns>
    [DisplayName("根据键名前缀获取键名集合")]
    [ApiDescriptionSettings(Name = "KeysByPrefixKey")]
    [HttpGet("keysByPrefixKey/{prefixKey}")]
    public async Task<List<string>> GetKeysByPrefixKeyAsync([FromRoute] string prefixKey)
    {
        var prefix = await RequireCacheScopeAsync("keysByPrefixKey/{prefixKey}", "GET");
        RequirePrefix(prefix, prefixKey);
        return await VisibleKeysAsync(prefixKey);
    }

    /// <summary>
    /// 获取缓存值
    /// </summary>
    /// <param name="key"></param>
    /// <returns></returns>
    [DisplayName("获取缓存值")]
    [ApiDescriptionSettings(Name = "Value")]
    [HttpGet("value/{key}")]
    public async Task<CacheEntryResponse> GetValueAsync([FromRoute] string key)
    {
        var prefix = await RequireCacheScopeAsync("value/{key}", "GET");
        RequirePrefix(prefix, key);
        await RequireCacheSourceAsync(prefix, key);
        var value = _cache.Get<object>($"{_cacheOptions.Prefix}{key}");
        return new CacheEntryResponse { Key = key, Value = value is null ? JsonElement.Parse("null") : JsonElement.Parse(JsonHelper.SerializeToUtf8Bytes(value, JsonSerializerOptions.Default)) };
    }

    /// <summary>
    /// 获取或添加缓存，在数据不存在时执行委托请求数据
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="key"></param>
    /// <param name="callback"></param>
    /// <param name="expire">过期时间，单位秒</param>
    /// <returns></returns>
    [NonAction]
    public T GetOrAdd<T>(string key, Func<string, T> callback, int expire = -1)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
#pragma warning disable CS8603 // 缓存未命中时返回 default(T) 是接口契约的合法语义
            return default;
#pragma warning restore CS8603
        }

        return _cache.GetOrAdd($"{_cacheOptions.Prefix}{key}", callback, expire);
    }

    /// <summary>管理端只允许显式应用及来源模块命名空间，不暴露会话、授权和未知历史缓存。</summary>
    [DisplayName("删除应用缓存")]
    [ApiDescriptionSettings(Name = "Delete")]
    [HttpPost]
    public async Task<int> DeleteAsync(string key)
    {
        var prefix = await RequireCacheScopeAsync("delete", "POST");
        RequirePrefix(prefix, key);
        await RequireCacheSourceAsync(prefix, key);
        return Remove(key);
    }

    /// <summary>前缀清理仅删除当前应用仍有来源读权的缓存，不能越过应用边界。</summary>
    [DisplayName("按前缀删除应用缓存")]
    [ApiDescriptionSettings(Name = "DeleteByPreKey")]
    [HttpPost]
    public async Task<int> DeleteByPrefixAsync(string prefixKey)
    {
        var prefix = await RequireCacheScopeAsync("deleteByPreKey", "POST");
        RequirePrefix(prefix, prefixKey);
        var keys = await VisibleKeysAsync(prefixKey);
        return _cache.Remove(keys.Select(key => $"{_cacheOptions.Prefix}{key}").ToArray());
    }

    private static ISqlSugarClient Database => new HttpContextAccessor().HttpContext!.RequestServices.GetRequiredService<ISqlSugarClient>();

    private static async Task<string> RequireCacheScopeAsync(string action, string method)
    {
        var context = new HttpContextAccessor().HttpContext;
        // 参数路由按 MVC 已匹配的模板授权，禁止把任意键片段当作动作。
        var route = context?.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.AttributeRouteInfo?.Template
            ?? $"api/systemCache/{action}";
        var applicationId = await ApplicationReadGuard.RequireAsync(Database, route, method);
        return $"cache:app:{applicationId}:";
    }

    private static void RequirePrefix(string prefix, string key)
    {
        if (string.IsNullOrEmpty(key) || !key.StartsWith(prefix, StringComparison.Ordinal))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
    }

    private static async Task RequireCacheSourceAsync(string prefix, string key)
    {
        var source = key[prefix.Length..].Split(':')[0];
        var applicationId = long.Parse(prefix.Split(':')[2]);
        await MixedScopeReadGuard.RequireSourceAsync(Database, applicationId, source, false);
    }

    private async Task<List<string>> VisibleKeysAsync(string prefix)
    {
        var keys = _cache.Keys.Where(key => key.StartsWith($"{_cacheOptions.Prefix}{prefix}", StringComparison.Ordinal))
            .Select(key => key[_cacheOptions.Prefix.Length..]).ToList();
        var applicationId = ApplicationAuthorizationService.ReadRequestedApplicationId(new HttpContextAccessor().HttpContext!.Request)!.Value;
        var scope = $"cache:app:{applicationId}:";
        var sources = keys.Select(key => key[scope.Length..].Split(':')[0]);
        var allowed = await MixedScopeReadGuard.ReadableSourcesAsync(Database, applicationId, sources);
        return keys.Where(key => allowed.Contains(key[scope.Length..].Split(':')[0])).OrderBy(key => key, StringComparer.Ordinal).ToList();
    }
}