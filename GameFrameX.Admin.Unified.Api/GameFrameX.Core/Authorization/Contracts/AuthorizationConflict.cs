namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一条阻断诊断：相互排斥的声明、运行期不可见的接口声明或重复端点键。
/// </summary>
public sealed record AuthorizationConflict(string Code, string Message, IReadOnlyList<string> Sources);
