using System.Linq.Expressions;
using GameFrameX.Core.Api;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Service.Business;
using GameFrameX.Foundation.Orm.Entity.Filter;
using GameFrameX.Entity.Base;

namespace GameFrameX.Core.Service.Base;

/// <summary>
/// 选择器基础服务
/// </summary>
/// <typeparam name="T"></typeparam>
[ApiDescriptionSettings(Order = 100)]
public class BaseService<T> : IAdminApiController where T : EntityBasic, new()
{
    protected readonly SqlSugarRepository<T> Repository;
    protected static readonly bool HasDirectApplicationOwnership = ApplicationOwnedEntities.DirectEntityTypes.Contains(typeof(T))
        && !ApplicationOwnedEntities.AuditEntityTypes.Contains(typeof(T));
    protected static readonly bool HasParentApplicationOwnership = ParentApplicationMutation.Supports(typeof(T));
    private static readonly Func<T, long>? ReadApplicationId = HasDirectApplicationOwnership ? BuildApplicationReader() : null;
    private static readonly Action<T, long>? WriteApplicationId = HasDirectApplicationOwnership ? BuildApplicationWriter() : null;

    private static Func<T, long> BuildApplicationReader()
    {
        var entity = Expression.Parameter(typeof(T), "entity");
        return Expression.Lambda<Func<T, long>>(Expression.Property(entity, ApplicationOwnedEntities.ApplicationIdentifierMember), entity).Compile();
    }

    private static Action<T, long> BuildApplicationWriter()
    {
        var entity = Expression.Parameter(typeof(T), "entity");
        var applicationId = Expression.Parameter(typeof(long), "applicationId");
        return Expression.Lambda<Action<T, long>>(Expression.Assign(Expression.Property(entity, ApplicationOwnedEntities.ApplicationIdentifierMember), applicationId), entity, applicationId).Compile();
    }

