namespace FulfillmentWireInterop;

/// <summary>联调断言：不成立即抛 <see cref="ScenarioFailure"/>，不依赖测试框架。</summary>
internal static class Check
{
    public static void That(bool condition, string message)
    {
        if (!condition)
        {
            throw new ScenarioFailure(message);
        }
    }

    public static void Equal<T>(T expected, T actual, string name)
    {
        if (!Equals(expected, actual))
        {
            throw new ScenarioFailure($"{name}: expected {expected}, got {actual}");
        }
    }
}