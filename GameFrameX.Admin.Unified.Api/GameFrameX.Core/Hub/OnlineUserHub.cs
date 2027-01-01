using GameFrameX.Core.Authorization;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Message;
using GameFrameX.Core.Service.Message.Dto;
using GameFrameX.Core.Service.Business;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace GameFrameX.Core.Hub;

/// <summary>
/// 在线用户集线器
/// </summary>
public class OnlineUserHub : Hub<IOnlineUserHub>
{
    /// <summary>
    /// 在线用户 SignalR Hub 的稳定外部路径；前端连接和代理配置依赖该路径，不允许随内部实现迁移改变。
    /// </summary>
    public const string HubPath = "/hubs/onlineUser";

    private static readonly TimeSpan DisconnectGracePeriod = TimeSpan.FromSeconds(8);

    private readonly SystemMessageService _systemMessageService;
    private readonly SystemCacheService _systemCacheService;
    private readonly ISqlSugarClient _sqlSugarClient;

    /// <summary>
    /// 构造在线用户集线器。
    /// </summary>
    /// <param name="systemMessageService">平台系统消息发送服务。</param>
    /// <param name="systemCacheService">系统缓存服务。</param>
    /// <param name="sqlSugarClient">主库客户端，用于实时校验平台消息推送权限。</param>
    public OnlineUserHub(SystemMessageService systemMessageService,
        SystemCacheService systemCacheService,
        ISqlSugarClient sqlSugarClient)
    {
        _systemMessageService = systemMessageService;
        _systemCacheService = systemCacheService;
        _sqlSugarClient = sqlSugarClient;
    }

    /// <summary>
    /// 连接
    /// </summary>
    /// <returns></returns>
    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext();
        if (httpContext == null)
        {
            return;
        }

        var token = httpContext.Request.Query["access_token"];
        var claims = ProjectJwtReader.ReadJwtToken(token)?.Claims;
        if (claims == null)
        {
            return;
        }

        var client = Parser.GetDefault().Parse(httpContext.Request.Headers["User-Agent"]);

        var userId = claims.FirstOrDefault(u => u.Type == ClaimConst.UserId)?.Value;
        var user = new OnlineUserEntity
        {
            ConnectionId = Context.ConnectionId,
            UserId = string.IsNullOrWhiteSpace(userId) ? 0 : long.Parse(userId),
            UserName = claims.FirstOrDefault(u => u.Type == ClaimConst.Account)?.Value ?? string.Empty,
            RealName = claims.FirstOrDefault(u => u.Type == ClaimConst.RealName)?.Value,
            Time = TimerHelper.UnixTimeSeconds(),
            Ip = httpContext.GetRemoteIpAddressToIPv4(),
            Browser = client.UA.Family + client.UA.Major,
            Os = client.OS.Family + client.OS.Major
        };

