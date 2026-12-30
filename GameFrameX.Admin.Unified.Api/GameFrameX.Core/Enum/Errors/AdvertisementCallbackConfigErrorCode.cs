namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 广告回调配置错误码（段 318）。
/// </summary>
[ErrorSegment(318, "AdvertisementCallbackConfig", "Admin 广告回调配置")]
public enum AdvertisementCallbackConfigErrorCode
{
    /// <summary>
    /// 同一分包下的广告平台配置已存在。
    /// </summary>
    [ErrorText("同一分包下的广告平台回调配置已存在", "An advertisement callback configuration already exists for this package and provider")]
    PackageProviderAlreadyExists = 31800001,

    /// <summary>
    /// 分包 Id 必填且必须为正数。
    /// </summary>
    [ErrorText("分包 Id 必须为正数", "Package id must be a positive number")]
    PackageIdRequired = 31800002,

    /// <summary>
    /// 指定的游戏应用分包不存在或未启用。
    /// </summary>
    [ErrorText("分包不存在或未启用", "Package does not exist or is not enabled")]
    PackageNotFound = 31800003,

    /// <summary>广告回调配置JSON格式错误</summary>
    [ErrorText("广告回调配置JSON格式错误", "Invalid callback configuration JSON")]
    InvalidJson = 31800004,

    /// <summary>广告回调配置不能为空</summary>
    [ErrorText("广告回调配置不能为空", "Callback configuration required")]
    ConfigurationRequired = 31800005,

    /// <summary>广告回调配置必须是JSON对象</summary>
    [ErrorText("广告回调配置必须是JSON对象", "Callback configuration must be a JSON object")]
    ObjectRequired = 31800006,

    /// <summary>不支持的广告回调提供商</summary>
    [ErrorText("广告平台只支持 TopOn、GoogleAdMob、Pangle、UnityAds", "Supported providers are TopOn, GoogleAdMob, Pangle and UnityAds")]
    ProviderUnsupported = 31800007,
}
