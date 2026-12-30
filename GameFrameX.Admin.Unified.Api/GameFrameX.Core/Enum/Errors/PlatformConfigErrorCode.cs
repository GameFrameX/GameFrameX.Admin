namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// Admin 平台配置错误码（段 305，见 <see cref="ErrorSegmentRegistry"/>；C265 自旧 D 码体系平移）。
/// </summary>
[ErrorSegment(305, "PlatformConfig", "Admin 平台配置")]
public enum PlatformConfigErrorCode
{
    /// <summary>
    /// 已存在同名或同编码参数配置
    /// </summary>
    [ErrorText("已存在同名或同编码参数配置", "A parameter with the same name or code already exists")]
    ParameterAlreadyExists = 30500001,

    /// <summary>
    /// 禁止删除系统参数
    /// </summary>
    [ErrorText("禁止删除系统参数", "Deleting system parameters is forbidden")]
    DeleteSystemParameterForbidden = 30500002,

    /// <summary>配置键已存在</summary>
    [ErrorText("配置键已存在", "Configuration key already exists")]
    ConfigurationKeyDuplicate = 30500003,

    /// <summary>SMTP Provider 必须提供 Host</summary>
    [ErrorText("SMTP Provider 必须提供 Host", "SMTP host required")]
    MailHostRequired = 30500004,

    /// <summary>SMTP Provider 必须提供有效端口</summary>
    [ErrorText("SMTP Provider 必须提供有效端口", "Invalid SMTP port")]
    MailPortInvalid = 30500005,

    /// <summary>日志级别无效</summary>
    [ErrorText("日志级别无效", "Invalid log level")]
    LogLevelInvalid = 30500006,

    /// <summary>业务侧不能删除系统渠道</summary>
    [ErrorText("业务侧不能删除系统渠道", "Business operators cannot delete system channels")]
    SystemChannelDeletionForbidden = 30500007,

    /// <summary>业务侧不能编辑系统渠道</summary>
    [ErrorText("业务侧不能编辑系统渠道", "Business operators cannot edit system channels")]
    SystemChannelEditingForbidden = 30500008,

    /// <summary>业务渠道编码不能与系统渠道重复</summary>
    [ErrorText("业务渠道编码不能与系统渠道重复", "Channel code reserved by a system channel")]
    SystemChannelCodeReserved = 30500009,

    /// <summary>业务渠道编码已存在</summary>
    [ErrorText("业务渠道编码已存在", "Business channel code already exists")]
    ChannelCodeDuplicate = 30500010,

    /// <summary>值类型只支持 string、bool、long</summary>
    [ErrorText("值类型只支持 string、bool、long", "Supported types are string, bool and long")]
    ValueTypeUnsupported = 30500011,

    /// <summary>内容元数据 Key 创建后不可修改</summary>
    [ErrorText("内容元数据 Key 创建后不可修改", "Metadata keys cannot be changed after creation")]
    MetadataKeyImmutable = 30500012,

    /// <summary>内容元数据类型创建后不可修改</summary>
    [ErrorText("内容元数据类型创建后不可修改", "Metadata types cannot be changed after creation")]
    MetadataTypeImmutable = 30500013,

    /// <summary>只有超级管理员可以维护系统渠道</summary>
    [ErrorText("只有超级管理员可以维护系统渠道", "Only super administrators can manage system channels")]
    SystemChannelRestricted = 30500014,

    /// <summary>图形验证码未启用</summary>
    [ErrorText("图形验证码未启用", "Captcha is disabled")]
    CaptchaDisabled = 30500015,

    /// <summary>密码强度提示不能为空</summary>
    [ErrorText("密码强度提示不能为空", "Password policy hint required")]
    PasswordHintRequired = 30500016,

    /// <summary>密码强度正则不能为空</summary>
    [ErrorText("密码强度正则不能为空", "Password pattern required")]
    PasswordPatternRequired = 30500017,

    /// <summary>密码强度正则格式无效</summary>
    [ErrorText("密码强度正则格式无效", "Invalid password pattern")]
    PasswordPatternInvalid = 30500018,

