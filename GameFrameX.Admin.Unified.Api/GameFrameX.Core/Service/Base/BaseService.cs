using System.Linq.Expressions;
using Microsoft.AspNetCore.Mvc.Controllers;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Service.Business;
using GameFrameX.Foundation.Orm.Entity.Filter;
using GameFrameX.Entity.Base;

namespace GameFrameX.Core.Service.Base;

/// <summary>
/// 提供应用范围、事务和持久化操作，不公开通用 HTTP 动作。
/// </summary>
/// <typeparam name="T"></typeparam>
public class BaseService<T> where T : EntityBasic, new()
{
    protected readonly SqlSugarRepository<T> Repository;

    protected static readonly bool HasDirectApplicationOwnership = ApplicationOwnedEntities.DirectEntityTypes.Contains(typeof(T))
                                                                   && !ApplicationOwnedEntities.AuditEntityTypes.Contains(typeof(T));

    protected static readonly bool HasParentApplicationOwnership = ParentApplicationMutation.Supports(typeof(T));
    private static readonly Func<T, long>? ReadApplicationId = HasDirectApplicationOwnership ? BuildApplicationReader() : null;
    private static readonly Action<T, long>? WriteApplicationId = HasDirectApplicationOwnership ? BuildApplicationWriter() : null;

    /// <summary>每次事务尝试独立创建，原始快照与待写实体分离。</summary>
    protected sealed record MutationContext(long? ApplicationId, long? UserId, string Action, T? OriginalEntity, T CurrentEntity)
    {
        public long RequiredApplicationId => ApplicationId ?? throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
    }

    protected virtual Task InsertEntityAsync(T entity)
    {
        return Repository.InsertWithDiffLogAsync(entity);
    }

    protected virtual Task<int> UpdateEntityAsync(IUpdateable<T> update)
    {
        return update.ExecuteAuditedUpdateAsync();
    }

