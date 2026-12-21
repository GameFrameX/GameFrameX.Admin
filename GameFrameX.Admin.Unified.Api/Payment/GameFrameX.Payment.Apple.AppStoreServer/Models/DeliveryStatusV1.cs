// GameFrameX 组织下的以及组织衍生的项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。使用本项目应遵守相关法律法规和许可证的要求。
// 
// 本项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。许可证位于源代码树根目录中的 LICENSE 文件。
// 
// 不得利用本项目从事危害国家安全、扰乱社会秩序、侵犯他人合法权益等法律法规禁止的活动！任何基于本项目二次开发而产生的一切法律纠纷和责任，我们不承担任何责任！

namespace GameFrameX.Payment.Apple.AppStoreServer.Models;

/// <summary>
/// 指示应用是否成功交付了正常工作的应用内购买项目的值。
/// </summary>
/// <remarks>
/// A value that indicates whether the app successfully delivered an in-app purchase that works properly.
/// <para>https://developer.apple.com/documentation/appstoreserverapi/deliverystatusv1</para>
/// </remarks>
[Obsolete("Use DeliveryStatus instead.")]
public enum DeliveryStatusV1
{
    /// <summary>
    /// 应用已交付消耗型内容，且工作正常。
    /// </summary>
    /// <remarks>
    /// The app delivered the consumable content and it’s working properly.
    /// </remarks>
    DELIVERED_AND_WORKING_PROPERLY = 0,

    /// <summary>
    /// 由于质量问题，应用未交付消耗型内容。
    /// </summary>
    /// <remarks>
    /// The app didn’t deliver the consumable content because of a quality issue.
    /// </remarks>
    DID_NOT_DELIVER_DUE_TO_QUALITY_ISSUE = 1,

    /// <summary>
    /// 应用交付了错误的物品。
    /// </summary>
    /// <remarks>
    /// The app delivered the wrong item.
    /// </remarks>
    DELIVERED_WRONG_ITEM = 2,

    /// <summary>
    /// 由于服务器中断，应用未交付消耗型内容。
    /// </summary>
    /// <remarks>
    /// The app didn’t deliver the consumable content because of a server outage.
    /// </remarks>
    DID_NOT_DELIVER_DUE_TO_SERVER_OUTAGE = 3,

    /// <summary>
    /// 由于游戏内货币变更，应用未交付消耗型内容。
    /// </summary>
    /// <remarks>
    /// The app didn’t deliver the consumable content because of an in-game currency change.
    /// </remarks>
    DID_NOT_DELIVER_DUE_TO_IN_GAME_CURRENCY_CHANGE = 4,

    /// <summary>
    /// 由于其他原因，应用未交付消耗型内容。
    /// </summary>
    /// <remarks>
    /// The app didn’t deliver the consumable content for other reasons.
    /// </remarks>
    DID_NOT_DELIVER_FOR_OTHER_REASON = 5,
}