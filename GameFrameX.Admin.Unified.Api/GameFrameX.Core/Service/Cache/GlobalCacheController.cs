using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Cache.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Cache;

[PlatformScoped]
public sealed class GlobalCacheController : BaseController
{
    private readonly GlobalCacheService _service;

    public GlobalCacheController(GlobalCacheService service)
    {
        _service = service;
    }

    /// <summary>键名检索不包括应用、会话或未分类缓存。</summary>
    [HttpGet]
    [DisplayName("查询平台缓存键")]
    public Task<List<string>> KeyListAsync()
    {
        return _service.KeyListAsync();
    }

    /// <summary>指定前缀必须保留完整平台命名空间。</summary>
    [HttpGet("{prefixKey}")]
    [DisplayName("按前缀查询平台缓存")]
    public Task<List<string>> KeysByPrefixKeyAsync([FromRoute] string prefixKey)
    {
        return _service.KeysByPrefixKeyAsync(prefixKey);
    }

    /// <summary>平台权限不能下载应用缓存的值。</summary>
    [HttpGet("{key}")]
    [DisplayName("读取平台缓存值")]
    public Task<CacheEntryResponse> ValueAsync([FromRoute] string key)
    {
        return _service.ValueAsync(key);
    }

    /// <summary>删除仅限平台命名空间，不允许空前缀扩大范围。</summary>
    [HttpPost]
    [DisplayName("删除平台缓存")]
    public Task<int> DeleteAsync([FromQuery] string key)
    {
        return _service.DeleteAsync(key);
    }

    /// <summary>按前缀清理时先限定平台范围。</summary>
    [ActionName("deleteByPreKey")]
    [HttpPost]
    [DisplayName("按前缀删除平台缓存")]
    public Task<int> DeleteByPrefixAsync([FromQuery] string prefixKey)
    {
        return _service.DeleteByPrefixAsync(prefixKey);
    }
}