    /// <summary>按真实实体分类校验写动作；后台调用必须携带持久化的应用、发起账号与原始路由。</summary>
    protected async Task<long?> RequireMutationApplicationAsync(string action, long? applicationId = null, long? userId = null, string? route = null)
    {
        if (!HasDirectApplicationOwnership && !HasParentApplicationOwnership) { return null; }
        route ??= $"api/{AdminApiRouteNaming.ControllerRouteSegment(GetType())}/{action}";
        var httpContext = new HttpContextAccessor().HttpContext;
        if (httpContext != null)
        {
            var endpoint = httpContext.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint;
            if (!HttpMethods.IsPost(httpContext.Request.Method) || endpoint?.RoutePattern.RawText == null
                || !string.Equals(GameFrameX.Core.Authorization.ApiEndpointIdentity.NormalizeRoutePath(endpoint.RoutePattern.RawText),
                    GameFrameX.Core.Authorization.ApiEndpointIdentity.NormalizeRoutePath(route), StringComparison.OrdinalIgnoreCase))
                { throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403); }
        }
        return await ApplicationMutationGuard.RequireAsync(Repository.Context, route, applicationId, userId);
    }

    /// <summary>写入条件保留真实归属，避免校验后的并发归属变更写到其他应用。</summary>
    protected static Expression<Func<T, bool>> ApplicationCondition(long applicationId)
    {
        var entity = Expression.Parameter(typeof(T), "entity");
        return Expression.Lambda<Func<T, bool>>(Expression.Equal(Expression.Property(entity, ApplicationOwnedEntities.ApplicationIdentifierMember), Expression.Constant(applicationId)), entity);
    }

    /// <summary>在任何业务 hook 或副作用前校验原行，软删行和跨应用行统一隐藏。</summary>
    protected async Task<T> RequireMutationEntityAsync(long id, long? applicationId)
    {
        if (HasParentApplicationOwnership && applicationId.HasValue)
        {
            var locked = await ParentApplicationMutation.RequireRowAsync<T>(Repository.Context, id);
            await ParentApplicationMutation.ValidateAsync(Repository.Context, locked, applicationId.Value);
            return locked;
        }
        // 停用行必须仍可被更新（重新启用）；软删行一律隐藏，因此显式补回软删条件。
        var query = Repository.AsQueryable().ClearFilter<ISafeEnabledFilter>().Where(entity => entity.Id == id && entity.IsDeleted == false);
        if (applicationId.HasValue) { query = query.Where(ApplicationCondition(applicationId.Value)); }
        var entity = await query.FirstAsync();
        if (entity == null)
            { throw applicationId.HasValue
                ? BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404)
                : BusinessError.Oh(CommonErrorCode.RecordNotFound); }
        if (applicationId.HasValue) { ApplicationMutationGuard.RequireSameApplication(applicationId.Value, ReadApplicationId!(entity)); }
        return entity;
    }

    /// <summary>应用归属写入及其 hooks 共用事务；外层事务由调用者负责提交或回滚。自持事务遇版本冲突时回滚后重试。</summary>
    protected async Task<TResult> InMutationTransactionAsync<TResult>(Func<Task<TResult>> mutation)
    {
        var ownsTransaction = (HasDirectApplicationOwnership || HasParentApplicationOwnership) && Repository.Context.Ado.Transaction == null;
        if (!ownsTransaction) { return await mutation(); }

        return await OptimisticRetry.ExecuteAsync(async () =>
        {
            using var scope = ParentSnapshots.BeginScope();
            await Repository.Context.Ado.BeginTranAsync();
            try
            {
                var result = await mutation();
                // 提交前以版本条件确认本次写入依赖的父行快照未被并发修改。
                await ParentSnapshots.ConfirmPendingAsync(Repository.Context);
                await Repository.Context.Ado.CommitTranAsync();
                return result;
            }
            catch
            {
                await Repository.Context.Ado.RollbackTranAsync();
                throw;
            }
        }, OptimisticRetry.IsVersionConflict);
    }

    protected BaseService(SqlSugarRepository<T> repository)
    {
        Repository = repository;
    }

    /// <summary>纯读动作每次重新校验实际路由，平台实体不从同名字段推断应用归属。</summary>
    protected Task<long> RequireReadApplicationAsync(string action, string httpMethod = "POST")
        => ApplicationReadGuard.RequireAsync(Repository.Context,
            $"api/{AdminApiRouteNaming.ControllerRouteSegment(GetType())}/{action}", httpMethod);

    /// <summary>管理端分页、详情与导出读路径需要可见禁用记录以便复核或重新启用；下拉选择器仍仅返回启用项。</summary>
    private static bool IncludesDisabledRows(string action)
        => string.Equals(action, CrudActionRoutes.Page, StringComparison.OrdinalIgnoreCase)
           || string.Equals(action, CrudActionRoutes.Detail, StringComparison.OrdinalIgnoreCase)
           || string.Equals(action, CrudActionRoutes.Export, StringComparison.OrdinalIgnoreCase);

    /// <summary>范围条件在实体 SQL 上执行，供详情、分页、导出和选择器在投影前复用。</summary>
    protected async Task<ISugarQueryable<T>> ReadQueryAsync(string action, string httpMethod = "POST")
    {
        var includeDisabled = IncludesDisabledRows(action);
        if (ApplicationReadQuery.Supports(typeof(T)))
        {
            return ApplicationReadQuery.Apply(Repository.AsQueryable(), await RequireReadApplicationAsync(action, httpMethod), includeDisabled);
        }

        // 清除启用状态过滤器以显示停用行；软删行仍显式隐藏。
        return includeDisabled
            ? Repository.AsQueryable().ClearFilter<ISafeEnabledFilter>().Where(row => row.IsDeleted == false)
            : Repository.AsQueryable();
    }

    /// <summary>
    /// 增加
    /// </summary>
    /// <param name="input">新增请求参数。</param>
    /// <param name="applicationId">后台持久化应用标识；普通 HTTP 调用须与请求目标一致。</param>
    /// <param name="userId">后台持久化发起账号；普通 HTTP 调用始终采用已认证当前账号。</param>
    /// <param name="route">实际动作路由；为空时按控制器约定生成。</param>
    /// <returns>新增后的实体。</returns>
    protected async Task<T> InnerAddAsync(BaseAddRequest input, long? applicationId = null, long? userId = null, string? route = null)
    {
        applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Add, applicationId, userId, route);
        return await InMutationTransactionAsync(async () =>
        {
            var entity = input.Adapt<T>();
            if (HasDirectApplicationOwnership && applicationId.HasValue) { WriteApplicationId!(entity, applicationId.Value); }
            if (HasParentApplicationOwnership && applicationId.HasValue)
                { await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId.Value); }
            // DTO 的空版本不能覆盖实体插入版本，否则首次乐观锁更新无法匹配。
            entity.RowVersion ??= 0;
            await Repository.InsertWithDiffLogAsync(entity);
            return entity;
        });
    }

    /// <summary>
    /// 删除
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    [HttpPost(CrudActionRoutes.Delete)]
    [ApiDescriptionSettings(Name = "Delete")]
    public virtual async Task DeleteAsync(BaseDeleteRequest input)
    {
        // body 为字面 null 时绑定不产生 ModelState 错误（动态 API 无 [ApiController]），统一拦截为参数校验失败
        if (input is null)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        var applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Delete);
        await InMutationTransactionAsync(async () =>
        {
            var entity = await RequireMutationEntityAsync(input.Id, applicationId);
            entity.RowVersion = input.RowVersion ?? entity.RowVersion;
            if (!applicationId.HasValue)
            {
                await Repository.FakeDeleteAsync(entity);
                return true;
            }
            var update = Repository.Context.Updateable(entity).AS().ReSetValue(row => { row.IsDeleted = true; })
                .Where(row => row.Id == entity.Id && row.IsDeleted == false)
                .IgnoreColumns(true).EnableDiffLogEvent()
                .UpdateColumns(row => new { row.IsDeleted, row.UpdateTime, row.UpdatedId, });
            if (HasDirectApplicationOwnership) { update = update.Where(ApplicationCondition(applicationId.Value)); }
            var rows = await update.ExecuteCommandWithOptLockAsync(true);
            if (rows != 1) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
            return true;
        });
    }

    /// <summary>
    /// 更新版本管理。
    /// <para>语义（2026-10-20 修正，C395 浏览器覆盖发现）：Update DTO 是字段级契约——
    /// 先取当前行，把 DTO 映射到<b>已加载实体</b>上再整行更新；DTO 未声明的列保持库中原值。
    /// 避免映射到新实体时把未声明的业务列覆盖为默认值。</para>
    /// </summary>
    /// <param name="input">更新请求参数。</param>
    /// <param name="applicationId">后台持久化应用标识；普通 HTTP 调用须与请求目标一致。</param>
    /// <param name="userId">后台持久化发起账号；普通 HTTP 调用始终采用已认证当前账号。</param>
    /// <param name="route">实际动作路由；为空时按控制器约定生成。</param>
    /// <returns>更新后的实体。</returns>
    protected async Task<T> InnerUpdateAsync<TInput>(TInput input, long? applicationId = null, long? userId = null, string? route = null) where TInput : ICrudUpdateRequest
    {
        applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Update, applicationId, userId, route);
        return await InMutationTransactionAsync(async () =>
        {
            var entity = await RequireMutationEntityAsync(input.Id, applicationId);
            input.Adapt(entity);
            entity.Id = input.Id;
            if (HasDirectApplicationOwnership && applicationId.HasValue) { WriteApplicationId!(entity, applicationId.Value); }
            if (HasParentApplicationOwnership && applicationId.HasValue)
                { await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId.Value); }
            ApplyUpdateAudit(entity);
            var update = Repository.Context.Updateable(entity)
                .IgnoreColumns(m => new { m.CreatedTime, m.CreatedId, m.CreatedName, })
                .IgnoreColumns(true).EnableDiffLogEvent();
            if (applicationId.HasValue)
            {
                update = update.Where(row => row.Id == entity.Id && row.IsDeleted == false);
                if (HasDirectApplicationOwnership) { update = update.Where(ApplicationCondition(applicationId.Value)); }
            }
            var rows = await update.ExecuteCommandWithOptLockAsync(true);
            if (applicationId.HasValue && rows != 1) { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
            return entity;
        });
    }

    private static void ApplyUpdateAudit(T entity)
    {
        var userId = new Microsoft.AspNetCore.Http.HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.UserId)?.Value;
        if (long.TryParse(userId, out var parsedUserId))
        {
            entity.UpdatedId = parsedUserId;
        }

        entity.UpdatedName = GetCurrentUserDisplayName();
        entity.UpdateTime = TimerHelper.UnixTimeSeconds();
    }

    private static string? GetCurrentUserDisplayName()
    {
        var realName = new Microsoft.AspNetCore.Http.HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.RealName)?.Value;
        if (!string.IsNullOrWhiteSpace(realName))
        {
            return realName;
        }

        return new Microsoft.AspNetCore.Http.HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.Account)?.Value;
    }

    /// <summary>
    /// 根据主键ID获取详细信息
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    protected async Task<T?> InnerGetAsync([FromQuery] BaseIdRequest input)
    {
        var entity = await (await ReadQueryAsync(CrudActionRoutes.Detail, "GET")).Where(u => u.Id == input.Id).FirstAsync();
        if (entity == null && ApplicationReadQuery.Supports(typeof(T)))
            { throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404); }
        return entity;
    }
}