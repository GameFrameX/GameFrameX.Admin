namespace GameFrameX.Core.Enum.Errors;

/// <summary>
/// 游戏交易域支付错误码（段 704，见 <see cref="ErrorSegmentRegistry"/>）。
/// </summary>
[ErrorSegment(704, "Payment", "游戏交易域：支付渠道")]
public enum PaymentErrorCode
{
    /// <summary>
    /// 支付渠道不支持
    /// </summary>
    [ErrorText("支付渠道不支持", "Payment channel not supported")]
    PayChannelNotSupported = 70400001,

    /// <summary>
    /// 渠道不支持商家主动发起退款（Apple：退款由用户发起、App Store 裁决；Google：Android Publisher API 无主动退款端点）
    /// </summary>
    [ErrorText("该支付渠道不支持商家主动发起退款", "This payment channel does not support merchant-initiated refunds")]
    RefundNotSupported = 70400002,

    /// <summary>
    /// 渠道退款所需的支付配置缺失（支付配置表中无该渠道该应用的启用配置）
    /// </summary>
    [ErrorText("退款失败：渠道支付配置缺失", "Refund failed: payment channel configuration is missing")]
    RefundConfigMissing = 70400003,

    /// <summary>
    /// 渠道退款接口返回失败（渠道侧拒绝或网络/网关错误，本地账本未扣除）
    /// </summary>
    [ErrorText("渠道退款失败", "Payment channel refund failed")]
    RefundChannelFailed = 70400004,

    /// <summary>
    /// 可信包身份不成立：请求体未带分包、分包不是大于 0 的整数、分包不存在/未启用/已删除或不属于已验签应用，
    /// 或与登录会话（小游戏令牌）绑定的分包不一致；启用前登录、没有分包记录的会话同样按此码拒绝，需重新登录
    /// </summary>
    [ErrorText("分包标识缺失、不可信或与会话不一致", "Package identity is missing, untrusted or inconsistent with the session")]
    PackageIdentityRequired = 70400007,

    /// <summary>支付关闭或无可用配置。</summary>
    [ErrorText("支付配置不可用", "Payment configuration unavailable")]
    PaymentConfigMissing = 70400008,

    /// <summary>继承关系非法或与自有配置冲突。</summary>
    [ErrorText("支付配置继承不成立", "Payment inheritance rejected")]
    PaymentInheritRejected = 70400009,

    /// <summary>不能判定角色环境，或与原单不一致。</summary>
    [ErrorText("支付环境不匹配", "Payment environment mismatch")]
    PaymentEnvironmentMismatch = 70400010,

    /// <summary>渠道商户身份与绑定配置不符。</summary>
    [ErrorText("商户不一致", "Payment merchant mismatch")]
    PaymentMerchantMismatch = 70400011,

    /// <summary>来源分包、生效分包或版本不属于原单。</summary>
    [ErrorText("订单与回调不匹配", "Payment order package mismatch")]
    PaymentOrderPackageMismatch = 70400012,
}
