using GameFrameX.Core.Service;
using GameFrameX.Application.ClientDelivery.ClientApiPolicy.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.ClientDelivery.ClientApiPolicy;

public sealed class ClientApiPolicyController : BaseController
{
    private readonly ClientApiPolicyService _service;

    public ClientApiPolicyController(ClientApiPolicyService service)
    {
        _service = service;
    }

    /// <summary>
    /// 轮换策略签名密钥：生成新 64-hex 加密落库，旧值即刻作废——该密钥纯服务端内部使用，
    /// 无双轨需求（区别于 HMAC 密钥环/票据 RSA 的租约退场模型）。
    ///
    /// 响应不回显密钥（背景已论证：任何响应均不回显明文/密文）。
    /// </summary>
    [HttpPost]
    [DisplayName("轮换 Client API 策略签名密钥")]
    public Task RotateAsync([FromBody] BaseIdRequest input)
    {
        return _service.RotateAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<ClientApiPolicyResponse> AddAsync([FromBody] AddClientApiPolicyRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateClientApiPolicyRequest input)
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
    public Task<SqlSugarPagedList<ClientApiPolicyResponse>> PageAsync([FromBody] PageClientApiPolicyRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>详情</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("详情")]
    [ApplicationReadAction]
    public Task<ClientApiPolicyResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }
}
