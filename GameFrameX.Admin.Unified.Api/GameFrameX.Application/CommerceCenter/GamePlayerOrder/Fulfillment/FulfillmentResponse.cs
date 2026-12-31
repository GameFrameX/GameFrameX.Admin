using GameFrameX.Application.CommerceCenter.GamePlayerOrder.Dto;

namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>游戏服一次调用的原始结果。<see cref="Error"/> 非空表示未拿到有效信封。</summary>
public sealed class FulfillmentResponse
{
    /// <summary>仅本地发送前失败时为真。对端业务码或否定回执不能提供此证明。</summary>
    public bool NotSent { get; init; }

    /// <summary>是否拿到了可解析的应答信封。</summary>
    public bool TransportSucceeded { get; init; }

    /// <summary>信封里的业务码；业务失败不能证明权益未写入。</summary>
    public int? BusinessCode { get; init; }

    /// <summary>业务失败时游戏服给出的说明。</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>信封 data 里的回执；业务失败或无法解析时为空。</summary>
    public GamePlayerOrderDeliveryReceiptResponse? Receipt { get; init; }

    /// <summary>应答原文，落账本行留档。</summary>
    public string? RawBody { get; init; }

    /// <summary>传输或解析失败的原因码。</summary>
    public string? Error { get; init; }
}
