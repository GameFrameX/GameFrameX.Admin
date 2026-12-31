using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

namespace GameFrameX.Core.Tests.ClientApi;

/// <summary>
/// 测试宿主的发货投递配置：签名密钥固定，假游戏服 / 录制处理器据此复核请求体签名。
/// </summary>
internal static class FulfillmentTestOptions
{
    public const string SignSecret = "test-game-http-sign-secret";

    public static FulfillmentOptions Signed { get; } = new() { HttpSignSecret = SignSecret };
}
