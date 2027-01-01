using GameFrameX.Core.Service;
using GameFrameX.Application.CommerceCenter.GameWebShopOrder.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.CommerceCenter.GameWebShopOrder;

public sealed class GameWebShopOrderController : BaseController
{
    private readonly GameWebShopOrderService _service;

    public GameWebShopOrderController(GameWebShopOrderService service)
    {
        _service = service;
    }

    /// <summary>
    /// 失败单补发的薄适配：事务内读取失败单、校验父链与版本，按侧表 `OrderId`（订单公开单号，应用内唯一）找到关联订单及其
    /// 采购发放账本行，再调用与账本页「重发」同一服务方法；成功后条件更新「已补发」。无关联订单或无采购账本行时返回稳定业务错误，
    /// 指向玩家订单履约页处理。本方法不直接请求游戏服。
    /// </summary>
    /// <param name="input">失败单主键与版本。</param>
    [HttpPost]
    [DisplayName("失败单补发的薄适配：事务内读取失败单、校验父链与版本，按侧表 `OrderId`（订单公开单号，应用内唯一）找到关联订单及其\n采购发放账本行，再调用与账本页「重发」同一服务方法；成功后条件更新「已补发」。无关联订单或无采购账本行时返回稳定业务错误，\n指向玩家订单履约页处理。本方法不直接请求游戏服。")]
    public Task RedoAsync([FromBody] BaseUpdateRequest input)
    {
        return _service.RedoAsync(input);
    }

    /// <summary>获取选择器列表</summary>
    [HttpPost]
    [DisplayName("获取选择器列表")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>获取选择器列表（字符串 ID）</summary>
    [HttpPost]
    [DisplayName("获取选择器列表（字符串 ID）")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageStringResponse>> SelectStringAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectStringAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    [DisableAutomaticPermissionBinding]
    public Task<GameWebShopOrderResponse> AddAsync([FromBody] AddGameWebShopOrderEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameWebShopOrderEntityRequest input)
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
    public Task<SqlSugarPagedList<GameWebShopOrderResponse>> PageAsync([FromBody] PageGameWebShopOrderEntityRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GameWebShopOrderResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