    /// <summary>密钥到期时间必须晚于当前时间</summary>
    [ErrorText("密钥到期时间必须晚于当前时间", "Key expiry must be in the future")]
    KeyExpiryInvalid = 30500019,

    /// <summary>密钥到期时间必须晚于生效时间</summary>
    [ErrorText("密钥到期时间必须晚于生效时间", "Key expiry must follow activation")]
    KeyExpiryBeforeActivation = 30500020,

    /// <summary>常量类型不存在</summary>
    [ErrorText("常量类型不存在", "Constant type not found")]
    ConstantTypeMissing = 30500021,

    /// <summary>平台JWT仅支持HS256算法</summary>
    [ErrorText("平台JWT仅支持HS256算法", "Only HS256 is supported")]
    JwtAlgorithmInvalid = 30500022,

    /// <summary>平台JWT令牌版本无效</summary>
    [ErrorText("平台JWT令牌版本无效", "Invalid JWT version")]
    JwtVersionInvalid = 30500023,

    /// <summary>平台JWT签发方不能为空</summary>
    [ErrorText("平台JWT签发方不能为空", "JWT issuer required")]
    JwtIssuerRequired = 30500024,

    /// <summary>平台JWT签名密钥不能为空</summary>
    [ErrorText("平台JWT签名密钥不能为空", "JWT signing key required")]
    JwtSigningKeyRequired = 30500025,

    /// <summary>平台JWT签名密钥长度不足</summary>
    [ErrorText("平台JWT签名密钥长度不足", "JWT signing key too short")]
    JwtSigningKeyTooShort = 30500026,

    /// <summary>平台JWT签收方不能为空</summary>
    [ErrorText("平台JWT签收方不能为空", "JWT audience required")]
    JwtAudienceRequired = 30500027,

    /// <summary>平台JWT过期时间容错值必须在0到300秒之间</summary>
    [ErrorText("平台JWT过期时间容错值必须在0到300秒之间", "JWT clock skew must be between 0 and 300 seconds")]
    JwtClockSkewInvalid = 30500028,

    /// <summary>平台JWT配置不能为空</summary>
    [ErrorText("平台JWT配置不能为空", "JWT configuration required")]
    JwtRequired = 30500029,

    /// <summary>平台JWT配置必须启用签名、签发方、签收方和生命周期验证</summary>
    [ErrorText("平台JWT配置必须启用签名、签发方、签收方和生命周期验证", "Enable JWT signature, issuer, audience and lifetime checks")]
    JwtValidationRequired = 30500030,

    /// <summary>平台JWT配置格式无效</summary>
    [ErrorText("平台JWT配置格式无效", "Invalid JWT configuration")]
    JwtInvalid = 30500031,

    /// <summary>平台JWT配置缺失，请先完成部署配置</summary>
    [ErrorText("平台JWT配置缺失，请先完成部署配置", "JWT configuration missing")]
    JwtMissing = 30500032,

    /// <summary>平台图形验证码动画或质量参数无效</summary>
    [ErrorText("平台图形验证码动画或质量参数无效", "Invalid captcha animation or quality")]
    CaptchaAnimationInvalid = 30500033,

    /// <summary>平台图形验证码图像配置不能为空</summary>
    [ErrorText("平台图形验证码图像配置不能为空", "Captcha image settings required")]
    CaptchaImageRequired = 30500034,

    /// <summary>平台图形验证码图片尺寸无效</summary>
    [ErrorText("平台图形验证码图片尺寸无效", "Invalid captcha dimensions")]
    CaptchaDimensionsInvalid = 30500035,

    /// <summary>平台图形验证码字体无效</summary>
    [ErrorText("平台图形验证码字体无效", "Invalid captcha font")]
    CaptchaFontInvalid = 30500036,

    /// <summary>平台图形验证码字号无效</summary>
    [ErrorText("平台图形验证码字号无效", "Invalid captcha font size")]
    CaptchaFontSizeInvalid = 30500037,

