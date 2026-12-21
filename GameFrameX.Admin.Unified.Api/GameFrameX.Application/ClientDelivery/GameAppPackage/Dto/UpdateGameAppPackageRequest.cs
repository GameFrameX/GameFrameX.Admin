namespace GameFrameX.Application.ClientDelivery.GameAppPackage.Dto;

/// <summary>
/// 游戏应用分包更新输入参数
/// </summary>
public class UpdateGameAppPackageRequest : GameAppPackageBaseRequest, ICrudUpdateRequest
{
    /// <summary>显式确认移除该分包全部自有支付配置并改为继承。</summary>
    public bool RetireOwnPaymentConfigs { get; set; }

    /// <summary>
    /// 主键Id
    /// </summary>
    [Required(ErrorMessage = "主键Id不能为空")]
    [Range(1, long.MaxValue, ErrorMessage = "主键Id必须大于0")]
    public long Id { get; set; }

    /// <summary>
    /// 客户端读取记录时的版本号，用于阻止过期数据覆盖较新的修改。
    /// </summary>
    [Required(ErrorMessage = "版本号不能为空")]
    [Range(0, long.MaxValue, ErrorMessage = "版本号不能小于0")]
    public long? RowVersion { get; set; }
}