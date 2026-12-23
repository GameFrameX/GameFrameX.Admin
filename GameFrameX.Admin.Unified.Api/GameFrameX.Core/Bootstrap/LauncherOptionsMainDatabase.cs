using GameFrameX.Core.SqlSugar;

namespace GameFrameX.Core.Bootstrap;

/// <summary>
/// 把 <see cref="LauncherOptions"/> 中成对提供的数据库连接参数以最高优先级写入配置管线。
/// </summary>
/// <remarks>
/// LauncherOptions 是启动参数的统一入口（Foundation OptionsBuilder 已合并命令行参数与环境变量，命令行优先）。
/// 写入的键与 Database.json 的 DbConnection 节扁平同构（DbType / ConnectionString 直接位于 DbConnection 下，ConfigId 固定 main 由守卫补默认）；
/// 单 main、必填与 provider 一致性校验由 MainDatabaseConnectionGuard 在装配点统一执行，Database.json 仅作最后兜底。
/// </remarks>
public static class LauncherOptionsMainDatabase
{
    internal const string SourceSuffix = "LauncherSource";

    /// <summary>
    /// 启动参数未提供数据库连接时不追加任何键；成对提供时追加为最高优先级配置层；半套拒绝。
    /// </summary>
    /// <param name="builder">host 配置构建器。</param>
    /// <param name="launcherOptions">进程启动选项（已由 OptionsBuilder 合并命令行与环境变量）。</param>
    /// <param name="arguments">原始参数，仅用于识别来源。 / Original arguments for source attribution only.</param>
    /// <returns>原配置构建器。</returns>
    public static IConfigurationBuilder AddMainDatabaseFromLauncherOptions(this IConfigurationBuilder builder, LauncherOptions launcherOptions, string[]? arguments = null)
    {
        var databaseType = launcherOptions.DbType;
        var connectionString = launcherOptions.ConnectionString;
        var hasDatabaseType = !string.IsNullOrWhiteSpace(databaseType);
        var hasConnectionString = !string.IsNullOrWhiteSpace(connectionString);
        if (!hasDatabaseType && !hasConnectionString)
        {
            return builder;
        }

        if (!hasDatabaseType || !hasConnectionString)
        {
            throw new InvalidOperationException(
                "启动参数必须成对提供：--DbType 与 --ConnectionString（环境变量形态 DBTYPE + CONNECTIONSTRING 同理），半套会导致 provider 与连接串错配。");
        }

        // 来源和对应值同属一个提供程序，后续 JSON 覆盖某个键时可独立追踪最终赢家。
        string Source(string name)
        {
            if (arguments == null)
            {
                return nameof(LauncherOptions);
            }

            var option = "--" + name;
            return arguments.Any(argument => argument.Equals(option, StringComparison.OrdinalIgnoreCase)
                                             || argument.StartsWith(option + "=", StringComparison.OrdinalIgnoreCase))
                ? option
                : name.ToUpperInvariant();
        }

        return builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [MainDatabaseDiagnostics.DatabaseTypeKey] = databaseType,
            [MainDatabaseDiagnostics.DatabaseTypeKey + SourceSuffix] = Source(nameof(LauncherOptions.DbType)),
            [MainDatabaseDiagnostics.ConnectionStringKey] = connectionString,
            [MainDatabaseDiagnostics.ConnectionStringKey + SourceSuffix] = Source(nameof(LauncherOptions.ConnectionString)),
        });
    }
}
