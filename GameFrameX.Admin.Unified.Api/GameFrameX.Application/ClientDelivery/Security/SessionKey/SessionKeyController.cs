using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.Security.SessionKey.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.Security.SessionKey;

public sealed class SessionKeyController : BaseController
{
    private readonly SessionKeyService _service;

    public SessionKeyController(SessionKeyService service)
    {
        _service = service;
    }

    /// <summary>分页查询会话密钥（元数据，密钥固定脱敏 ******，明文永不回显）。</summary>
    [HttpPost]
    [DisplayName("分页查询会话密钥")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<SessionKeyResponse>> PageAsync([FromBody] PageSessionKeyRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>
    /// 新增会话密钥：服务端随机生成 Kid + AES 密钥明文，响应一次性回显。
    ///
    /// 适合为同一应用并行放置多把 key（多版本客户端各持一把互不影响）；多版本客户端共用主库密钥环。
    /// </summary>
    [HttpPost]
    [DisplayName("新增会话密钥")]
    public Task<SessionKeyRevealResponse> AddAsync([FromBody] SessionKeyAddRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>查询单条会话密钥元数据（密钥脱敏 ******）。</summary>
    [HttpGet]
    [DisplayName("查看会话密钥详情")]
    public Task<SessionKeyResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.DetailAsync(input);
    }

    /// <summary>
    /// 轮换会话密钥（双活语义）：新插一把立即生效的 key，旧 key 不禁用不删除 ——
    /// 新旧在旧 key 到期/禁用前同时可解密，客户端可在双活窗口内任意时刻切换，切换零中断。
    ///
    /// 当前最新生效 key 会被打 RotatedTime 标记（纯元数据，不影响解密）；
    /// 可选同时收窄旧 key 到期时间（OldKeyExpireTime）以控制双活窗口长度。
    /// </summary>
    [HttpPost]
    [DisplayName("轮换会话密钥")]
    public Task<SessionKeyRevealResponse> RotateAsync([FromBody] SessionKeyRotateRequest input)
    {
        return _service.RotateAsync(input);
    }

    /// <summary>启用密钥。</summary>
    [HttpPost]
    [DisplayName("启用会话密钥")]
    public Task EnableAsync([FromBody] BaseIdRequest input)
    {
        return _service.EnableAsync(input);
    }

    /// <summary>禁用密钥：立即拒用该 key 的信封（20300005），不影响同应用其余 key（单 key 失效不殃及全应用）。</summary>
    [HttpPost]
    [DisplayName("停用会话密钥")]
    public Task DisableAsync([FromBody] BaseIdRequest input)
    {
        return _service.DisableAsync(input);
    }

    /// <summary>
    /// 续租：仅更新到期时间（null = 改为永不过期），不产生新密钥、不改动 Kid 与明文。
    ///
    /// 典型用途：RotateAsync 后客户端切换进度不及预期，延长旧 key 双活窗口。
    /// </summary>
    [HttpPost]
    [DisplayName("续期会话密钥")]
    public Task RenewAsync([FromBody] SessionKeyRenewRequest input)
    {
        return _service.RenewAsync(input);
    }
}
