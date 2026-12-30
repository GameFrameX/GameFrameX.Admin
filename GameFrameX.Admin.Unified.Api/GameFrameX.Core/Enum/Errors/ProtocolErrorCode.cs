namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// 协议域协议解析错误码（段 202，见 <see cref="ErrorSegmentRegistry"/>）。
/// </summary>
[ErrorSegment(202, "Protocol", "协议域：协议解析错误")]
public enum ProtocolErrorCode
{
    /// <summary>
    /// 不是枚举类型
    /// </summary>
    [ErrorText("不是枚举类型", "Not an enum type")]
    NoEnumType = 20200001,

    /// <summary>设备唯一标识不能为空</summary>
    [ErrorText("设备唯一标识不能为空", "Device identifier required")]
    DeviceIdentifierRequired = 20200002,

    /// <summary>未知上报类型（asset / release）</summary>
    [ErrorText("未知上报类型（asset / release）", "Report type must be asset or release")]
    ReportTypeInvalid = 20200003,
}
