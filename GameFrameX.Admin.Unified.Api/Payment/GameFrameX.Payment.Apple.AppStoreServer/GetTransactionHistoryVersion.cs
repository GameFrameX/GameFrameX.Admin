namespace GameFrameX.Payment.Apple.AppStoreServer;

/// <summary>
/// 获取交易历史记录接口的版本枚举。
/// </summary>
/// <remarks>
/// Specifies the version of the Get Transaction History endpoint.
/// </remarks>
public enum GetTransactionHistoryVersion
{
    /// <summary>
    /// 版本 1：请求 /inApps/v1/history/{transactionId}。
    /// </summary>
    /// <remarks>
    /// Version 1: requests /inApps/v1/history/{transactionId}.
    /// </remarks>
    V1,

    /// <summary>
    /// 版本 2：请求 /inApps/v2/history/{transactionId}，推荐使用，功能更完整。
    /// </summary>
    /// <remarks>
    /// Version 2: requests /inApps/v2/history/{transactionId}; recommended because it is more complete.
    /// </remarks>
    V2,
}