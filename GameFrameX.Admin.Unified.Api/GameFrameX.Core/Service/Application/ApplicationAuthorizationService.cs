using GameFrameX.Core.Authorization;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Enum;

namespace GameFrameX.Core.Service.Application;

/// <summary>
/// 应用授权判定服务：应用成员关系与应用内动作权限的唯一判定入口。
/// </summary>
/// <remarks>
/// Application authorization service: the single entry for membership and in-application action checks.
/// <para>成员关系每次请求直查数据库，不做进程内缓存：授权变更提交后，已有会话的下一次请求即按新授权判定，多节点部署下同样成立。</para>
/// </remarks>
public class ApplicationAuthorizationService
{
    /// <summary>
    /// 请求头名称，前台以它声明本次操作的目标应用。
    /// </summary>
    /// <remarks>
    /// Request header name used by the console to declare the target application of the current operation.
    /// </remarks>
    public const string ApplicationIdHeaderName = "X-Application-Id";

    private const string AutomaticButtonKeyPrefix = "permission:auto:";

    private readonly SqlSugarRepository<ApplicationEntity> _applications;
    private readonly SqlSugarRepository<ApplicationMemberEntity> _members;
    private readonly SqlSugarRepository<RoleEntity> _roles;
    private readonly SqlSugarRepository<RoleMenuEntity> _roleMenus;
    private readonly SqlSugarRepository<GlobalMenuEntity> _menus;

    public ApplicationAuthorizationService(ISqlSugarClient sqlSugarClient)
    {
        // 与成员写入固定到同一实际主库连接，事务内复查能看到本事务的变更。
        var db = sqlSugarClient is SqlSugarClient ? sqlSugarClient : sqlSugarClient.GetMainDatabaseScope().ScopedContext;
        _applications = new SqlSugarRepository<ApplicationEntity> { Context = db };
        _members = new SqlSugarRepository<ApplicationMemberEntity> { Context = db };
        _roles = new SqlSugarRepository<RoleEntity> { Context = db };
        _roleMenus = new SqlSugarRepository<RoleMenuEntity> { Context = db };
        _menus = new SqlSugarRepository<GlobalMenuEntity> { Context = db };
    }

    /// <summary>
    /// 从请求中读取目标应用Id。请求头不是身份来源，只用于声明目标应用，缺失或非法时返回 null。
    /// </summary>
    /// <remarks>
    /// Reads the target application id from a request. The header is not an identity source; it only declares the target application and yields null when missing or malformed.
    /// </remarks>
    /// <param name="request">当前 HTTP 请求 / The current HTTP request</param>
    /// <returns>合法的目标应用Id；缺失或非法时为 null / A valid target application id, or null when missing or malformed</returns>
    public static long? ReadRequestedApplicationId(HttpRequest request)
    {
        var values = request.Headers[ApplicationIdHeaderName];
        if (values.Count != 1 || !long.TryParse(values[0], out var applicationId) || applicationId <= 0)
        {
            return null;
        }

        return applicationId;
    }



    /// <summary>
    /// 查询账号已获授权的应用Id集合，按应用创建先后排序。零授权返回空集合。
    /// </summary>
    /// <remarks>
    /// Lists the ids of applications the account is authorized for, ordered by creation. An account without any grant yields an empty set.
    /// <para>生效时点：每次直查数据库。停用或软删的应用、停用或软删的角色模板都不计入；账号在某个应用只剩失效角色时，该应用与零授权同样对待。</para>
    /// </remarks>
    /// <param name="userId">后台账号Id / Back-office account id</param>
    /// <returns>已授权且仍然有效的应用Id / Ids of the authorized applications that are still effective</returns>
    public async Task<List<long>> GetAccessibleApplicationIdsAsync(long userId)
    {
        if (userId <= 0)
        {
            return new List<long>();
        }

        // 关键逻辑：显式过滤启用与删除标记。超级管理员请求不挂全局查询过滤器，不能依赖过滤器兜底。
        var applications = await _applications.AsQueryable()
                                               .InnerJoin<ApplicationMemberEntity>((application, member) => application.Id == member.ApplicationId)
                                               .Where((application, member) => member.UserId == userId
                                                                               && application.IsEnabled == true
                                                                               && application.IsDeleted == false
                                                                               && SqlFunc.Subqueryable<RoleEntity>()
                                                                                         .Where(role => role.Id == member.RoleId
                                                                                                        && role.Usage == RoleUsageEnum.ApplicationTemplate
                                                                                                        && role.IsEnabled == true
                                                                                                        && role.IsDeleted == false)
                                                                                         .Any())
                                               .Select((application, member) => new { application.Id, application.CreatedTime, })
                                               .Distinct()
                                               .ToListAsync();
        return applications.OrderBy(application => application.CreatedTime)
                           .ThenBy(application => application.Id)
                           .Select(application => application.Id)
                           .ToList();
    }

