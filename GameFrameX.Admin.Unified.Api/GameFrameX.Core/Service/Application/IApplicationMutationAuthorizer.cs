namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 运营写入动作与应用区服归属授权接口。
/// <para>供零数据面受限模块间接执行严格的 <see cref="ApplicationMutationGuard"/> 实时鉴权与区服归属校验，
/// 避免业务服务直接依赖数据库客户端或仓储。</para>
/// </summary>
public interface IApplicationMutationAuthorizer
{
    /// <summary>
    /// 校验真实端点的成员及动作权限，并确认目标区服归属于该已授权应用且未软删。
    /// </summary>
    /// <param name="route">原始动作或来源动作的真实目录路由。</param>
    /// <param name="areaId">目标区服标识。</param>
    /// <returns>已通过成员、动作与区服归属验证的目标应用标识。</returns>
    Task<long> RequireAreaAsync(string route, long areaId);
}
