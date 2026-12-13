using System.Text.Json;
using GameFrameX.Application.OwnershipMigration.Data;
using GameFrameX.Application.OwnershipMigration.Grants;
using GameFrameX.Core.Bootstrap;
using GameFrameX.Core.SqlSugar.OwnershipMigration;
using Microsoft.Extensions.Configuration;

namespace GameFrameX.Application.OwnershipMigration;

/// <summary>三宿主共同维护入口，必须在服务注册、结构初始化和后台作业之前返回。</summary>
public static class OwnershipMigrationCommand
{
    /// <summary>非维护启动返回 false；维护结果写入指定 JSON，成功退出零，阻断或异常退出非零。</summary>
    public static bool TryRun(IConfiguration configuration)
    {
        var mode = configuration["OwnershipMigration"];
        if (mode == null) return false;
        var reportPath = configuration["MigrationReport"];
        var ownsReport = false;
        try
        {
            if (string.IsNullOrWhiteSpace(reportPath) || !Path.IsPathFullyQualified(reportPath))
                throw new ArgumentException("MigrationReport 必须为绝对路径。");
            if (!long.TryParse(configuration["MigrationApplicationId"], out var applicationId))
                throw new ArgumentException("必须配置 MigrationApplicationId。");
            // 提前验证报告可写，避免事务提交后才发现结果无法保存。
            using (File.Open(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            ownsReport = true;
            var fileScopeMap = OwnershipFileScopeMap.Load(configuration["MigrationFileScopeMap"]);
            using var db = OwnershipMigrationDatabaseGate.Open(HostMainDbConnectionResolver.Resolve(configuration));
            if (mode == "import-purchase-evidence")
            {
                PurchaseCreditEvidenceImport.Run(db, configuration["PurchaseEvidenceDirectory"], applicationId);
                File.WriteAllText(reportPath, JsonSerializer.Serialize(new { mode, applicationId, verified = true }));
                Environment.ExitCode = 0;
                return true;
            }
            var coordinator = new OwnershipMigrationCoordinator(new OwnershipMigrationSchema(), new OwnershipDataMigration(fileScopeMap), new OwnershipGrantMigration());
            var report = coordinator.Run(db, mode, applicationId,
                bool.TryParse(configuration["MigrationWritesPaused"], out var paused) && paused,
                configuration["MigrationBackupId"] ?? "");
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Environment.ExitCode = report.Result.HasBlockingDifferences ? 2 : 0;
            Console.WriteLine($"归属维护 {mode} 完成；报告：{reportPath}；可切换：{report.CanSwitch}。");
        }
        catch (Exception exception)
        {
            // 数据库异常可能携带 SQL 和连接信息，仅输出异常类型，详细数据交由受控环境诊断。
            if (ownsReport && !string.IsNullOrWhiteSpace(reportPath) && File.Exists(reportPath) && new FileInfo(reportPath).Length == 0)
                File.WriteAllText(reportPath, JsonSerializer.Serialize(new { Mode = mode, CanSwitch = false, Failure = exception.GetType().Name, Transaction = "结果未确认；必须使用 verify 确认完成标记。" }));
            Console.Error.WriteLine($"归属维护失败：{exception.GetType().Name}；禁止切换，请核对维护参数和受控诊断。");
            Environment.ExitCode = 2;
        }
        return true;
    }
}
