using GameFrameX.Core.Service;
using GameFrameX.Application.Platform.Enum.Dto;
using GameFrameX.Core.Extension;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;

namespace GameFrameX.Application.Platform.Enum;

public sealed class SystemEnumController : BaseController
{
    private readonly SystemEnumService _service;

    public SystemEnumController(SystemEnumService service)
    {
        _service = service;
    }

    /// <summary>获取所有枚举类型（仅返回带 GameFrameX.Entity.Enum.AdminEnumAttribute 标记的枚举）。</summary>
    [ActionName("enumTypeList")]
    [HttpGet]
    [DisplayName("获取所有枚举类型")]
    [AllowAnonymous]
    public List<EnumTypeResponse> GetEnumTypeList()
    {
        return _service.GetEnumTypeList();
    }

    /// <summary>
    /// 通过枚举类型获取枚举值集合。仅允许读取带 GameFrameX.Entity.Enum.AdminEnumAttribute 标记的枚举，
    /// 未标记的枚举按 GameFrameX.Core.Enum.Errors.ProtocolErrorCode.NoEnumType 拒绝，避免按名绕过公开边界。
    /// </summary>
    [ActionName("enumDataList")]
    [HttpGet]
    [DisplayName("通过枚举类型获取枚举值集合")]
    [AllowAnonymous]
    public List<EnumItem> GetEnumDataList([FromQuery] EnumRequest input)
    {
        return _service.GetEnumDataList(input);
    }

    /// <summary>
    /// 通过实体的字段名获取相关枚举值集合（目前仅支持枚举类型）。
    /// 字段枚举类型必须带 GameFrameX.Entity.Enum.AdminEnumAttribute 标记，否则按 GameFrameX.Core.Enum.Errors.ProtocolErrorCode.NoEnumType 拒绝。
    /// </summary>
    [ActionName("enumDataListByField")]
    [HttpGet]
    [DisplayName("通过实体的字段名获取相关枚举值集合")]
    [AllowAnonymous]
    public List<EnumItem> GetEnumDataListByField([FromQuery] QueryEnumDataRequest input)
    {
        return _service.GetEnumDataListByField(input);
    }
}
