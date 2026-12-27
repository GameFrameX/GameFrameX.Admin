using System.Security.Claims;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.Log;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 一个独立数据库会话及其服务实例。
/// </summary>
internal sealed class IdentityLifecycleSession : IDisposable
{
    private readonly SqlSugarClient _client;
    private readonly HttpContextAccessor _httpContextAccessor = new()
    {
        HttpContext = new DefaultHttpContext(),
    };

    public IdentityLifecycleSession(DbConnectionConfig config)
    {
        // 与同仓 PostgreSQL 并发宿主一致，每个会话持有确定的独立连接客户端。
        _client = new SqlSugarClient(config);
        CurrentUserContext = new CurrentUserContext(_httpContextAccessor);
        var cache = new SystemCacheService(new MemoryCacheService(), Options.Create(new CacheOptions()));
        var transaction = new SqlSugarTransactionRunner(_client);
        // 作用域包装器按 ConfigId 共享异步上下文；本宿主在同一上下文模拟多个请求，仓储必须直连各自客户端。
        var menuRepository = new SqlSugarRepository<GlobalMenuEntity> { Context = _client, };
        RoleMenus = new RoleMenuService(new SqlSugarRepository<RoleMenuEntity> { Context = _client, }, menuRepository, cache, transaction);
        UserRoles = new UserRoleService(new SqlSugarRepository<UserRoleEntity> { Context = _client, }, new SqlSugarRepository<RoleEntity> { Context = _client, }, cache, transaction);
        var services = new ServiceCollection()
                       .AddSingleton(menuRepository)
                       .AddSingleton(new SqlSugarRepository<RoleMenuEntity> { Context = _client, })
                       .AddSingleton(cache)
                       .BuildServiceProvider();
        Roles = new RoleService(CurrentUserContext, new SqlSugarRepository<RoleEntity> { Context = _client, }, RoleMenus, UserRoles, services, new MenuActionScopeService(_client));
        Users = new UserService(
            CurrentUserContext,
            new SqlSugarRepository<UserEntity> { Context = _client, },
            UserRoles,
            new SystemConfigService(new SqlSugarRepository<SystemConfigEntity> { Context = _client, }, cache));
    }

    public ISqlSugarClient Db => _client;

    public CurrentUserContext CurrentUserContext { get; }

    public RoleService Roles { get; }

    public RoleMenuService RoleMenus { get; }

    public UserRoleService UserRoles { get; }

    public UserService Users { get; }

