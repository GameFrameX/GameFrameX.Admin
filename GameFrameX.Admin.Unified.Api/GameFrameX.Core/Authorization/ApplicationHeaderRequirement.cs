namespace GameFrameX.Core.Authorization;

/// <summary>目标应用请求头的契约，授权仍由服务端独立判定。</summary>
public enum ApplicationHeaderRequirement
{
    None,
    Optional,
    Required,
}
