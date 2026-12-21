namespace GameFrameX.Application.ClientDelivery.GamePaymentConfig.Dto;

/// <summary>
/// 游戏支付配置输出参数
/// </summary>
public class GamePaymentConfigResponse : IBasePageResponse<Entity.Business.Game.GamePaymentConfigEntity>
{
    /// <summary>
    /// Id
    /// </summary>
    public long Id { get; set; }

    /// <summary>应用编号。</summary>
    public long ApplicationId { get; set; }

    /// <summary>详情返回只读历史，不包含商户凭据。</summary>
    public List<PaymentVersionSummaryResponse>? Versions { get; set; }

    /// <summary>当前版本主键。</summary>
    public long? CurrentVersionId { get; set; }

    /// <summary>支付配置所属分包。</summary>
    public long PackageId { get; set; }

    /// <summary>
    /// 支付渠道
    /// </summary>
    public string PayChannel { get; set; } = string.Empty;

    /// <summary>
    /// 是否沙盒配置
    /// </summary>
    public bool IsSandbox { get; set; }

    /// <summary>
    /// 支付配置JSON
    /// </summary>
    public string ConfigJson { get; set; } = string.Empty;

    /// <summary>
    /// 是否启用
    /// </summary>
    public bool? IsEnabled { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public long CreatedTime { get; set; }

    /// <summary>
    /// 创建人
    /// </summary>
    public string? CreatedName { get; set; }

    /// <summary>
    /// 更新时间
    /// </summary>
    public long? UpdateTime { get; set; }

    /// <summary>
    /// 更新人
    /// </summary>
    public string? UpdatedName { get; set; }

    /// <summary>
    /// 行版本号（乐观锁）
    /// </summary>
    public long? RowVersion { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    public string Remark { get; set; } = null!;
}

/// <summary>支付配置版本的非敏感元数据。</summary>
public sealed class PaymentVersionSummaryResponse
{
    public long VersionNumber { get; set; }
    public long? SupersededTime { get; set; }
    public long? RevokedTime { get; set; }
}
