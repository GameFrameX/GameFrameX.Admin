namespace FulfillmentWireInterop;

/// <summary>联调场景中的一步：名称与执行体；执行体返回一行明细，断言不成立抛 <see cref="ScenarioFailure"/>。</summary>
internal sealed record ScenarioStep(string Name, Func<Task<string>> Run);
