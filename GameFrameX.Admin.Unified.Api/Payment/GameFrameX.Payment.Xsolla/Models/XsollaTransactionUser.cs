// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Xsolla.Models;

/// <summary>
/// Xsolla 交易用户信息。
/// </summary>
/// <remarks>
/// User information of an Xsolla transaction.
/// </remarks>
public class XsollaTransactionUser
{
    /// <summary>
    /// 用户 ID。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user ID.
    /// </remarks>
    /// <value>用户 ID / User ID</value>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 用户名。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user name.
    /// </remarks>
    /// <value>用户名 / User name</value>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 用户邮箱。
    /// </summary>
    /// <remarks>
    /// Gets or sets the user email address.
    /// </remarks>
    /// <value>用户邮箱 / User email address</value>
    public string Email { get; set; } = string.Empty;
}