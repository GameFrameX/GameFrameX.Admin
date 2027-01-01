using GameFrameX.Core.Service;
using GameFrameX.Application.PlayerCenter.GameUser.Dto;
using GameFrameX.Core.Authorization;
using GameFrameX.Core.BaseInputOutput;
using GameFrameX.Core.SqlSugar;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.PlayerCenter.GameUser;

public sealed class GameUserController : BaseController
{
    private readonly GameUserService _service;

    public GameUserController(GameUserService service)
    {
        _service = service;
    }

    /// <summary>按当前应用的有效档案读取共享身份展示字段，停用档案按不存在处理。</summary>
    [HttpGet]
    [DisplayName("账号详情")]
    [ApplicationReadAction]
    public Task<GameUserResponse> DetailAsync([FromQuery] BaseIdRequest input)
    {
        return _service.GetAsync(input);
    }

    /// <summary>玩家选择器只提供当前应用未停用的已有档案。</summary>
    [HttpPost]
    [DisplayName("账号选择器")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageResponse>> SelectAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectAsync(input);
    }

    /// <summary>字符串玩家选择器沿用当前应用有效档案集合。</summary>
    [HttpPost]
    [DisplayName("账号选择器(字符串)")]
    [ApplicationReadAction]
    [SelectionPermission(nameof(PageAsync))]
    public Task<List<BaseSelectPageStringResponse>> SelectStringAsync([FromBody] BaseSelectPageRequest input)
    {
        return _service.SelectStringAsync(input);
    }

    /// <summary>应用运营不得创建或枚举共享玩家身份；身份注册由可信登录入口处理。</summary>
    [HttpPost]
    [DisplayName("新增账号")]
    public Task<GameUserResponse> AddAsync([FromBody] AddGameUserEntityByMailRequest input)
    {
        return _service.AddAsync(input);
    }

    /// <summary>通过邮箱增加账号</summary>
    /// <param name="input"></param>
    [HttpPost]
    [DisplayName("通过邮箱增加账号")]
    public Task<GameUserResponse> AddByMailAsync([FromBody] AddGameUserEntityByMailRequest input)
    {
        return _service.AddByMailAsync(input);
    }

    /// <summary>封禁仅修改目标应用玩家档案，不改写共享账号状态。</summary>
    [HttpPost]
    [DisplayName("封禁仅修改目标应用玩家档案，不改写共享账号状态。")]
    public Task BanAsync([FromBody] DeleteGameUserEntityRequest input)
    {
        return _service.BanAsync(input);
    }

    /// <summary>解除目标应用档案的运营封禁，不解除其他应用或全局身份限制。</summary>
    [HttpPost]
    [DisplayName("解除目标应用档案的运营封禁，不解除其他应用或全局身份限制。")]
    public Task UnsealAsync([FromBody] DeleteGameUserEntityRequest input)
    {
        return _service.UnsealAsync(input);
    }

    /// <summary>共享凭证、绑定与全局状态不允许经应用运营整行更新。</summary>
    [HttpPost]
    [DisplayName("更新账号")]
    [DisableAutomaticPermissionBinding]
    public Task UpdateAsync([FromBody] UpdateGameUserEntityRequest input)
    {
        return _service.UpdateAsync(input);
    }

    /// <summary>原子停用当前应用档案，保留唯一关联与封禁证据；仅首次停用记录时间和主体。</summary>
    [HttpPost]
    [DisplayName("删除账号")]
    public Task DeleteAsync([FromBody] BaseDeleteRequest input)
    {
        return _service.DeleteAsync(input);
    }

    /// <summary>分页查询</summary>
    [HttpPost]
    [DisplayName("分页查询")]
    [ApplicationReadAction]
    public Task<SqlSugarPagedList<GameUserResponse>> PageAsync([FromBody] PageGameUserEntityRequest input)
    {
        return _service.PageAsync(input);
    }
}