    /// <summary>
    /// 判定账号对一个端点在目标应用内的访问权。
    /// </summary>
    /// <remarks>
    /// Decides whether an account may call an endpoint within the target application.
    /// </remarks>
    /// <param name="userId">当前登录的后台账号Id / Id of the logged-in back-office account</param>
    /// <param name="superAdministrator">当前账号是否为超级管理员 / Whether the current account is a super administrator</param>
    /// <param name="entry">端点权限目录项，含已绑定的按钮 / Endpoint permission entry including bound buttons</param>
    /// <param name="requestedApplicationId">请求声明的目标应用Id / Target application id declared by the request</param>
    /// <returns>判定结果 / The decision</returns>
    public async Task<ApplicationEndpointDecision> AuthorizeEndpointAsync(long userId, bool superAdministrator, EndpointPermissionEntry entry, long? requestedApplicationId)
    {
        // 平台身份不参与应用内动作判定：保留入参只为让调用方显式表达“已不再按超管放行”。
        _ = superAdministrator;

        // 关键逻辑：缺目标应用、应用不存在或已停用、非成员三种情况统一返回“不存在”，不泄露应用是否存在。
        if (requestedApplicationId is not > 0 || !await ApplicationExistsAsync(requestedApplicationId.Value))
        {
            return ApplicationEndpointDecision.ApplicationNotFound;
        }

        var roles = await GetMemberRolesAsync(userId, requestedApplicationId.Value);
        if (roles.Count == 0)
        {
            return ApplicationEndpointDecision.ApplicationNotFound;
        }

        // 关键逻辑：平台身份不传导到应用。超级管理员不走放行，动作权限只由其在该应用持有的有效角色决定；
        // 持只读模板的超级管理员与普通只读成员同等对待。
        if (roles.Any(role => role.IsApplicationAdministrator))
        {
            return ApplicationEndpointDecision.Allowed;
        }

        return await HasBoundActionAsync(roles, entry) ? ApplicationEndpointDecision.Allowed : ApplicationEndpointDecision.ActionForbidden;
    }