    /// <summary>
    /// 以指定账号与账号类型登录本会话。
    /// </summary>
    public void SignIn(long userId, string account, bool superAdministrator = false)
    {
        var accountType = superAdministrator ? AccountTypeEnum.SuperAdmin : AccountTypeEnum.SystemAdmin;
        _httpContextAccessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimConst.UserId, userId.ToString()),
                new Claim(ClaimConst.Account, account),
                new Claim(ClaimConst.RealName, account),
                new Claim(ClaimConst.AccountType, ((int)accountType).ToString()),
            }, "test")),
        };
    }

    public async Task SeedBusinessUserAsync(long userId, string account)
    {
        var user = new UserEntity
        {
            Id = userId,
            Account = account,
            Password = string.Empty,
            AccountType = AccountTypeEnum.SystemAdmin,
            RealName = account,
            IsEnabled = true,
            IsDeleted = false,
        };
        FillEmptyStrings(user);
        await _client.Insertable(user).ExecuteCommandAsync();
    }

    public async Task<long> SeedApplicationAsync(string code)
    {
        var application = new ApplicationEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Name = code,
            Code = code,
            IsEnabled = true,
        };
        await _client.Insertable(application).ExecuteCommandAsync();
        return application.Id;
    }

    public async Task SeedMembershipAsync(long applicationId, long userId, long roleId)
    {
        await _client.Insertable(new ApplicationMemberEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            ApplicationId = applicationId,
            UserId = userId,
            RoleId = roleId,
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 直接写入一个角色模板（不经管理 API），用于准备被删除或被绑定的对象。
    /// </summary>
    public async Task<RoleEntity> SeedRoleAsync(string code, RoleUsageEnum usage, bool isApplicationAdministrator = false)
    {
        var role = new RoleEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            Name = code,
            Code = code,
            Usage = usage,
            IsApplicationAdministrator = isApplicationAdministrator,
            IsEnabled = true,
        };
        await _client.Insertable(role).ExecuteCommandAsync();
        return role;
    }

    public async Task SeedButtonAsync(long menuId, string key, long parentId = 0)
    {
        await _client.Insertable(new GlobalMenuEntity
        {
            Id = menuId,
            Pid = parentId,
            Type = parentId == 0 ? MenuTypeEnum.Menu : MenuTypeEnum.Button,
            Key = key,
            Title = key,
            IsEnabled = true,
            IsDeleted = false,
        }).ExecuteCommandAsync();
    }

    public async Task SeedEndpointAsync(string routePath, bool platformScoped, params long[] boundMenuIds)
    {
        var endpoint = new GlobalApiEndpointEntity
        {
            Id = SnowFlakeIdHelper.Instance.NextId(),
            HttpMethod = "POST",
            RoutePath = routePath,
            IsPlatformScoped = platformScoped,
            IsEnabled = true,
            IsDeleted = false,
        };
        await _client.Insertable(endpoint).ExecuteCommandAsync();
        await _client.Insertable(boundMenuIds.Select(menuId => new GlobalMenuEndpointEntity { MenuId = menuId, EndpointId = endpoint.Id, }).ToList()).ExecuteCommandAsync();
    }

    public Task<List<ApplicationMemberEntity>> MembershipsAsync(long userId)
    {
        return _client.Queryable<ApplicationMemberEntity>().Filter(null, true).Where(member => member.UserId == userId).ToListAsync();
    }

    public async Task<UserEntity?> UserAsync(long userId)
    {
        return await _client.Queryable<UserEntity>().Filter(null, true).Where(user => user.Id == userId).FirstAsync();
    }

    public Task<bool> LiveUserExistsAsync(long userId)
    {
        // 测试会话没有请求级过滤器，存活查询必须显式排除软删；UserAsync 另行断言墓碑仍在。
        return _client.Queryable<UserEntity>().AnyAsync(user => user.Id == userId && user.IsDeleted == false);
    }

    public Task<List<long>> UserRoleBindingsAsync(long userId)
    {
        return _client.Queryable<UserRoleEntity>()
                      .Filter(null, true)
                      .Where(userRole => userRole.UserId == userId)
                      .Select(userRole => userRole.RoleId)
                      .ToListAsync();
    }

    public Task<List<LogOperationEntity>> ApplicationAuditAsync(string account)
    {
        return _client.Queryable<LogOperationEntity>().Where(log => log.Message!.Contains(account)).ToListAsync();
    }

    public Task<List<SystemLogOperationEntity>> GlobalAuditAsync(string account)
    {
        return _client.Queryable<SystemLogOperationEntity>().Where(log => log.Message!.Contains(account)).ToListAsync();
    }

    /// <summary>
    /// 等待数据库确认竞争会话在等待本事务未提交的行写入（版本条件更新之间的行级冲突），避免用固定延时把尚未执行的任务误认为正在等待。
    /// 项目不使用数据库锁；此处的等待来自两个事务对同一行的写入冲突，仅用于观察时序。
    /// </summary>
    public async Task WaitForBlockedSessionAsync(Task operation)
    {
        var deadline = global::System.Diagnostics.Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(15))
        {
            if (operation.IsCompleted)
            {
                await operation;
                throw new InvalidOperationException("竞争操作未等待本事务的未提交写入便已完成。");
            }

            // pg_stat_activity 在事务中可能复用早期统计快照；pg_locks 每次读取实时状态，能看到稍后才进入等待的竞争会话。
            var blocked = await Db.Ado.GetIntAsync("SELECT COUNT(*) FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid))");
            if (blocked > 0)
            {
                return;
            }

            await Task.Yield();
        }

        // 观察失败时先回滚本事务并收回任务，避免 Dispose 在竞争命令尚未结束时回滚连接并掩盖真正错误。
        await Db.Ado.RollbackTranAsync();
        await operation;
        throw new TimeoutException("未观察到竞争会话等待当前事务的未提交写入。");
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    /// <summary>
    /// 账号表的字符串列均为非空，测试种子统一补空串。
    /// </summary>
    private static void FillEmptyStrings(SystemUserBase user)
    {
        foreach (var property in user.GetType().GetProperties().Where(item => item.PropertyType == typeof(string) && item.CanWrite))
        {
            property.SetValue(user, property.GetValue(user) ?? string.Empty);
        }
    }
}