    private static long? CurrentUserId()
    {
        var claim = new HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.UserId)?.Value;
        return long.TryParse(claim, out var identifier) ? identifier : null;
    }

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

    /// <summary>仅接受当前 MVC 动作声明的主服务，防止同名动作跨模块借用权限。</summary>
    protected ControllerActionDescriptor RequireControllerAction(HttpContext? context, string action)
    {
        var descriptor = context?.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
        var controller = descriptor?.ControllerTypeInfo?.BaseType;
        if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.AttributeRouteInfo?.Template)
            || !string.Equals(descriptor.ActionName, action, StringComparison.OrdinalIgnoreCase)
            || controller?.IsGenericType != true || controller.GetGenericTypeDefinition() != typeof(AdminController<>)
            || controller.GenericTypeArguments[0] != GetType())
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        return descriptor;
    }

    /// <summary>按真实实体分类校验写动作；后台调用必须携带持久化的应用、发起账号与原始路由。</summary>
    protected async Task<long?> RequireMutationApplicationAsync(string action, long? applicationId = null, long? userId = null, string? route = null)
    {
        if (!HasDirectApplicationOwnership && !HasParentApplicationOwnership)
        {
            return null;
        }

        var httpContext = new HttpContextAccessor().HttpContext;
        if (httpContext != null)
        {
            var descriptor = RequireControllerAction(httpContext, action);
            var template = descriptor.AttributeRouteInfo!.Template!;
            if (route != null && Authorization.ApiEndpointIdentity.NormalizeRoutePath(route) != Authorization.ApiEndpointIdentity.NormalizeRoutePath(template))
            {
                throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
            }

            route = template;
            var endpoint = httpContext.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint;
            if (!HttpMethods.IsPost(httpContext.Request.Method) || endpoint?.RoutePattern.RawText == null
                                                                || !string.Equals(Authorization.ApiEndpointIdentity.NormalizeRoutePath(endpoint.RoutePattern.RawText),
                                                                    Authorization.ApiEndpointIdentity.NormalizeRoutePath(route), StringComparison.OrdinalIgnoreCase))
            {
                throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
            }
        }

        if (string.IsNullOrWhiteSpace(route))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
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
        if (applicationId.HasValue)
        {
            query = query.Where(ApplicationCondition(applicationId.Value));
        }

        var entity = await query.FirstAsync();
        if (entity == null)
        {
            throw applicationId.HasValue
                ? BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404)
                : BusinessError.Oh(CommonErrorCode.RecordNotFound);
        }

        if (applicationId.HasValue)
        {
            ApplicationMutationGuard.RequireSameApplication(applicationId.Value, ReadApplicationId!(entity));
        }

        return entity;
    }

    /// <summary>应用归属写入及其 hooks 共用事务；外层事务由调用者负责提交或回滚。自持事务遇版本冲突时回滚后重试。</summary>
    protected Task<TResult> InMutationTransactionAsync<TResult>(Func<Task<TResult>> mutation)
    {
        return HasDirectApplicationOwnership || HasParentApplicationOwnership
            ? SqlSugarTransactionRunner.ExecuteMainAsync(Repository.Context, mutation, OptimisticRetry.IsVersionConflict)
            : mutation();
    }

    protected BaseService(SqlSugarRepository<T> repository)
    {
        Repository = repository;
    }

    /// <summary>纯读动作每次重新校验实际路由，平台实体不从同名字段推断应用归属。</summary>
    protected Task<long> RequireReadApplicationAsync(string action, string httpMethod = "POST")
    {
        var descriptor = RequireControllerAction(new HttpContextAccessor().HttpContext, action);
        return ApplicationReadGuard.RequireAsync(Repository.Context, descriptor.AttributeRouteInfo!.Template!, httpMethod);
    }

    /// <summary>管理端分页、详情与导出读路径需要可见禁用记录以便复核或重新启用；下拉选择器仍仅返回启用项。</summary>
    private static bool IncludesDisabledRows(string action)
    {
        return string.Equals(action, CrudActionRoutes.Page, StringComparison.OrdinalIgnoreCase)
               || string.Equals(action, CrudActionRoutes.Detail, StringComparison.OrdinalIgnoreCase)
               || string.Equals(action, CrudActionRoutes.Export, StringComparison.OrdinalIgnoreCase);
    }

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
    /// <param name="route">后台执行须提供原始动作路由，HTTP 请求默认使用 MVC 动作模板。</param>
    /// <param name="beforeMapping">映射前校验和规范化请求。</param>
    /// <param name="prepare">持久化前处理实体。</param>
    /// <param name="after">同一事务内的后续操作。</param>
    /// <returns>新增后的实体。</returns>
    protected async Task<T> InnerAddAsync(BaseAddRequest input, long? applicationId = null, long? userId = null, string? route = null,
        Func<MutationContext, Task>? beforeMapping = null, Func<MutationContext, Task>? prepare = null, Func<MutationContext, Task>? after = null)
    {
        applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Add, applicationId, userId, route);
        return await InMutationTransactionAsync(async () =>
        {
            var actor = userId ?? CurrentUserId();
            if (beforeMapping != null)
            {
                var candidate = input.Adapt<T>();
                if (HasParentApplicationOwnership && applicationId.HasValue)
                {
                    await ParentApplicationMutation.ValidateAsync(Repository.Context, candidate, applicationId.Value);
                }

                await beforeMapping(new MutationContext(applicationId, actor, CrudActionRoutes.Add, null, candidate));
            }

            // 请求的声明类型是 BaseAddRequest，按运行时类型映射才能保留派生请求字段。
            var entity = input.Adapt<T>();
            var context = new MutationContext(applicationId, actor, CrudActionRoutes.Add, null, entity);
            if (prepare != null)
            {
                await prepare(context);
            }

            if (HasDirectApplicationOwnership && applicationId.HasValue)
            {
                WriteApplicationId!(entity, applicationId.Value);
            }

            if (HasParentApplicationOwnership && applicationId.HasValue)
            {
                await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId.Value);
            }

            // DTO 的空版本不能覆盖实体插入版本，否则首次乐观锁更新无法匹配。
            entity.RowVersion ??= 0;
            await InsertEntityAsync(entity);
            if (after != null)
            {
                await after(context);
            }

            return entity;
        });
    }

    /// <summary>按应用范围和乐观锁版本软删除记录。</summary>
    protected async Task InnerDeleteAsync(BaseDeleteRequest input)
    {
        // 服务独立校验空请求，覆盖内部调用与 HTTP 请求。
        if (input is null)
        {
            throw BusinessError.Oh(CommonErrorCode.ParameterValidationFailed);
        }

        var applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Delete);
        await InMutationTransactionAsync(async () =>
        {
            var entity = await RequireMutationEntityAsync(input.Id, applicationId);
            entity.RowVersion = input.RowVersion ?? entity.RowVersion;
            var ownership = HasDirectApplicationOwnership && applicationId.HasValue
                ? ApplicationCondition(applicationId.Value)
                : null;
            var rows = await Repository.Context.FakeDeleteAsync(entity, ownership);
            if (applicationId.HasValue && rows != 1)
            {
                throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            }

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
    /// <param name="route">后台执行须提供原始动作路由，HTTP 请求默认使用 MVC 动作模板。</param>
    /// <param name="beforeMapping">映射前校验和规范化请求。</param>
    /// <param name="prepare">持久化前处理实体。</param>
    /// <param name="after">同一事务内的后续操作。</param>
    /// <returns>更新后的实体。</returns>
    protected async Task<T> InnerUpdateAsync<TInput>(TInput input, long? applicationId = null, long? userId = null, string? route = null,
        Func<MutationContext, Task>? beforeMapping = null, Func<MutationContext, Task>? prepare = null, Func<MutationContext, Task>? after = null) where TInput : ICrudUpdateRequest
    {
        applicationId = await RequireMutationApplicationAsync(CrudActionRoutes.Update, applicationId, userId, route);
        return await InMutationTransactionAsync(async () =>
        {
            var original = await RequireMutationEntityAsync(input.Id, applicationId);
            var entity = original.Adapt<T>();
            var context = new MutationContext(applicationId, userId ?? CurrentUserId(), CrudActionRoutes.Update, original, entity);
            if (beforeMapping != null)
            {
                if (HasParentApplicationOwnership && applicationId.HasValue)
                {
                    input.Adapt(entity);
                    await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId.Value);
                }

                await beforeMapping(context);
            }

            input.Adapt(entity);
            if (prepare != null)
            {
                await prepare(context);
            }

            entity.Id = original.Id;
            entity.RowVersion = input.RowVersion ?? original.RowVersion;
            if (HasDirectApplicationOwnership && applicationId.HasValue)
            {
                WriteApplicationId!(entity, applicationId.Value);
            }

            if (HasParentApplicationOwnership && applicationId.HasValue)
            {
                await ParentApplicationMutation.ValidateAsync(Repository.Context, entity, applicationId.Value);
            }

            ApplyUpdateAudit(entity, context.UserId);
            var update = Repository.Context.Updateable(entity);
            if (applicationId.HasValue)
            {
                update = update.Where(row => row.Id == entity.Id && row.IsDeleted == false);
                if (HasDirectApplicationOwnership)
                {
                    update = update.Where(ApplicationCondition(applicationId.Value));
                }
            }

            var rows = await UpdateEntityAsync(update);
            if (applicationId.HasValue && rows != 1)
            {
                throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
            }

            if (after != null)
            {
                await after(context);
            }

            return entity;
        });
    }

    private static void ApplyUpdateAudit(T entity, long? userId)
    {
        if (userId.HasValue)
        {
            entity.UpdatedId = userId.Value;
        }

        entity.UpdatedName = GetCurrentUserDisplayName();
        entity.UpdateTime = TimerHelper.UnixTimeSeconds();
    }

    private static string? GetCurrentUserDisplayName()
    {
        var realName = new HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.RealName)?.Value;
        if (!string.IsNullOrWhiteSpace(realName))
        {
            return realName;
        }

        return new HttpContextAccessor().HttpContext?.User?.FindFirst(ClaimConst.Account)?.Value;
    }

    /// <summary>
    /// 根据主键ID获取详细信息
    /// </summary>
    /// <param name="input"></param>
    /// <returns></returns>
    protected async Task<T?> InnerGetAsync(BaseIdRequest input)
    {
        var entity = await (await ReadQueryAsync(CrudActionRoutes.Detail, "GET")).Where(u => u.Id == input.Id).FirstAsync();
        if (entity == null && ApplicationReadQuery.Supports(typeof(T)))
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return entity;
    }
}