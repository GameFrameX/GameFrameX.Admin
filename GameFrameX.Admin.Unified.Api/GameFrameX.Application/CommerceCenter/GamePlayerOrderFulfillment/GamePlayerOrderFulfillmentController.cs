using GameFrameX.Core.Service;
using GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment.Dto;
using GameFrameX.Core.Api;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.Export;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrderFulfillment;

public sealed class GamePlayerOrderFulfillmentController : BaseController
{
    private readonly GamePlayerOrderFulfillmentService _service;

    public GamePlayerOrderFulfillmentController(GamePlayerOrderFulfillmentService service)
    {
        _service = service;
    }

    /// <summary>账本详情：强制校验当前应用成员身份、详情动作权限及有效区服归属，跨应用与损坏关联均按不存在返回 404。</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取发货账本详情")]
    [ApplicationReadAction]
    public Task<GamePlayerOrderFulfillmentDetailResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>按当前应用的实时查看及导出权限读取账本（上限 1000 行；生成 Excel 文件）。</summary>
    [HttpPost]
    [DisplayName("导出发货账本")]
    [ApplicationReadAction]
    [NonUnify]
    public Task<IActionResult> ExportAsync([FromBody] DataExportRequest<GamePlayerOrderFulfillmentPageRequest> input)
    {
        return _service.ExportAsync(input);
    }

    /// <summary>
    /// 退款扣除（高风险）。旧渠道已支付订单先走渠道退款，渠道成功后再登记退款并本地入账（未发放作废、已发放扣回）；
    /// 未付款订单跳过渠道直接作废。直连订单只登记退款发起并冻结未落定的采购意图，等待渠道确认。
    /// </summary>
    [HttpPost]
    [DisplayName("退款扣除（高风险）。旧渠道已支付订单先走渠道退款，渠道成功后再登记退款并本地入账（未发放作废、已发放扣回）；\n未付款订单跳过渠道直接作废。直连订单只登记退款发起并冻结未落定的采购意图，等待渠道确认。")]
    public Task<GamePlayerOrderFulfillmentActionResponse> RefundAsync([FromBody] GamePlayerOrderFulfillmentActionRequest input)
    {
        return _service.RefundAsync(input);
    }

    /// <summary>
    /// 人工补偿（高风险）。在订单上新建一条独立的补偿意图并立即投递；不改订单状态、不重复累充。
    /// 采购意图在途或重试耗尽时拒绝，后者应使用补发复位原意图。
    /// </summary>
    [HttpPost]
    [DisplayName("人工补偿（高风险）。在订单上新建一条独立的补偿意图并立即投递；不改订单状态、不重复累充。\n采购意图在途或重试耗尽时拒绝，后者应使用补发复位原意图。")]
    public Task<GamePlayerOrderFulfillmentActionResponse> CompensateAsync([FromBody] GamePlayerOrderFulfillmentActionRequest input)
    {
        return _service.CompensateAsync(input);
    }

    /// <summary>
    /// 重发 / 核对（高风险）。缺省为重发：只对可重投的待人工行（投递前置门失败、发送前失败耗尽）复位原意图并投递一次；
    /// 结果不明的行（待核对、投递中、超时未查到回执、回执不符）返回 GamePlayerOrderOperationErrorCode.FulfillmentOutcomeUnknown 且不改任何状态。
    /// input.ReconcileOnly 为 true 时只按键查询回执、绝不投递，无论账本行处于什么状态。
    /// 动作结果由账本行状态决定，不按订单来源分流。
    /// </summary>
    /// <param name="input">账本主键、操作原因与是否只核对。</param>
    [HttpPost]
    [DisplayName("重发 / 核对（高风险）。缺省为重发：只对可重投的待人工行（投递前置门失败、发送前失败耗尽）复位原意图并投递一次；\n结果不明的行（待核对、投递中、超时未查到回执、回执不符）返回 GamePlayerOrderOperationErrorCode.FulfillmentOutcomeUnknown 且不改任何状态。\ninput.ReconcileOnly 为 true 时只按键查询回执、绝不投递，无论账本行处于什么状态。\n动作结果由账本行状态决定，不按订单来源分流。")]
    public Task<GamePlayerOrderFulfillmentActionResponse> ResendAsync([FromBody] GamePlayerOrderFulfillmentActionRequest input)
    {
        return _service.ResendAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GamePlayerOrderFulfillmentDetailResponse>> PageAsync([FromBody] GamePlayerOrderFulfillmentPageRequest input)
    {
        return _service.PageAsync(input);
    }
}
