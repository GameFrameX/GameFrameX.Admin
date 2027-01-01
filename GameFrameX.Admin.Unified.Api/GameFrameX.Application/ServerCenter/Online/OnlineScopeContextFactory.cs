using GameFrameX.Core.Service.Application;
using Microsoft.AspNetCore.Routing;

namespace GameFrameX.Application.ServerCenter.Online;

/// <summary>
/// 验证目标区服存在并构造 Online 调用上下文。
/// </summary>
public sealed class OnlineScopeContextFactory : ITransientDependency
{
    // S3/C401 断链修复点
    private readonly SqlSugarRepository<GameAreaEntity> _gameAreaRepository;

    public OnlineScopeContextFactory(SqlSugarRepository<GameAreaEntity> gameAreaRepository)
    {
        _gameAreaRepository = gameAreaRepository;
    }

    /// <summary>按当前真实入口重新授权，仅读取目标应用的有效区服；未知和不可见区服使用相同响应。</summary>
    public async Task<OnlineScopeContext> CreateAsync(long serverId, string requestSummary = "")
    {
        var applicationId = await RequireCurrentApplicationAsync();
        var gameArea = await ApplicationReadQuery.Apply(_gameAreaRepository.AsQueryable(), applicationId)
            .FirstAsync(u => u.Id == serverId && u.IsEnabled != false);
        if (gameArea == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return new OnlineScopeContext(serverId, requestSummary);
    }

    /// <summary>写入或外部副作用专用：按真实操作重新校验成员及动作，再由持久化区服确认同应用归属。</summary>
    public async Task<OnlineScopeContext> CreateForMutationAsync(long serverId, string route, string requestSummary = "")
    {
        var applicationId = await ApplicationMutationGuard.RequireAsync(_gameAreaRepository.Context, route);
        var area = await _gameAreaRepository.AsQueryable().ClearFilter()
            .FirstAsync(item => item.Id == serverId && item.ApplicationId == applicationId
                                                    && item.IsDeleted == false && item.IsEnabled != false);
        ApplicationMutationGuard.RequireSameApplication(applicationId, area?.ApplicationId);
        return new OnlineScopeContext(serverId, requestSummary);
    }

    /// <summary>开服登记专用：允许未启用的区服，但仍拒绝已软删区服。</summary>
    public async Task<OnlineScopeContext> CreateForProvisioningAsync(long serverId, string requestSummary = "")
    {
        var applicationId = await RequireCurrentApplicationAsync();
        var gameArea = await ApplicationReadQuery.Apply(_gameAreaRepository.AsQueryable().Filter(null, true), applicationId)
            .FirstAsync(area => area.Id == serverId);
        if (gameArea == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return new OnlineScopeContext(serverId, requestSummary, true);
    }

    /// <summary>从服务端路由元数据确定原动作，内部转发不把请求摘要或应用头当作授权证明。</summary>
    private Task<long> RequireCurrentApplicationAsync()
    {
        var context = new HttpContextAccessor().HttpContext;
        var route = (context?.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        if (route == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return ApplicationReadGuard.RequireAsync(_gameAreaRepository.Context, route, context!.Request.Method);
    }
}