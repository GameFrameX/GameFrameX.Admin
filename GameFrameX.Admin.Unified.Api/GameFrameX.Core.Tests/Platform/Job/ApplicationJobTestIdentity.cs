using GameFrameX.Core.Authorization;
using GameFrameX.Core.SqlSugar;
using Microsoft.Extensions.DependencyInjection;
using GameFrameX.Core.Tests.ClientApi;
using GameFrameX.Entity.Business;
using GameFrameX.Entity.Enum;
using GameFrameX.Entity.Global;
using GameFrameX.Entity.System;
using SqlSugar;

namespace GameFrameX.Core.Tests.Platform.Job;

/// <summary>仅供邮件与定时作业使用的隔离授权数据，走产品实时主体和动作校验。</summary>
internal static class ApplicationJobTestIdentity
{
    internal const long ApplicationA = 101;
    internal const long ApplicationB = 102;
    internal const long UserA = 201;
    internal const long UserB = 202;
    internal const long SendMenu = 401;
    internal const long ScheduleMenu = 402;


    /// <summary>每个作业作用域独占连接，复用隔离文件及产品连接配置、审计和过滤器。</summary>
    internal static void RegisterDatabase(IServiceCollection services, ClientApiTestDb database)
    {
        var source = database.MainDb.CurrentConnectionConfig;
        services.AddScoped<ISqlSugarClient>(_ => SqlSugarClientConfig.AddSqlSugarClientService(new ConnectionConfig
        {
            ConfigId = source.ConfigId,
            DbType = source.DbType,
            ConnectionString = source.ConnectionString,
        }));
        services.AddScoped(typeof(SqlSugarRepository<>));
    }
    internal static void Seed(ClientApiTestDb database)
    {
        database.InitBusinessTables(typeof(ApplicationEntity), typeof(ApplicationMemberEntity), typeof(RoleEntity),
            typeof(RoleMenuEntity), typeof(GlobalMenuEntity), typeof(GlobalApiEndpointEntity),
            typeof(GlobalMenuEndpointEntity), typeof(UserEntity), typeof(SystemUserEntity));
        var db = database.MainDb;
        foreach (var app in new[] { ApplicationA, ApplicationB })
            { Insert(db, new ApplicationEntity { Id = app, Name = $"job-{app}", Code = $"job-{app}", IsEnabled = true, IsDeleted = false }); }
        foreach (var userId in new[] { UserA, UserB })
        {
            Insert(db, new UserEntity { Id = userId, Account = $"job-{userId}", RealName = "job operator", AccountType = AccountTypeEnum.SystemAdmin, IsEnabled = true, IsDeleted = false });
            Insert(db, new RoleEntity { Id = userId + 100, Name = $"job-role-{userId}", Code = $"job-role-{userId}", Usage = RoleUsageEnum.ApplicationTemplate, IsApplicationAdministrator = false, IsEnabled = true, IsDeleted = false });
            Insert(db, new ApplicationMemberEntity { Id = userId + 1000, ApplicationId = userId == UserA ? ApplicationA : ApplicationB, UserId = userId, RoleId = userId + 100 });
            foreach (var menuId in new[] { SendMenu, ScheduleMenu })
                { Insert(db, new RoleMenuEntity { Id = userId * 10 + menuId, RoleId = userId + 100, MenuId = menuId }); }
        }
        foreach (var menuId in new[] { SendMenu, ScheduleMenu })
        {
            var route = menuId == SendMenu ? "api/gameMail/send" : "api/gameTimeJob/add";
            Insert(db, new GlobalMenuEntity { Id = menuId, Key = route, Title = route, Type = MenuTypeEnum.Button, IsEnabled = true, IsDeleted = false });
            Insert(db, new GlobalApiEndpointEntity { Id = menuId + 100, HttpMethod = "POST", RoutePath = ApiEndpointIdentity.NormalizeRoutePath(route), IsEnabled = true, IsDeleted = false });
            Insert(db, new GlobalMenuEndpointEntity { Id = menuId + 200, MenuId = menuId, EndpointId = menuId + 100 });
        }
    }

    private static void Insert<T>(ISqlSugarClient db, T row) where T : class, new()
    {
        foreach (var property in typeof(T).GetProperties().Where(property => property.CanWrite && property.PropertyType == typeof(string)))
            { if (property.GetValue(row) == null) { property.SetValue(row, string.Empty); } }
        db.Insertable(row).ExecuteCommand();
    }
}
