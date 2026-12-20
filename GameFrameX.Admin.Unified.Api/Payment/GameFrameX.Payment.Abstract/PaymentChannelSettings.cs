namespace GameFrameX.Payment.Abstract;

/// <summary>
/// 支付渠道设置
/// </summary>
/// <remarks>
/// Payment channel settings.
/// </remarks>
public class PaymentChannelSettings
{
    /// <summary>
    /// 是否启用
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the channel is enabled. Defaults to <c>true</c>.
    /// </remarks>
    /// <value>是否启用 / Whether the channel is enabled</value>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 是否为沙盒环境
    /// </summary>
    /// <remarks>
    /// Gets or sets a value indicating whether the sandbox environment is used. Defaults to <c>false</c>.
    /// </remarks>
    /// <value>是否为沙盒环境 / Whether the sandbox environment is used</value>
    public bool IsSandbox { get; set; } = false;

    /// <summary>
    /// 配置参数
    /// </summary>
    /// <remarks>
    /// Gets or sets the configuration parameters.
    /// </remarks>
    /// <value>配置参数 / Configuration parameters</value>
    public Dictionary<string, string> Parameters { get; set; } = new();

    /// <summary>
    /// 优先级 (数值越小优先级越高)
    /// </summary>
    /// <remarks>
    /// Gets or sets the priority; a smaller value means a higher priority. Defaults to 100.
    /// </remarks>
    /// <value>优先级 / Priority</value>
    public int Priority { get; set; } = 100;

    /// <summary>
    /// 支持的国家/地区代码列表
    /// </summary>
    /// <remarks>
    /// Gets or sets the list of supported country/region codes.
    /// </remarks>
    /// <value>支持的国家/地区代码列表 / List of supported country/region codes</value>
    public List<string> SupportedCountries { get; set; } = new();

    /// <summary>
    /// 支持的平台列表
    /// </summary>
    /// <remarks>
    /// Gets or sets the list of supported platforms.
    /// </remarks>
    /// <value>支持的平台列表 / List of supported platforms</value>
    public List<string> SupportedPlatforms { get; set; } = new();
}