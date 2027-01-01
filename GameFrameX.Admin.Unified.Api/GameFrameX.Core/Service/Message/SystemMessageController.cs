using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Message.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace GameFrameX.Core.Service.Message;

[PlatformScoped]
public sealed class SystemMessageController : BaseController
{
    private readonly SystemMessageService _service;

    public SystemMessageController(SystemMessageService service)
    {
        _service = service;
    }

    /// <summary>发送消息给所有人</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("发送消息给所有人")]
    public Task SendAllUserAsync([FromBody] MessageRequest input)
    {
        return _service.SendAllUserAsync(input);
    }

    /// <summary>发送消息给除了发送人的其他人</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("发送消息给除了发送人的其他人")]
    public Task SendOtherUserAsync([FromBody] MessageRequest input)
    {
        return _service.SendOtherUserAsync(input);
    }

    /// <summary>发送消息给某个人</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("发送消息给某个人")]
    public Task SendUserAsync([FromBody] MessageRequest input)
    {
        return _service.SendUserAsync(input);
    }

    /// <summary>发送消息给某些人</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("发送消息给某些人")]
    public Task SendUsersAsync([FromBody] MessageRequest input)
    {
        return _service.SendUsersAsync(input);
    }

    /// <summary>
    /// 发送平台系统邮件。
    ///
    /// 从主库 `SystemEmailProviderEntity` 读取配置（按 `SystemEmailPurpose.PlatformOps` 默认）；缺配置返回 `false`，禁止静默成功或 fallback 到玩家邮件。
    /// 缺省收件人：使用当前命中的 `SystemEmailProviderEntity` 配置的 `DefaultToEmail`；若配置也未提供则发送失败。
    /// </summary>
    /// <param name="message">邮件正文。</param>
    /// <param name="title">邮件主题。</param>
    /// <param name="isHtml">是否 HTML 邮件；当前 `ISystemEmailSender` 实现按纯文本发送，HTML 标志位为预留扩展点。</param>
    [HttpPost]
    [DisplayName("发送平台系统邮件")]
    public Task<bool> SendEmailAsync([FromQuery] [Required] string message, [FromQuery] string title = "系统邮件", [FromQuery] bool isHtml = false)
    {
        return _service.SendEmailAsync(message, title, isHtml);
    }
}
