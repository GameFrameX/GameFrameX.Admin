using GameFrameX.Core.Service;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.Service.User.Dto;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Http.Normalization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Core.Service.User;

[PlatformScoped]
public sealed class UserController : BaseController
{
    private readonly UserService _service;

    public UserController(UserService service)
    {
        _service = service;
    }

    /// <summary>获取用户分页列表</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("获取用户分页列表")]
    public Task<SqlSugarPagedList<UserResponse>> PageAsync([FromBody] PageUserRequest input)
    {
        return _service.PageAsync(input);
    }

    /// <summary>增加用户</summary>
    /// <param name="input"></param>
    [ActionName("add")]
    [HttpPost]
    [DisplayName("增加用户")]
    [SqlSugarTransaction]
    public Task<long> AddUserAsync([FromBody] AddUserRequest input)
    {
        return _service.AddUserAsync(input);
    }

    /// <summary>更新用户</summary>
    /// <param name="input"></param>
    [ActionName("update")]
    [HttpPost]
    [DisplayName("更新用户")]
    [SqlSugarTransaction]
    public Task UpdateUserAsync([FromBody] UpdateUserRequest input)
    {
        return _service.UpdateUserAsync(input);
    }

    /// <summary>删除后台账号。账号本体、平台角色、该账号在全部应用的有效成员授权及分域留痕在同一事务内完成，任一步失败整体回滚，不存在部分撤权。</summary>
    /// <remarks>
    /// Deletes a back-office account. The account row, its platform roles, every active application membership of the account and the domain-separated audit trail are written in one transaction; any failure rolls everything back, so a partial revocation cannot remain.
    ///
    /// 留痕分域：全局操作日志只记一条最小删除事件（不含应用名称与成员关系）；该账号曾有授权的每个应用各记一条仅含本应用被作废角色的撤权记录。
    /// </remarks>
    /// <param name="input">目标账号 / Target account</param>
    [ActionName("delete")]
    [HttpPost]
    [DisplayName("删除用户")]
    [SqlSugarTransaction]
    public Task DeleteUserAsync([FromBody] DeleteUserRequest input)
    {
        return _service.DeleteUserAsync(input);
    }

    /// <summary>查看用户基本信息。仅作用于当前登录账号本人。</summary>
    [ActionName("baseInfo")]
    [HttpGet]
    [DisplayName("查看用户基本信息")]
    [AuthenticatedOnly]
    public Task<UserResponse> GetBaseInfoAsync()
    {
        return _service.GetBaseInfoAsync();
    }

    /// <summary>更新用户基本信息。仅允许修改当前登录账号本人的资料，目标账号、启用状态与凭证列不接受入参。</summary>
    /// <param name="input">本人资料的可修改字段 / Editable profile fields of the current account</param>
    [ActionName("baseInfo")]
    [HttpPost]
    [DisplayName("更新用户基本信息")]
    [AuthenticatedOnly]
    public Task<int> UpdateBaseInfoAsync([FromBody] UpdateBaseInfoRequest input)
    {
        return _service.UpdateBaseInfoAsync(input);
    }

    /// <summary>设置用户状态</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("设置用户状态")]
    public Task<int> SetStatusAsync([FromBody] UserRequest input)
    {
        return _service.SetStatusAsync(input);
    }

    /// <summary>授权用户角色</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("授权用户角色")]
    public Task GrantRoleAsync([FromBody] UserRoleRequest input)
    {
        return _service.GrantRoleAsync(input);
    }

    /// <summary>修改用户密码</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("修改用户密码")]
    [AuthenticatedOnly]
    public Task<int> ChangePwdAsync([FromBody] ChangePwdRequest input)
    {
        return _service.ChangePwdAsync(input);
    }

    /// <summary>重置用户密码</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("重置用户密码")]
    public Task<HttpJsonResultData<ResetPwdResponse>> ResetPwdAsync([FromBody] ResetPwdUserRequest input)
    {
        return _service.ResetPwdAsync(input);
    }

    /// <summary>获取用户拥有角色集合</summary>
    /// <param name="userId"></param>
    [ActionName("ownRoleList")]
    [HttpGet("{userId}")]
    [DisplayName("获取用户拥有角色集合")]
    public Task<List<long>> GetOwnRoleListAsync([FromRoute] long userId)
    {
        return _service.GetOwnRoleListAsync(userId);
    }
}
