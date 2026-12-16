namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>构建时确认此方法只转交给共享写前策略。覆写必须独立证明。</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class ExecutedMutationPolicyAttribute : Attribute
{
}
