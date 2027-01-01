using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess.Dto;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.OpenAccess.GameAppOpenAccess;

public sealed class GameAppOpenAccessController : BaseController
{
    private readonly GameAppOpenAccessService _service;

    public GameAppOpenAccessController(GameAppOpenAccessService service)
    {
        _service = service;
    }

    /// <summary>获取应用开放访问凭证分页列表（AccessSecret 永不输出）。</summary>
    /// <param name="input">分页查询输入。</param>
    [HttpPost]
    [DisplayName("获取应用开放访问凭证分页列表")]
    public Task<SqlSugarPagedList<GameAppOpenAccessResponse>> PageAsync([FromBody] PageGameAppOpenAccessRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>签发应用开放访问凭证。AccessKey / AccessSecret 由服务端生成，AccessSecret 仅本次响应一次性返回。</summary>
    /// <param name="input">签发输入。</param>
    [HttpPost]
    [DisplayName("签发应用开放访问凭证")]
    public Task<GameAppOpenAccessSecretResponse> AddAsync([FromBody] AddGameAppOpenAccessRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新应用开放访问凭证。校验绑定用户存在与 Scopes 有效。</summary>
    /// <param name="input">更新输入（含客户端乐观锁 RowVersion）。</param>
    [HttpPost]
    [DisplayName("更新应用开放访问凭证")]
    public Task UpdateAsync([FromBody] UpdateGameAppOpenAccessRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除应用开放访问凭证。</summary>
    /// <param name="input">操作输入（Id）。</param>
    [HttpPost]
    [DisplayName("删除应用开放访问凭证")]
    public Task DeleteAsync([FromBody] GameAppOpenAccessActionRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>吊销应用开放访问凭证（写 RevokedTime / RevokeReason，并禁用）。</summary>
    /// <param name="input">操作输入（Id + 原因）。</param>
    [HttpPost]
    [DisplayName("吊销应用开放访问凭证")]
    public Task RevokeAsync([FromBody] GameAppOpenAccessActionRequest input)
    {
        return _service.RevokeAsync(input);
    }

    /// <summary>启用应用开放访问凭证（已撤销的凭证不可启用）。</summary>
    /// <param name="input">操作输入（Id）。</param>
    [HttpPost]
    [DisplayName("启用应用开放访问凭证")]
    public Task EnableAsync([FromBody] GameAppOpenAccessActionRequest input)
    {
        return _service.EnableAsync(input);
    }

    /// <summary>禁用应用开放访问凭证。</summary>
    /// <param name="input">操作输入（Id）。</param>
    [HttpPost]
    [DisplayName("禁用应用开放访问凭证")]
    public Task DisableAsync([FromBody] GameAppOpenAccessActionRequest input)
    {
        return _service.DisableAsync(input);
    }

    /// <summary>续期 / 轮换密钥。重置 AccessSecret 并一次性返回（前端须立即保存）。</summary>
    /// <param name="input">操作输入（Id）。</param>
    [HttpPost]
    [DisplayName("轮换应用开放访问凭证密钥")]
    public Task<GameAppOpenAccessSecretResponse> RefreshAsync([FromBody] GameAppOpenAccessActionRequest input)
    {
        return _service.RefreshAsync(input);
    }
}