        var systemOnlineUserRepository = httpContext.RequestServices.GetRequiredService<SqlSugarRepository<OnlineUserEntity>>();
        await systemOnlineUserRepository.InsertAsync(user);
        _systemCacheService.Set(CacheConst.KeyUserOnline + user.UserId, user);
    }

    /// <summary>
    /// 断开
    /// </summary>
    /// <param name="exception"></param>
    /// <returns></returns>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (string.IsNullOrEmpty(Context.ConnectionId))
        {
            return;
        }

        var httpContext = Context.GetHttpContext();
        if (httpContext == null)
        {
            return;
        }

        var systemOnlineUserRepository = httpContext.RequestServices.GetRequiredService<SqlSugarRepository<OnlineUserEntity>>();
        var user = await systemOnlineUserRepository.AsQueryable().Filter("", true).FirstAsync(u => u.ConnectionId == Context.ConnectionId);
        if (user == null)
        {
            return;
        }

        await Task.Delay(DisconnectGracePeriod);

        await systemOnlineUserRepository.DeleteAsync(u => u.Id == user.Id);

        var hasOtherConnection = await systemOnlineUserRepository.AsQueryable().Filter("", true)
            .AnyAsync(u => u.UserId == user.UserId);
        if (hasOtherConnection)
        {
            return;
        }

        _systemCacheService.Remove(CacheConst.KeyUserOnline + user.UserId);
    }

    /// <summary>
    /// 发送信息给某个人
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    public async Task ClientsSendMessageAsync(MessageRequest message)
    {
        await RequirePlatformMessagePermissionAsync("api/systemMessage/sendUser");
        await _systemMessageService.SendUserAsync(message);
    }

    /// <summary>
    /// 发送信息给所有人
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    public async Task ClientsSendMessagetoAllAsync(MessageRequest message)
    {
        await RequirePlatformMessagePermissionAsync("api/systemMessage/sendAllUser");
        await _systemMessageService.SendAllUserAsync(message);
    }

    /// <summary>
    /// 发送消息给某些人（除了本人）
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    public async Task ClientsSendMessagetoOtherAsync(MessageRequest message)
    {
        await RequirePlatformMessagePermissionAsync("api/systemMessage/sendOtherUser");
        await _systemMessageService.SendOtherUserAsync(message);
    }

    /// <summary>
    /// 发送消息给某些人
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    public async Task ClientsSendMessagetoUsersAsync(MessageRequest message)
    {
        await RequirePlatformMessagePermissionAsync("api/systemMessage/sendUsers");
        await _systemMessageService.SendUsersAsync(message);
    }

    /// <summary>
    /// 校验当前 Hub 调用者主体有效且持有对应平台消息端点授权；无权、非平台角色或失效账号一律拒绝且零副作用。
    /// </summary>
    /// <param name="route">对应的平台消息端点路由。</param>
    private async Task RequirePlatformMessagePermissionAsync(string route)
    {
        var user = Context?.User;
        if (user?.Identity?.IsAuthenticated != true
            || !long.TryParse(user.FindFirst(ClaimConst.UserId)?.Value, out var userId)
            || userId <= 0
            || !await AuthenticatedSubjectValidator.IsActiveAsync(_sqlSugarClient, user))
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        var path = ApiEndpointIdentity.NormalizeRoutePath(route);
        var endpoint = await _sqlSugarClient.Queryable<GlobalApiEndpointEntity>().ClearFilter()
            .Where(item => item.HttpMethod == "POST"
                           && item.RoutePath == path
                           && item.IsEnabled == true
                           && item.IsDeleted == false
                           && item.IsOrphan == false
                           && item.IsPlatformScoped == true
                           && item.IsPublic == false
                           && item.IsAuthenticatedOnly == false)
            .FirstAsync();
        if (endpoint == null)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }

        // 超级管理员身份已由上方 AuthenticatedSubjectValidator.IsActiveAsync 核验存在于 SystemUserEntity 且有效；
        // 与 JwtHandler / MixedScopeReadGuard 保持一致，仅对已登记的平台作用域端点放行。
        var isSuperAdmin = user.FindFirst(ClaimConst.AccountType)?.Value == ((int)AccountTypeEnum.SuperAdmin).ToString();
        if (isSuperAdmin)
        {
            return;
        }

        // 每次调用实时联查端点、菜单和角色绑定，已撤销的授权不能沿用连接时的权限。
        var granted = await _sqlSugarClient.Queryable<UserRoleEntity>()
            .InnerJoin<RoleEntity>((userRole, role) => userRole.RoleId == role.Id)
            .InnerJoin<RoleMenuEntity>((userRole, role, roleMenu) => roleMenu.RoleId == role.Id)
            .InnerJoin<GlobalMenuEntity>((userRole, role, roleMenu, menu) => menu.Id == roleMenu.MenuId)
            .InnerJoin<GlobalMenuEndpointEntity>((userRole, role, roleMenu, menu, binding) => binding.MenuId == menu.Id)
            .Where((userRole, role, roleMenu, menu, binding) => userRole.UserId == userId
                                                                && role.Usage == RoleUsageEnum.Platform && (role.IsEnabled == true || role.IsEnabled == null) && menu.IsEnabled == true
                                                                && binding.EndpointId == endpoint.Id && (binding.IsEnabled == null || binding.IsEnabled == true)
                                                                && (userRole.IsDeleted == null || userRole.IsDeleted == false)
                                                                && (role.IsDeleted == null || role.IsDeleted == false)
                                                                && (roleMenu.IsDeleted == null || roleMenu.IsDeleted == false)
                                                                && (menu.IsDeleted == null || menu.IsDeleted == false)
                                                                && (binding.IsDeleted == null || binding.IsDeleted == false)
                                                                // 与平台菜单授权一致，混合绑定到应用动作的按钮不能授予平台权限。
                                                                && !SqlFunc.Subqueryable<GlobalMenuEndpointEntity>()
                                                                    .InnerJoin<GlobalApiEndpointEntity>((other, api) => other.EndpointId == api.Id)
                                                                    .Where((other, api) => other.MenuId == menu.Id && (other.IsDeleted == false || other.IsDeleted == null)
                                                                                                                   && (other.IsEnabled == true || other.IsEnabled == null) && api.IsEnabled == true && api.IsDeleted == false
                                                                                                                   && api.IsPlatformScoped == false && api.IsPublic == false && api.IsAuthenticatedOnly == false)
                                                                    .Any())
            .AnyAsync();
        if (!granted)
        {
            throw BusinessError.Oh(AuthErrorCode.Unauthorized).StatusCode(403);
        }
    }
}