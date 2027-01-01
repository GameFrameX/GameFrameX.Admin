using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.GamePaymentConfig.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Payment.Abstract;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig;

public sealed class GamePaymentConfigController : BaseController
{
    private readonly GamePaymentConfigService _service;

    public GamePaymentConfigController(GamePaymentConfigService service)
    {
        _service = service;
    }

    /// <summary>移除前复核所有版本的订单引用，和分包模式变更串行化。</summary>
    [HttpPost]
    [DisplayName("移除支付配置")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>新增支付配置</summary>
    [HttpPost]
    [DisplayName("新增支付配置")]
    public Task<GamePaymentConfigResponse> AddAsync([FromBody] AddGamePaymentConfigRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新支付配置</summary>
    [HttpPost]
    [DisplayName("更新支付配置")]
    public Task UpdateAsync([FromBody] UpdateGamePaymentConfigRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>取得支付渠道字段描述，返回元数据前实时验证当前应用和本入口动作权限。</summary>
    [ActionName("schema")]
    [HttpGet]
    [DisplayName("取得支付渠道字段描述，返回元数据前实时验证当前应用和本入口动作权限。")]
    public Task<PaymentConfigSchema> GetSchemaAsync([FromQuery] string payChannel)
    {
        return _service.GetSchemaAsync(payChannel);
    }

    /// <summary>取得支持的支付渠道；渠道清单使用独立应用动作授权。</summary>
    [ActionName("channels")]
    [HttpGet]
    [DisplayName("取得支持的支付渠道；渠道清单使用独立应用动作授权。")]
    public Task<List<PaymentConfigChannel>> GetChannelsAsync()
    {
        return _service.GetChannelsAsync();
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GamePaymentConfigResponse>> PageAsync([FromBody] PageGamePaymentConfigRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<GamePaymentConfigResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
