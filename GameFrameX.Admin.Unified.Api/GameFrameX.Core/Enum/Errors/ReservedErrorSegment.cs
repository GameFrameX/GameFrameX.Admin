namespace GameFrameX.Core.Enum.Errors;

/// <summary>暂未开放或永久退役的号段，禁止注册业务错误码。</summary>
public enum ReservedErrorSegment
{
    RateLimit = 101,
    PaymentConfiguration = 303,
    WeChat = 304,

    // 以下模块已退役，号段永久保留。
    RetiredBusiness = 306,
    RetiredOrganization = 307,
    RetiredRegion = 308,
    RetiredPosition = 309,
    RetiredPrint = 315,
    RetiredPlugin = 316,
}
