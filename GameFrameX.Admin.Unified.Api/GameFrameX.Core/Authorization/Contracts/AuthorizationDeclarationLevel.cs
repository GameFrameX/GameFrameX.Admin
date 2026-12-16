namespace GameFrameX.Core.Authorization.Contracts;

/// <summary>
/// 一条声明的落点：类（含基类链）、方法（含同一虚方法链）或实际接口映射的接口成员。
/// </summary>
public enum AuthorizationDeclarationLevel
{
    /// <summary>声明在服务类型或其基类上。</summary>
    Class = 0,

    /// <summary>声明在动作方法或其虚方法链的某一层上。</summary>
    Method = 1,

    /// <summary>声明在实际接口映射的接口成员上。接口上的声明不会沿实现继承，运行期不可见，只用于诊断。</summary>
    Interface = 2,
}
