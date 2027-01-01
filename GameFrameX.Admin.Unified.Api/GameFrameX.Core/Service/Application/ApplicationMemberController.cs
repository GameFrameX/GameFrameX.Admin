using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.Application.Dto;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.Application;

public sealed class ApplicationMemberController : BaseController
{
    private readonly ApplicationMemberService _service;

    public ApplicationMemberController(ApplicationMemberService service)
    {
        _service = service;
    }

    /// <summary>授予应用成员角色。只影响指定应用；角色集合整批校验，任一角色不合法则整批拒绝、不写入任何行。重复授予幂等。</summary>
    /// <remarks>
    /// Grants application member roles. Only the specified application is affected; the role set is validated as a whole and any invalid role rejects the whole batch without writing rows. Repeated grants are idempotent.
    ///
    /// 归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。
    /// 可委派范围：应用管理员在本应用内拥有全部动作，可授予任何仍然有效的应用角色模板，包括其本人未持有的较低权限模板；非管理员成员不能授予。
    /// </remarks>
    /// <param name="input">目标应用、后台账号与角色模板 / Target application, back-office account and role templates</param>
    [HttpPost]
    [DisplayName("授予应用成员角色")]
    [AuthenticatedOnly]
    public Task GrantAsync([FromBody] ApplicationMemberChangeRequest input)
    {
        return _service.GrantAsync(input);
    }

    /// <summary>撤销应用成员角色。只删除该账号在指定应用的成员关系，不影响账号本体与其他应用的授权；角色集合为空表示撤销全部角色。</summary>
    /// <remarks>
    /// Revokes application member roles. Only the account's memberships in the specified application are deleted; the account itself and its grants in other applications are untouched. An empty role set revokes every role.
    ///
    /// 归属判定：操作者必须是目标应用的应用管理员，平台身份（含超级管理员）不授予成员管理权。
    /// </remarks>
    /// <param name="input">目标应用、后台账号与角色模板 / Target application, back-office account and role templates</param>
    [HttpPost]
    [DisplayName("撤销应用成员角色")]
    [AuthenticatedOnly]
    public Task RevokeAsync([FromBody] ApplicationMemberChangeRequest input)
    {
        return _service.RevokeAsync(input);
    }

    /// <summary>分页查询应用成员。只有目标应用的应用管理员可以查看，其他应用的成员不可见。</summary>
    /// <remarks>
    /// Pages the members of an application. Only administrators of the target application may view them; members of other applications stay invisible.
    ///
    /// 统计口径：只统计仍然有效的成员关系——账号已删除或停用、角色模板已删除或停用的条目不出现在列表和总数中。
    /// </remarks>
    /// <param name="input">目标应用、账号过滤与分页参数 / Target application, account filter and paging</param>
    [HttpPost]
    [DisplayName("分页查询应用成员")]
    [AuthenticatedOnly]
    public Task<ApplicationMemberPageResponse> PageAsync([FromBody] PageApplicationMemberRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>查询目标应用管理员可委派的启用应用模板，只返回模板标识与名称，不包含成员或其他应用信息。</summary>
    /// <remarks>按请求体的应用校验有效管理员身份；平台身份不扩大模板委派权限。候选与授予使用相同的模板有效性规则，授予时再次校验。</remarks>
    /// <param name="input">目标应用。</param>
    [HttpPost]
    [DisplayName("查询可委派应用角色")]
    [AuthenticatedOnly]
    public Task<List<ApplicationMemberRoleResponse>> GrantableRolesAsync([FromBody] ApplicationGrantableRolesRequest input)
    {
        return _service.GrantableRolesAsync(input);
    }
}
