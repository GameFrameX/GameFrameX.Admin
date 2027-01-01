using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.LoginTicket.GameLoginTicketKey.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.LoginTicket.GameLoginTicketKey;

public sealed class GameLoginTicketKeyController : BaseController
{
    private readonly GameLoginTicketKeyService _service;

    public GameLoginTicketKeyController(GameLoginTicketKeyService service)
    {
        _service = service;
    }

    /// <summary>分页查询签名密钥（仅公钥与元数据，私钥永不回显）。</summary>
    [HttpPost]
    [DisplayName("分页查询登录票据密钥")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameLoginTicketKeyResponse>> PageAsync([FromBody] PageGameLoginTicketKeyRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>密钥详情（仅公钥与元数据，私钥永不回显）。</summary>
    [HttpGet]
    [DisplayName("查看登录票据密钥详情")]
    public Task<GameLoginTicketKeyResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.DetailAsync(input);
    }

    /// <summary>
    /// 手动轮换：立即生成新 key（ExpireTime 为 null 则永不过期）；
    /// 旧 key 打 RotatedTime 标记并收窄到期时间到退场时刻（默认 now + 7 天、上限 now + 30 天），
    /// 到点被生效查询自然排除——轮换后旧公钥在退场窗口内仍可验签在途票据，窗口外自然退场。
    /// </summary>
    [HttpPost]
    [DisplayName("轮换登录票据密钥")]
    public Task RotateAsync([FromBody] GameLoginTicketKeyRotateRequest input)
    {
        return _service.RotateAsync(input);
    }

    /// <summary>启用密钥。</summary>
    [HttpPost]
    [DisplayName("启用登录票据密钥")]
    public Task EnableAsync([FromBody] BaseIdRequest input)
    {
        return _service.EnableAsync(input);
    }

    /// <summary>禁用密钥。</summary>
    [HttpPost]
    [DisplayName("停用登录票据密钥")]
    public Task DisableAsync([FromBody] BaseIdRequest input)
    {
        return _service.DisableAsync(input);
    }

    /// <summary>禁止删除签名密钥：历史 key 是 Server 验签在途票据的依据，删除会导致验签失败；请改用禁用或轮换。</summary>
    [HttpPost]
    [DisplayName("删除登录票据密钥")]
    [DisableAutomaticPermissionBinding]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }
}
