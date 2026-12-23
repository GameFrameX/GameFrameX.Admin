namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig.Dto;

/// <summary>支付配置版本的非敏感元数据。</summary>
public sealed class PaymentVersionSummaryResponse
{
    public long VersionNumber { get; set; }
    public long? SupersededTime { get; set; }
    public long? RevokedTime { get; set; }
}