    /// <summary>
    /// 确认应用存在且仍然启用，否则按“不存在”拒绝。本方法只校验应用本身，成员校验由调用方按场景执行。
    /// </summary>
    /// <remarks>
    /// Ensures the application exists and is enabled, and rejects as not found otherwise. Only the application itself is checked; callers enforce membership for their own scenario.
    /// <para>生效时点：停用应用提交后，已有会话的下一次请求即按不存在处理。</para>
    /// </remarks>
    /// <param name="applicationId">目标应用Id / Target application id</param>
    /// <returns>应用实体 / The application entity</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">应用不存在或已停用时抛出 / Thrown when the application does not exist or is disabled</exception>
    public async Task<ApplicationEntity> RequireApplicationAsync(long applicationId)
    {
        if (applicationId <= 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        var application = await _applications.AsQueryable()
                                             .Where(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false)
                                             .FirstAsync();
        if (application == null)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return application;
    }

    /// <summary>
    /// 要求当前操作者是目标应用的成员，否则按“不存在”拒绝。
    /// </summary>
    /// <remarks>
    /// Requires the current operator to be a member of the target application and rejects as not found otherwise.
    /// </remarks>
    /// <param name="userId">当前登录的后台账号Id / Id of the logged-in back-office account</param>
    /// <param name="applicationId">目标应用Id / Target application id</param>
    /// <returns>操作者在该应用持有的角色 / The roles the operator holds in that application</returns>
    /// <exception cref="GameFrameX.Core.Exceptions.BusinessException">应用不存在或操作者不是成员时抛出 / Thrown when the application does not exist or the operator is not a member</exception>
    public async Task<List<ApplicationMemberRole>> RequireMemberRolesAsync(long userId, long applicationId)
    {
        _ = await RequireApplicationAsync(applicationId);
        var roles = await GetMemberRolesAsync(userId, applicationId);
        if (roles.Count == 0)
        {
            throw BusinessError.Oh(CommonErrorCode.NotFound).StatusCode(404);
        }

        return roles;
    }

    /// <summary>
    /// 查询账号在指定应用内持有的有效角色模板。
    /// </summary>
    /// <remarks>
    /// Lists the effective role templates an account holds within an application.
    /// <para>生效时点：停用或软删的角色模板不计入，停用提交后已有会话的下一次请求即失去该模板带来的权限。</para>
    /// </remarks>
    /// <param name="userId">后台账号Id / Back-office account id</param>
    /// <param name="applicationId">目标应用Id / Target application id</param>
    /// <returns>有效角色模板列表；平台角色、停用或软删的角色不计入 / The effective role templates; platform roles and disabled or deleted roles are excluded</returns>
    public async Task<List<ApplicationMemberRole>> GetMemberRolesAsync(long userId, long applicationId)
    {
        if (userId <= 0)
        {
            return new List<ApplicationMemberRole>();
        }

        var memberRoleIds = await _members.AsQueryable()
                                          .Where(member => member.ApplicationId == applicationId && member.UserId == userId)
                                          .Select(member => member.RoleId)
                                          .ToListAsync();
        if (memberRoleIds.Count == 0)
        {
            return new List<ApplicationMemberRole>();
        }

        // 关键逻辑：只认启用且未删除的应用角色模板，显式过滤而不依赖全局查询过滤器。
        return await _roles.AsQueryable()
                           .Where(role => memberRoleIds.Contains(role.Id)
                                          && role.Usage == RoleUsageEnum.ApplicationTemplate
                                          && role.IsEnabled == true
                                          && role.IsDeleted == false)
                           .Select(role => new ApplicationMemberRole
                           {
                               RoleId = role.Id,
                               IsApplicationAdministrator = role.IsApplicationAdministrator,
                           })
                           .ToListAsync();
    }

    /// <summary>
    /// 判定应用是否存在且处于启用状态。
    /// </summary>
    /// <remarks>
    /// Determines whether the application exists and is enabled.
    /// </remarks>
    /// <param name="applicationId">目标应用Id / Target application id</param>
    /// <returns>存在且启用为 <c>true</c> / <c>true</c> when it exists and is enabled</returns>
    internal async Task<bool> ApplicationExistsAsync(long applicationId)
    {
        return await _applications.AsQueryable()
                                  .AnyAsync(item => item.Id == applicationId && item.IsEnabled == true && item.IsDeleted == false);
    }

    /// <summary>
    /// 应用内动作判定：成员角色的模板菜单与端点绑定按钮的交集。自动隐藏按钮只对只读端点继承所属页面，写操作必须显式授权。
    /// </summary>
    private async Task<bool> HasBoundActionAsync(List<ApplicationMemberRole> roles, EndpointPermissionEntry entry)
    {
        if (entry.BoundMenuIds.Count == 0)
        {
            return false;
        }

        var roleIds = roles.Select(role => role.RoleId).ToList();
        var ownMenuIds = (await _roleMenus.AsQueryable()
                                       .Where(binding => roleIds.Contains(binding.RoleId))
                                       .Select(binding => binding.MenuId)
                                       .ToListAsync()).ToHashSet();
        if (ownMenuIds.Count == 0)
        {
            return false;
        }

        var candidateIds = ownMenuIds.Where(entry.BoundMenuIds.Contains).ToList();
        if (candidateIds.Count == 0) return false;
        var isReadOnly = string.Equals(entry.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) || IsDeclaredReadAction(entry);
        var automaticMenuIds = await _menus.AsQueryable()
                                        .Where(menu => menu.Type == MenuTypeEnum.Button && menu.IsHide == true)
                                        .Where(menu => menu.Key != null && menu.Key.StartsWith(AutomaticButtonKeyPrefix))
                                        .Where(menu => candidateIds.Contains(menu.Id))
                                        .Select(menu => menu.Id)
                                        .ToListAsync();
        var automaticIds = automaticMenuIds.ToHashSet();

        // 读取也不从父页面继承其他端点；自动读取按钮必须显式授予，原有自动写按钮拒绝规则保持独立。
        return candidateIds.Any(id => !automaticIds.Contains(id)) || (isReadOnly && automaticIds.Count > 0);
    }

    /// <summary>只接受当前真实端点的纯读声明，不能借用其他路由的元数据放宽动作判定。</summary>
    internal static bool IsDeclaredReadAction(EndpointPermissionEntry entry)
    {
        var context = new HttpContextAccessor().HttpContext;
        var endpoint = context?.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint;
        if (endpoint?.RoutePattern.RawText == null || !string.Equals(context!.Request.Method, entry.HttpMethod, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(ApiEndpointIdentity.NormalizeRoutePath(endpoint.RoutePattern.RawText), entry.RoutePath, StringComparison.OrdinalIgnoreCase))
            return false;
        return endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.MethodInfo
            .IsDefined(typeof(ApplicationReadActionAttribute), true) == true;
    }
}
