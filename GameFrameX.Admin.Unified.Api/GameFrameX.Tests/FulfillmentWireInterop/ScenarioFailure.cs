namespace FulfillmentWireInterop;

/// <summary>某一步联调断言不成立；Program 据此输出 STEP n FAIL 并以 1 退出。</summary>
internal sealed class ScenarioFailure : Exception
{
    public ScenarioFailure(string message) : base(message)
    {
    }
}