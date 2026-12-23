using System.Security.Claims;
using GameFrameX.Application.SeedData.System;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.Cache;
using GameFrameX.Core.Const;
using GameFrameX.Core.Option;
using GameFrameX.Core.Service.Application;
using GameFrameX.Core.Service.Application.Dto;
using GameFrameX.Core.Service.Cache;
using GameFrameX.Core.Service.Config;
using GameFrameX.Core.Service.Menu;
using GameFrameX.Core.Service.Role;
using GameFrameX.Core.Service.User;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Core.Tests.System;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using GameFrameX.Foundation.Utility.DistributedSystem.Snowflake;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SqlSugar;

namespace GameFrameX.Core.Tests.Application;

/// <summary>
/// 独立数据库会话：自己的连接、登录态与成员服务实例，用于让两个事务真正并发地争用同一个库。
/// </summary>
public sealed class ApplicationTestSession : IDisposable
{
    private readonly ApplicationTestHttpContextAccessor _httpContextAccessor = new()
    {
        HttpContext = new DefaultHttpContext(),
    };

    internal ApplicationTestSession(DbConnectionConfig config)
    {
        SqlSugarSetup.SetDbConfig(config);
        Client = new SqlSugarClient(config);
        Db = Client;
        Authorization = new ApplicationAuthorizationService(Client);
        CurrentUserContext = new CurrentUserContext(_httpContextAccessor);
        Members = new ApplicationMemberService(CurrentUserContext, Client, Authorization);
    }

    public ISqlSugarClient Db { get; }

    public SqlSugarClient Client { get; }

    public CurrentUserContext CurrentUserContext { get; }

    public ApplicationAuthorizationService Authorization { get; }

    public ApplicationMemberService Members { get; }

    internal static DefaultHttpContext BuildPrincipal(long userId, bool superAdministrator)
    {
        var accountType = superAdministrator ? AccountTypeEnum.SuperAdmin : AccountTypeEnum.SystemAdmin;
        return new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimConst.UserId, userId.ToString()),
                new Claim(ClaimConst.AccountType, ((int)accountType).ToString()),
            }, "test")),
        };
    }

    /// <summary>
    /// 切换本会话的登录态。
    /// </summary>
    public void SignIn(long userId, bool superAdministrator = false)
    {
        _httpContextAccessor.HttpContext = BuildPrincipal(userId, superAdministrator);
    }

    public void Dispose()
    {
        Client.Dispose();
    }
}
