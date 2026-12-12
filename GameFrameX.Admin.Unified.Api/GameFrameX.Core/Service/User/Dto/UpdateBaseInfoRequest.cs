namespace GameFrameX.Core.Service.User.Dto;

/// <summary>
/// 更新本人基本信息请求。字段形状与账号实体一致以保持既有请求体兼容；
/// Id、账号、凭证、启用状态等服务端列一律以当前登录账号为准，不接受入参。
/// </summary>
/// <remarks>
/// Update own profile request. The field shape matches the account entity to keep the existing request body compatible;
/// server-owned columns such as Id, account, credentials and enabled state are always taken from the logged-in account and are never accepted from input.
/// </remarks>
public sealed class UpdateBaseInfoRequest : UserEntity
{
    /// <summary>
    /// 入参中的账号Id不生效，服务端强制使用当前登录账号。
    /// </summary>
    /// <remarks>
    /// The account id in the input has no effect; the server always uses the logged-in account.
    /// </remarks>
    public new long Id { get; set; }
}
