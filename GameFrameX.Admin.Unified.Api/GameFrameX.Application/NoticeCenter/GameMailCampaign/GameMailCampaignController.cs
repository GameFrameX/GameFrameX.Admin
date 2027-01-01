using GameFrameX.Core.Service;
using GameFrameX.Application.GmCenter.LiveOps.Dispatch.Dto;
using GameFrameX.Application.NoticeCenter.GameMailCampaign.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.NoticeCenter.GameMailCampaign;

public sealed class GameMailCampaignController : BaseController
{
    private readonly GameMailCampaignService _service;

    public GameMailCampaignController(GameMailCampaignService service)
    {
        _service = service;
    }

    /// <summary>运营邮件活动详情与列表共享有效区服归属判定，跨应用、无归属或父区服已跨应用/软删的记录均按不存在返回 404。</summary>
    [ActionName("detail")]
    [HttpGet]
    [DisplayName("获取运营邮件活动详情")]
    [ApplicationReadAction]
    public Task<GameMailCampaignResponse> GetAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>删除：仅 Draft/Failed 可删除（Published/Revoked 主体不可删）。</summary>
    [HttpPost]
    [DisplayName("删除邮件活动")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>预览前校验当前应用、独立预览动作及全部收件关联；调用 Server preview，不落库、不改状态。</summary>
    [HttpPost]
    [DisplayName("预览前校验当前应用、独立预览动作及全部收件关联；调用 Server preview，不落库、不改状态。")]
    [ApplicationReadAction]
    public Task<PreviewMailCampaignEntityResponse> PreviewAsync([FromBody] PreviewMailCampaignEntityRequest input)
    {
        return _service.PreviewAsync(input);
    }

    /// <summary>
    /// 发布前原子占位；成功保留游戏服回执，明确参数拒绝可修正重试，网络或未知结果保留 Publishing 待核对。
    ///
    /// 仅 Draft/Failed 可发布；进程中断或本地回写失败不释放发送权。
    /// </summary>
    [HttpPost]
    [DisplayName("发布前原子占位；成功保留游戏服回执，明确参数拒绝可修正重试，网络或未知结果保留 Publishing 待核对。\n\n仅 Draft/Failed 可发布；进程中断或本地回写失败不释放发送权。")]
    public Task<PublishMailCampaignEntityResponse> PublishAsync([FromBody] PublishMailCampaignEntityRequest input)
    {
        return _service.PublishAsync(input);
    }

    /// <summary>撤回 Campaign：调用 Server revoke。仅 Published 可撤回（撤回不可逆，已发放资产不回滚）。Ok 时回写 RevokedTime/RevokeOperator 并置 Revoked。</summary>
    [HttpPost]
    [DisplayName("撤回 Campaign：调用 Server revoke。仅 Published 可撤回（撤回不可逆，已发放资产不回滚）。Ok 时回写 RevokedTime/RevokeOperator 并置 Revoked。")]
    public Task<RevokeMailCampaignEntityResponse> RevokeAsync([FromBody] RevokeMailCampaignEntityRequest input)
    {
        return _service.RevokeAsync(input);
    }

    /// <summary>
    /// 经 Online 统一下发当前 Campaign（来源 change / vault: .7，方案C）：转调 OnlineLiveOpsDispatchService 单一入口（publish_mail_campaign 通道）。
    ///
    /// 邮件不重复下发：单一入口只收 Published（同目标 ServerId==AreaId 合并返回首次发布回执）；Draft/Failed/Revoked 拒绝并指引走本服务 publish 链路。
    /// </summary>
    [HttpPost]
    [DisplayName("经Online统一下发")]
    public Task<OnlineLiveOpsDispatchResponse> DispatchOnlineAsync([FromBody] OnlineLiveOpsSourceDispatchRequest input)
    {
        return _service.DispatchOnlineAsync(input);
    }

    /// <summary>新增</summary>
    [HttpPost]
    [DisplayName("新增")]
    public Task<GameMailCampaignResponse> AddAsync([FromBody] AddGameMailCampaignEntityRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>更新</summary>
    [HttpPost]
    [DisplayName("更新")]
    public Task UpdateAsync([FromBody] UpdateGameMailCampaignEntityRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameMailCampaignResponse>> PageAsync([FromBody] PageGameMailCampaignEntityRequest input)
    {
        return _service.PageAsync(input);
    }
}