    /// <summary>平台图形验证码干扰参数无效</summary>
    [ErrorText("平台图形验证码干扰参数无效", "Invalid captcha noise settings")]
    CaptchaNoiseInvalid = 30500038,

    /// <summary>平台图形验证码有效期必须在 10 到 600 秒之间</summary>
    [ErrorText("平台图形验证码有效期必须在 10 到 600 秒之间", "Captcha lifetime must be between 10 and 600 seconds")]
    CaptchaLifetimeInvalid = 30500039,

    /// <summary>平台图形验证码气泡半径无效</summary>
    [ErrorText("平台图形验证码气泡半径无效", "Invalid captcha bubble radius")]
    CaptchaRadiusInvalid = 30500040,

    /// <summary>平台图形验证码气泡线条厚度无效</summary>
    [ErrorText("平台图形验证码气泡线条厚度无效", "Invalid captcha bubble line thickness")]
    CaptchaThicknessInvalid = 30500041,

    /// <summary>平台图形验证码类型无效</summary>
    [ErrorText("平台图形验证码类型无效", "Invalid captcha type")]
    CaptchaTypeInvalid = 30500042,

    /// <summary>平台图形验证码配置不能为空</summary>
    [ErrorText("平台图形验证码配置不能为空", "Captcha configuration required")]
    CaptchaRequired = 30500043,

    /// <summary>平台图形验证码配置格式无效</summary>
    [ErrorText("平台图形验证码配置格式无效", "Invalid captcha configuration")]
    CaptchaInvalid = 30500044,

    /// <summary>平台图形验证码配置版本无效</summary>
    [ErrorText("平台图形验证码配置版本无效", "Invalid captcha configuration version")]
    CaptchaVersionInvalid = 30500045,

    /// <summary>平台图形验证码配置缺失，请先完成部署配置</summary>
    [ErrorText("平台图形验证码配置缺失，请先完成部署配置", "Captcha configuration missing")]
    CaptchaMissing = 30500046,

    /// <summary>平台图形验证码配置过长</summary>
    [ErrorText("平台图形验证码配置过长", "Captcha configuration too long")]
    CaptchaTooLong = 30500047,

    /// <summary>平台图形验证码长度必须在 1 到 8 之间</summary>
    [ErrorText("平台图形验证码长度必须在 1 到 8 之间", "Captcha length must be between 1 and 8")]
    CaptchaLengthInvalid = 30500048,

    /// <summary>平台图形验证码颜色不能为空</summary>
    [ErrorText("平台图形验证码颜色不能为空", "Captcha color required")]
    CaptchaColorRequired = 30500049,

    /// <summary>平台图形验证码颜色格式无效</summary>
    [ErrorText("平台图形验证码颜色格式无效", "Invalid captcha color")]
    CaptchaColorInvalid = 30500050,

    /// <summary>平台密码策略配置不能为空</summary>
    [ErrorText("平台密码策略配置不能为空", "Password policy required")]
    PasswordPolicyRequired = 30500051,

    /// <summary>平台密码策略配置格式无效</summary>
    [ErrorText("平台密码策略配置格式无效", "Invalid password policy")]
    PasswordPolicyInvalid = 30500052,

    /// <summary>平台密码策略配置过长</summary>
    [ErrorText("平台密码策略配置过长", "Password policy too long")]
    PasswordPolicyTooLong = 30500053,

    /// <summary>平台日志配置不能为空</summary>
    [ErrorText("平台日志配置不能为空", "Logging configuration required")]
    LoggingRequired = 30500054,

    /// <summary>平台日志配置分组缺失</summary>
    [ErrorText("平台日志配置分组缺失", "Logging configuration group missing")]
    LoggingGroupMissing = 30500055,

    /// <summary>平台日志配置格式无效</summary>
    [ErrorText("平台日志配置格式无效", "Invalid logging configuration")]
    LoggingInvalid = 30500056,

    /// <summary>平台日志配置过长</summary>
    [ErrorText("平台日志配置过长", "Logging configuration too long")]
    LoggingTooLong = 30500057,

