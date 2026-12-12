using GameFrameX.Entity.Business.Game;

namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 运营写入动作与应用区服归属授权服务默认实现。
/// <para>委托 <see cref="ApplicationMutationGuard.RequireAsync"/> 执行成员、动作与主体有效性实时查库，
/// 并验证区服归属；由 DI 容器按命名规则自动注册为 <see cref="IApplicationMutationAuthorizer"/>。</para>
/// </summary>
public sealed class ApplicationMutationAuthorizationService : IApplicationMutationAuthorizer
{
    private readonly ISqlSugarClient _database;

    /// <summary>
    /// 构造运营写入授权服务。
    /// </summary>
    /// <param name="database">主库客户端。</param>
    public ApplicationMutationAuthorizationService(ISqlSugarClient database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
    }

    /// <inheritdoc />
    public async Task<long> RequireAreaAsync(string route, long areaId)
    {
        var authorizedApplicationId = await ApplicationMutationGuard.RequireAsync(_database, route);
        if (!await _database.Queryable<GameAreaEntity>().AnyAsync(u => u.Id == areaId
            && u.ApplicationId == authorizedApplicationId && u.IsDeleted == false))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return authorizedApplicationId;
    }
}
