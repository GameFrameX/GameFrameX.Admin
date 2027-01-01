using GameFrameX.Core.Service;
using GameFrameX.Application.NoticeCenter.GameMail.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.NoticeCenter.GameMail;

public sealed class GameMailController : BaseController
{
    private readonly GameMailService _service;

    public GameMailController(GameMailService service)
    {
        _service = service;
    }

    /// <summary>
    /// 邮件详情与列表采用一致的有效区服归属约束：跨应用、无归属或父区服损坏的历史邮件统一返回不存在，
    /// 防止通过直查详情探测其他应用或遗留数据是否存在。
    /// </summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取游戏邮件详情")]
    [ApplicationReadAction]
    public Task<GameMailResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>发送游戏邮件</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("发送游戏邮件")]
    public Task SendAsync([FromBody] BaseIdRequest input)
    {
        return _service.SendAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameMailResponse> AddAsync([FromBody] AddGameMailEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameMailEntityRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>删除</summary>
    [HttpPost]
    [DisplayName("删除")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameMailResponse>> PageAsync([FromBody] PageGameMailEntityRequest input)
    {
        return _service.PageAsync(input);
    }
}