    /// <summary>平台系统邮件配置不存在或未启用</summary>
    [ErrorText("平台系统邮件配置不存在或未启用", "System email configuration missing or disabled")]
    EmailUnavailable = 30500058,

    /// <summary>平台限流排队数必须在 0 到 100000 之间</summary>
    [ErrorText("平台限流排队数必须在 0 到 100000 之间", "Rate limit queue size must be between 0 and 100000")]
    QueueLimitInvalid = 30500059,

    /// <summary>平台限流窗口秒数必须在 1 到 3600 之间</summary>
    [ErrorText("平台限流窗口秒数必须在 1 到 3600 之间", "Rate limit window must be between 1 and 3600 seconds")]
    RateWindowInvalid = 30500060,

    /// <summary>平台限流请求数必须在 1 到 100000 之间</summary>
    [ErrorText("平台限流请求数必须在 1 到 100000 之间", "Request limit must be between 1 and 100000")]
    RequestLimitInvalid = 30500061,

    /// <summary>平台限流配置不能为空</summary>
    [ErrorText("平台限流配置不能为空", "Rate limit configuration required")]
    RateLimitRequired = 30500062,

    /// <summary>平台限流配置格式无效</summary>
    [ErrorText("平台限流配置格式无效", "Invalid rate limit configuration")]
    RateLimitInvalid = 30500063,

    /// <summary>平台限流配置版本无效</summary>
    [ErrorText("平台限流配置版本无效", "Invalid rate limit version")]
    RateLimitVersionInvalid = 30500064,

    /// <summary>平台限流配置过长</summary>
    [ErrorText("平台限流配置过长", "Rate limit configuration too long")]
    RateLimitTooLong = 30500065,

    /// <summary>当前模式内容必须是 JSON 对象</summary>
    [ErrorText("当前模式内容必须是 JSON 对象", "Mode content must be a JSON object")]
    ModeObjectRequired = 30500066,

    /// <summary>日志单文件大小必须在 1024 到 1073741824 字节之间</summary>
    [ErrorText("日志单文件大小必须在 1024 到 1073741824 字节之间", "Log file size must be between 1024 and 1073741824 bytes")]
    LogFileSizeInvalid = 30500067,

    /// <summary>日志滚动文件数必须在 1 到 365 之间</summary>
    [ErrorText("日志滚动文件数必须在 1 到 365 之间", "Log file count must be between 1 and 365")]
    LogFileCountInvalid = 30500068,

    /// <summary>旧密钥到期时间必须晚于当前时间</summary>
    [ErrorText("旧密钥到期时间必须晚于当前时间", "Previous key expiry must be in the future")]
    PreviousKeyExpiryInvalid = 30500069,

    /// <summary>机器码已存在</summary>
    [ErrorText("机器码已存在", "Machine code already exists")]
    MachineCodeDuplicate = 30500070,

    /// <summary>模式内容必须是合法 JSON 对象</summary>
    [ErrorText("模式内容必须是合法 JSON 对象", "Mode content must be a valid JSON object")]
    ModeContentInvalid = 30500071,

    /// <summary>模式编码已存在</summary>
    [ErrorText("模式编码已存在", "Mode code already exists")]
    ModeDuplicate = 30500072,

    /// <summary>测试发送参数不能为空</summary>
    [ErrorText("测试发送参数不能为空", "Test email parameters required")]
    TestEmailRequired = 30500073,

    /// <summary>测试发送必须指定平台系统邮件配置 ID</summary>
    [ErrorText("测试发送必须指定平台系统邮件配置 ID", "Specify a system email configuration ID")]
    EmailIdentifierRequired = 30500074,

    /// <summary>渠道不属于当前管理入口</summary>
    [ErrorText("渠道不属于当前管理入口", "Channel does not belong to this management scope")]
    ChannelScopeMismatch = 30500075,

    /// <summary>渠道已被分包引用，不能修改作用域</summary>
    [ErrorText("渠道已被分包引用，不能修改作用域", "Package references prevent channel scope changes")]
    ChannelScopeLocked = 30500076,

