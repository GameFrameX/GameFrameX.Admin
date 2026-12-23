using GameFrameX.Core.Option;

namespace GameFrameX.Core.Bootstrap;

/// <summary>
/// Client / Hub host 的主库连接解析入口：只做配置加载与兜底，不读环境变量。
/// </summary>
/// <remarks>
/// 优先级从低到高：共享 Database.json 文件默认（仅 DbConnection 节为空时生效）
/// &lt; 显式 DbConnection 配置节（appsettings / 环境变量 / 命令行，扁平键 DbType / ConnectionString）
/// &lt; LauncherOptions 统一启动参数层（--DbType/--ConnectionString 与 DBTYPE/CONNECTIONSTRING 环境变量，命令行优先，经
/// <see cref="LauncherOptionsMainDatabase"/> 以最高优先级追加进配置管线）。
/// 环境变量与命令行的合并、成对校验全部由 LauncherOptions 承担；本类与 Web.Api 的 SqlSugarSetup 共用
/// <see cref="MainDatabaseConnectionGuard"/> 做 main 标识、必填与 provider 一致性校验。
/// </remarks>
public static class HostMainDbConnectionResolver
{
    /// <summary>
    /// 解析主库连接配置（ConfigId=main）。
    /// </summary>
    /// <param name="configuration">host 配置。</param>
    /// <returns>主库连接配置。</returns>
    public static DbConnectionConfig Resolve(IConfiguration configuration)
    {
        return Resolve(configuration, AppContext.BaseDirectory);
    }

    /// <summary>宿主日志初始化后解析主库并在首次连接前记录一次脱敏诊断。</summary>
    /// <remarks>Resolves and reports the main database once after host logging is ready.</remarks>
    /// <param name="configuration">宿主配置。 / Host configuration.</param>
    /// <returns>通过校验的主库配置。 / Validated main database configuration.</returns>
    public static DbConnectionConfig ResolveForStartup(IConfiguration configuration)
    {
        return Resolve(configuration, AppContext.BaseDirectory, MainDatabaseDiagnostics.Write);
    }

    /// <summary>
    /// 解析主库连接配置（可注入基目录的测试入口）。
    /// </summary>
    /// <param name="configuration">host 配置。</param>
    /// <param name="baseDirectory">共享 Database.json 的查找基目录（生产为 AppContext.BaseDirectory，单测注入临时目录）。</param>
    /// <param name="report">可选的启动诊断回调。 / Optional startup diagnostic callback.</param>
    /// <returns>主库连接配置（ConfigId=main）。</returns>
    internal static DbConnectionConfig Resolve(IConfiguration configuration, string baseDirectory, Action<IConfiguration, DbConnectionConfig>? report = null)
    {
        var connectionConfig = LoadMainConnectionConfig(configuration);

        // C279：节为空时读输出目录共享 Database.json 作三 host 统一默认（Client/Hub 经 csproj 文件链接复制，无程序集依赖）；
        // 刻意窄加载——只读这一个文件，不复制 Web.Api 的全目录扫描，防 Application 将来的 Admin 专属配置被吸入 Client/Hub
        if (connectionConfig == null)
        {
            var sharedFile = Path.Combine(baseDirectory, "Configuration", "Database.json");
            if (File.Exists(sharedFile))
            {
                configuration = new ConfigurationBuilder().AddJsonFile(sharedFile, false, false).Build();
                connectionConfig = LoadMainConnectionConfig(configuration);
            }
        }

        if (connectionConfig == null)
        {
            throw new InvalidOperationException(
                "数据库主库连接配置缺失：请通过启动参数 --DbType + --ConnectionString（或 DBTYPE + CONNECTIONSTRING 成对环境变量）提供，或在 DbConnection 配置节 / 输出目录共享 Database.json 中配置。");
        }

        MainDatabaseConnectionGuard.EnsureMainDatabase(connectionConfig);
        report?.Invoke(configuration, connectionConfig);
        return connectionConfig;
    }

    private static DbConnectionConfig? LoadMainConnectionConfig(IConfiguration configuration)
    {
        var section = configuration.GetSection(DbConnectionConfig.SectionKey);
        if (!section.Exists())
        {
            return null;
        }

        return section.Get<DbConnectionConfig>();
    }
}
