namespace GameFrameX.Application.CommerceCenter.GamePlayerOrder.Fulfillment;

/// <summary>账本行无法继续推进、需要人工介入时抛出；<see cref="Code"/> 直接落账本行的失败原因。</summary>
public sealed class FulfillmentException : Exception
{
    public FulfillmentException(string code, string message) : base(message)
    {
        Code = code;
    }

    /// <summary>稳定的原因码，供账本页筛选与人工处理。</summary>
    public string Code { get; }
}