    /// <summary>渠道已被分包引用，不能修改编码</summary>
    [ErrorText("渠道已被分包引用，不能修改编码", "Package references prevent channel code changes")]
    ChannelCodeLocked = 30500077,

    /// <summary>渠道已被分包引用，不能删除，请停用</summary>
    [ErrorText("渠道已被分包引用，不能删除，请停用", "Disable the channel instead of deleting it while packages reference it")]
    ChannelInUse = 30500078,

    /// <summary>渠道编码不能为空</summary>
    [ErrorText("渠道编码不能为空", "Channel code required")]
    ChannelCodeRequired = 30500079,

    /// <summary>灰度比例必须在 0 到 100 之间</summary>
    [ErrorText("灰度比例必须在 0 到 100 之间", "Rollout percentage must be between 0 and 100")]
    RolloutInvalid = 30500080,

    /// <summary>监控 JSON 行为必须是 None 或 OnlyJson</summary>
    [ErrorText("监控 JSON 行为必须是 None 或 OnlyJson", "Monitoring JSON mode must be None or OnlyJson")]
    MonitorJsonInvalid = 30500081,

    /// <summary>监控返回值阈值必须在 0 到 100000 之间</summary>
    [ErrorText("监控返回值阈值必须在 0 到 100000 之间", "Monitoring threshold must be between 0 and 100000")]
    MonitorThresholdInvalid = 30500082,

    /// <summary>签名密钥不允许删除，请改用禁用或轮换</summary>
    [ErrorText("签名密钥不允许删除，请改用禁用或轮换", "Disable or rotate signing keys instead of deleting them")]
    SigningKeyDeletionForbidden = 30500083,

    /// <summary>签名密钥不存在</summary>
    [ErrorText("签名密钥不存在", "Signing key not found")]
    SigningKeyMissing = 30500084,

    /// <summary>系统渠道编码已存在</summary>
    [ErrorText("系统渠道编码已存在", "System channel code already exists")]
    SystemChannelDuplicate = 30500085,

    /// <summary>续租到期时间必须晚于当前时间</summary>
    [ErrorText("续租到期时间必须晚于当前时间", "Renewed expiry must be in the future")]
    RenewalExpiryInvalid = 30500086,

    /// <summary>腾讯云 SES Provider 必须提供 SecretId 和 SecretKey</summary>
    [ErrorText("腾讯云 SES Provider 必须提供 SecretId 和 SecretKey", "Tencent Cloud SES requires SecretId and SecretKey")]
    EmailCredentialsRequired = 30500087,

    /// <summary>腾讯云 SES Provider 必须提供模板 ID</summary>
    [ErrorText("腾讯云 SES Provider 必须提供模板 ID", "Tencent Cloud SES template ID required")]
    EmailTemplateRequired = 30500088,

    /// <summary>设备白名单必须是合法 JSON 数组</summary>
    [ErrorText("设备白名单必须是合法 JSON 数组", "Device allowlist must be a valid JSON array")]
    DeviceListInvalid = 30500089,

    /// <summary>该平台私有配置只能通过专用页面维护</summary>
    [ErrorText("该平台私有配置只能通过专用页面维护", "Manage this setting on its dedicated page")]
    DedicatedPageRequired = 30500090,

    /// <summary>资源包名称不能为空</summary>
    [ErrorText("资源包名称不能为空", "Asset package name required")]
    PackageNameRequired = 30500091,

    /// <summary>配置内容不能为空</summary>
    [ErrorText("配置内容不能为空", "Configuration content required")]
    ContentRequired = 30500092,

    /// <summary>配置内容必须是合法 JSON</summary>
    [ErrorText("配置内容必须是合法 JSON", "Configuration must be valid JSON")]
    ContentInvalid = 30500093,

    /// <summary>默认发件人邮箱不能为空</summary>
    [ErrorText("默认发件人邮箱不能为空", "Default sender email required")]
    SenderRequired = 30500094,
}
