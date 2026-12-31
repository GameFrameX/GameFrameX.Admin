using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.SqlSugar;
using GameFrameX.Foundation.Options;
using GameFrameX.Web.Api;

//  / 信号③：进程级未处理异常兜底（后台线程致命异常 / 主线程崩溃打印阶段），须早于任何可能崩溃的构建代码
CrashExitWatchdog.EnableDomainUnhandledExceptionFallback();

// 离线维护只接受显式 PostgreSQL 连接，不启动 HTTP、种子或调度任务。
if (args.Contains("--migrate-credentials", StringComparer.Ordinal))
{
    if (args.Length > 2 || args.Any(argument => argument is not ("--migrate-credentials" or "--apply")) ||
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CONNECTIONSTRING")))
        throw new InvalidOperationException("请显式设置 CONNECTIONSTRING 并使用 --migrate-credentials [--apply]。");
    var apply = args.Contains("--apply", StringComparer.Ordinal);
    try
    {
        using (var database = MainDatabaseInitializer.OpenMaintenanceConnection(new SqlSugar.ConnectionConfig
               {
                   DbType = SqlSugar.DbType.PostgreSQL,
                   ConnectionString = Environment.GetEnvironmentVariable("CONNECTIONSTRING")
               }))
        {
            var count = GameFrameX.Application.Platform.CredentialEncryptionMigration.Run(database, apply);
            Console.WriteLine($"凭证迁移{(apply ? "已提交" : "预检")}，涉及 {count} 行。");
        }
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"凭证迁移失败，检查连接、密钥和配置完整性。错误类型 {exception.GetType().Name}");
        Environment.ExitCode = 1;
    }

    return;
}

var builder = WebApplication.CreateBuilder(args);

// Foundation 日志管道进程级开关（Loki 等）：环境变量 / 命令行同 Client/Hub 口径（如 IsGrafanaLoki、GrafanaLokiUrl）
var launcherOptions = OptionsBuilder.Create<LauncherOptions>(args);

WebComponent.Load(builder, launcherOptions);

// 主库连接启动参数（--DbType/--ConnectionString 与 DBTYPE/CONNECTIONSTRING 环境变量，命令行优先）以最高优先级进入配置管线；
// 必须在 WebComponent.Load 的 Configuration 目录 JSON 扫描之后追加——provider 后加者覆盖，确保启动参数压过 Database.json 默认
builder.Configuration.AddMainDatabaseFromLauncherOptions(launcherOptions, args);

var startup = new Startup();
startup.ConfigureServices(builder.Services);

var app = builder.Build();
startup.Configure(app, app.Environment);

//  / 信号②：host 已停（StopHost / 停机）后进程 15s 未退出即强退——
// BackgroundService 启动失败时 Run 正常返回无异常，仅此信号覆盖该类僵死
var applicationLifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
applicationLifetime.ApplicationStopped.Register(() => CrashExitWatchdog.Arm("GameFrameX.Web.Api host 已停止"));

//  / 信号①：逃逸 Run 的未处理异常若在运行时传播路径僵死（linux/arm64 容器实测），
// watchdog 超时强退保证进程必死，容器 restart 策略才可触发；原样重抛保留默认崩溃语义
try
{
    app.Run();
}
catch (Exception exception)
{
    CrashExitWatchdog.Arm("GameFrameX.Web.Api host 未处理异常", exception);
    throw;
}