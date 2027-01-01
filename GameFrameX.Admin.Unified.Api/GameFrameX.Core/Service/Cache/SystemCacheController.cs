using GameFrameX.Core.Service;
using GameFrameX.Core.Service.Cache.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Cache;

public sealed class SystemCacheController : BaseController
{
    private readonly SystemCacheService _service;

    public SystemCacheController(SystemCacheService service)
    {
        _service = service;
    }

    /// <summary>获取缓存键名集合</summary>
    [ActionName("keyList")]
    [HttpGet]
    [DisplayName("获取缓存键名集合")]
    public Task<List<string>> GetKeyListAsync()
    {
        return _service.GetKeyListAsync();
    }

    /// <summary>根据键名前缀获取键名集合</summary>
    /// <param name="prefixKey">键名前缀</param>
    [ActionName("keysByPrefixKey")]
    [HttpGet("{prefixKey}")]
    [DisplayName("根据键名前缀获取键名集合")]
    public Task<List<string>> GetKeysByPrefixKeyAsync([FromRoute] string prefixKey)
    {
        return _service.GetKeysByPrefixKeyAsync(prefixKey);
    }

    /// <summary>获取缓存值</summary>
    /// <param name="key"></param>
    [ActionName("value")]
    [HttpGet("{key}")]
    [DisplayName("获取缓存值")]
    public Task<CacheEntryResponse> GetValueAsync([FromRoute] string key)
    {
        return _service.GetValueAsync(key);
    }

    /// <summary>管理端只允许显式应用及来源模块命名空间，不暴露会话、授权和未知历史缓存。</summary>
    [HttpPost]
    [DisplayName("删除应用缓存")]
    public Task<int> DeleteAsync([FromQuery] string key)
    {
        return _service.DeleteAsync(key);
    }

    /// <summary>前缀清理仅删除当前应用仍有来源读权的缓存，不能越过应用边界。</summary>
    [ActionName("deleteByPreKey")]
    [HttpPost]
    [DisplayName("按前缀删除应用缓存")]
    public Task<int> DeleteByPrefixAsync([FromQuery] string prefixKey)
    {
        return _service.DeleteByPrefixAsync(prefixKey);
    }
}
