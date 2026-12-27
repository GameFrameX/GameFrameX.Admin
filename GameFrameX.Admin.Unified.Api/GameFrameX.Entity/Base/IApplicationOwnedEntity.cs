namespace GameFrameX.Entity.Base;

/// <summary>
/// 直接归属某个应用的实体：以强类型暴露应用标识，供泛型查询以 lambda 限定应用范围，不依赖手写列名。
/// </summary>
/// <remarks>
/// Entity owned directly by one application: exposes the owning application identifier so generic queries constrain their scope with lambdas.
/// </remarks>
public interface IApplicationOwnedEntity
{
    /// <summary>所属应用主键。</summary>
    long ApplicationId { get; set; }
}
