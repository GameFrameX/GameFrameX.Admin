// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 客户消耗应用内购买的平台。
/// </summary>
/// <remarks>
/// The platform on which the customer consumed the in-app purchase.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/platform</para>
/// </remarks>
public enum Platform
{
    /// <summary>
    /// 平台未声明。
    /// </summary>
    /// <remarks>
    /// The platform is undeclared.
    /// </remarks>
    UNDECLARED = 0,

    /// <summary>
    /// Apple 平台。
    /// </summary>
    /// <remarks>
    /// The platform is Apple.
    /// </remarks>
    APPLE = 1,

    /// <summary>
    /// 非 Apple 平台。
    /// </summary>
    /// <remarks>
    /// The platform is non-Apple.
    /// </remarks>
    NON_APPLE = 2,
}